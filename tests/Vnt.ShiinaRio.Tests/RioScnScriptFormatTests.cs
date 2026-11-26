using System.Buffers.Binary;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.ShiinaRio.Scn;

namespace Vnt.ShiinaRio.Tests;

/// <summary>
/// The choice menus of compiled .SCN scripts (<see cref="RioScnScriptFormat"/>), on a made-up script laid out like
/// the test games': a 2.48 menu (count, strings), a 2.50 menu (count, a value byte before each string), and a jump
/// that isn't a menu.
/// </summary>
[TestClass]
public sealed class RioScnScriptFormatTests
{
    private const string Path = "SRC_MAIN.SCN";
    private static readonly GameProfile Profile = new(new System.Text.Json.Nodes.JsonObject());
    private readonly RioScnScriptFormat _format = new();

    /// <summary>The script, and where its two menu blocks and their references are.</summary>
    private static (byte[] Data, int Menu1, int Ref1, int Menu2, int Ref2) Script()
    {
        var bytes = new List<byte> { 0x1E, 0x00, 0xCF, 0x03, 0x00, 0x00 };

        // A jump that isn't a menu: what follows it isn't a block of strings.
        int jumpTarget = 0;
        bytes.AddRange([0x58, 0x02, 0x84]);
        int jumpAt = bytes.Count;
        bytes.AddRange([0, 0, 0, 0, 0xF4, 0x01, 0x0E, 0xA7, 0x00]);

        // 2.48: count, then the options.
        int menu1 = Menu(bytes, [], ["実は彼女なんだ", "ただの従妹だ"]);
        int ref1 = Reference(bytes, menu1);

        // 2.50: count, then a value byte before each option.
        int menu2 = Menu(bytes, [0, 1, 2], ["Go with Mari.", "Follow Calen.", "Call up Aoi."]);
        int ref2 = Reference(bytes, menu2);

        jumpTarget = bytes.Count;
        bytes.AddRange([0x6C, 0x02]);
        byte[] data = [.. bytes];
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(jumpAt), jumpTarget);
        return (data, menu1, ref1, menu2, ref2);
    }

    /// <summary>"goto end", then the block; returns the block's offset.</summary>
    private static int Menu(List<byte> bytes, byte[] values, string[] options)
    {
        bytes.AddRange([0x58, 0x02, 0x84]);
        int endAt = bytes.Count;
        bytes.AddRange([0, 0, 0, 0]);
        int start = bytes.Count;
        bytes.Add((byte)options.Length);
        for (int i = 0; i < options.Length; i++)
        {
            if (values.Length > 0)
            {
                bytes.Add(values[i]);
            }

            bytes.AddRange(RioText.ShiftJis.GetBytes(options[i]));
            bytes.Add(0);
        }

        byte[] end = BitConverter.GetBytes(bytes.Count);
        for (int i = 0; i < 4; i++)
        {
            bytes[endAt + i] = end[i];
        }

        return start;
    }

    /// <summary>"p := block", then the menu instruction; returns the offset of the address operand.</summary>
    private static int Reference(List<byte> bytes, int block)
    {
        bytes.AddRange([0xCF, 0x03, 0x01, 0x00, 0x12, (byte)'p', 0x00, 0x8E, 0x03]);
        int at = bytes.Count;
        bytes.Add(0x84);
        bytes.AddRange(BitConverter.GetBytes(block));
        bytes.AddRange([0x92, (byte)'p', 0x00, 0x83, 0x02, 0x04, 0xFF, 0xFF, 0xFF, 0xFF]);
        return at;
    }

    /// <summary>The options of the block an address operand points at.</summary>
    private static List<string> ReadBlock(byte[] data, int reference, bool valued)
    {
        int at = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(reference + 1));
        int count = data[at++];
        var options = new List<string>();
        for (int i = 0; i < count; i++)
        {
            if (valued)
            {
                Assert.AreEqual(i, data[at++], "The value byte is kept.");
            }

            int zero = Array.IndexOf(data, (byte)0, at);
            options.Add(RioText.ShiftJis.GetString(data, at, zero - at));
            at = zero + 1;
        }

        return options;
    }

    [TestMethod]
    public void Extract_GivesEachOptionOfBothLayouts_AsAChoice()
    {
        (byte[] data, _, _, _, _) = Script();

        IReadOnlyList<TextUnit> units = _format.Extract(Path, data, Profile);

        CollectionAssert.AreEqual(
            new[] { "SRC_MAIN.SCN#m01.1", "SRC_MAIN.SCN#m01.2", "SRC_MAIN.SCN#m02.1", "SRC_MAIN.SCN#m02.2", "SRC_MAIN.SCN#m02.3" },
            units.Select(u => u.Id).ToArray());
        CollectionAssert.AreEqual(
            new[] { "実は彼女なんだ", "ただの従妹だ", "Go with Mari.", "Follow Calen.", "Call up Aoi." },
            units.Select(u => u.Source).ToArray());
        Assert.IsTrue(units.All(u => u.Kind == TextKind.Choice));
        Assert.AreEqual("menu 2", units[3].Context!.Label);
        Assert.AreEqual("Option 2 of 3: Go with Mari. / Follow Calen. / Call up Aoi.", units[3].Context!.Note);
    }

    [TestMethod]
    public void Inject_AppendsTranslatedMenus_AndRepointsTheirReferences_MovingNothing()
    {
        (byte[] data, int menu1, int ref1, int menu2, int ref2) = Script();
        var translations = new Dictionary<string, string>
        {
            ["SRC_MAIN.SCN#m01.2"] = "She’s just my cousin", // curly apostrophe becomes ASCII
            ["SRC_MAIN.SCN#m02.1"] = "Go with Mari, of course.",
        };

        byte[] patched = _format.Inject(Path, data, new PatchContent(translations, PatchContent.NoNames), Profile);

        CollectionAssert.AreEqual(new[] { "実は彼女なんだ", "She's just my cousin" }, ReadBlock(patched, ref1, valued: false));
        CollectionAssert.AreEqual(new[] { "Go with Mari, of course.", "Follow Calen.", "Call up Aoi." }, ReadBlock(patched, ref2, valued: true));
        Assert.IsTrue(BinaryPrimitives.ReadInt32LittleEndian(patched.AsSpan(ref1 + 1)) >= data.Length, "The new blocks are appended.");
        byte[] before = patched[..data.Length];
        BinaryPrimitives.WriteInt32LittleEndian(before.AsSpan(ref1 + 1), menu1);
        BinaryPrimitives.WriteInt32LittleEndian(before.AsSpan(ref2 + 1), menu2);
        CollectionAssert.AreEqual(data, before, "Only the two references change; the old blocks stay as they were.");
    }

    [TestMethod]
    public void Inject_WithNothingTranslated_GivesTheSameBytes()
    {
        (byte[] data, _, _, _, _) = Script();

        byte[] patched = _format.Inject(Path, data, new PatchContent(new Dictionary<string, string>(), PatchContent.NoNames), Profile);

        CollectionAssert.AreEqual(data, patched);
    }

    [TestMethod]
    public void AMenuNothingPointsAt_IsLeftOut()
    {
        (byte[] data, _, int ref1, _, _) = Script();
        data[ref1] = 0x04; // no longer an address operand

        IReadOnlyList<TextUnit> units = _format.Extract(Path, data, Profile);

        Assert.AreEqual(3, units.Count);
        Assert.IsTrue(units.All(u => u.Id.Contains("#m01.", StringComparison.Ordinal)), "The 2.50 menu is now the first.");
    }

    [TestMethod]
    public void CheckTranslation_LimitsChoicesTo44ColumnsOnOneLine()
    {
        TextUnit choice = _format.Extract(Path, Script().Data, Profile)[0];
        Assert.AreEqual(0, _format.CheckTranslation(choice, new string('a', 44)).Count);
        StringAssert.Contains(_format.CheckTranslation(choice, new string('a', 45)).Single(), "too long for the menu box");
        StringAssert.Contains(_format.CheckTranslation(choice, new string('あ', 23)).Single(), "46 characters", "Full-width characters take two columns.");
        StringAssert.Contains(_format.CheckTranslation(choice, "one\ntwo").Single(), "one line");
        StringAssert.Contains(_format.CheckTranslation(choice, "{x}").Single(), "braces");
        Assert.AreEqual(0, _format.CheckTranslation(choice, "“Fine,” she said…").Count, "Typography becomes ASCII.");
    }

    private const string StartPath = "START.SCN";
    private const string Disc = "ゲームディスクを挿入して下さい";

    /// <summary>
    /// A made-up START.SCN laid out like the test games' (dev-docs/games/nukitashi.md, "Interface text"): the same
    /// message box twice, one for developers, a menu bar item, text added to a menu item, the label of choices in the
    /// data after a function, and the engine's name, which isn't shown.
    /// </summary>
    private static byte[] StartScript()
    {
        var bytes = new List<byte> { 0x1E, 0x00 };
        void Op(params byte[] code) => bytes.AddRange(code);
        void Str(string text)
        {
            bytes.Add(0x10);
            bytes.AddRange(RioText.ShiftJis.GetBytes(text));
            bytes.Add(0);
        }

        Op(0x80, 0x07); Str(Disc); Str("ぬきたし"); Op(0x04, 0x30, 0, 0, 0);
        Op(0x80, 0x07); Str("$EX,8:ウィンドウ番号エラー"); Str("開発用"); Op(0x04, 0x30, 0, 0, 0);
        Op(0xAC, 0x08, 0x0E, 0x6E, 0x00, 0x04, 0x10, 0, 0, 0, 0x0E, 0x6F, 0x00); Str("終了"); Op(0x04, 0, 0, 0, 0);
        Op(0xD3, 0x02, 0x84, 0xC4, 0xC6, 0x01, 0x00); Str("(標準)");
        Op(0xB2, 0x07); Str("椎名里緒 v2.50");
        Op(0x80, 0x07); Str(Disc); Str("ぬきたし"); Op(0x04, 0x31, 0, 0, 0);
        Op(0x85, 0x02, 0x04, 0, 0, 0, 0, 0x00);
        bytes.AddRange("...\0"u8.ToArray());
        bytes.AddRange(RioText.ShiftJis.GetBytes("《選択肢》"));
        Op(0x00, 0x16, 0x03, 0x6C, 0x02);
        return [.. bytes];
    }

    [TestMethod]
    public void Extract_GivesEachInterfaceText_Once_WithWhereItShowsAndItsRoom()
    {
        IReadOnlyList<TextUnit> units = _format.Extract(StartPath, StartScript(), Profile);

        CollectionAssert.AreEqual(
            new[] { "START.SCN#t001", "START.SCN#t002", "START.SCN#t003", "START.SCN#t004", "START.SCN#t005" },
            units.Select(u => u.Id).ToArray());
        CollectionAssert.AreEqual(new[] { Disc, "ぬきたし", "終了", "(標準)", "《選択肢》" }, units.Select(u => u.Source).ToArray());
        Assert.IsTrue(units.All(u => u.Kind == TextKind.System));
        CollectionAssert.AreEqual(
            new[]
            {
                "message box; at most 30 characters",
                "message box title; at most 8 characters",
                "menu item in the window's menu bar; at most 4 characters",
                "text of a menu item or message; at most 6 characters",
                "label of the choices the player made, in the text history; at most 10 characters",
            },
            units.Select(u => u.Context.Note).ToArray());
    }

    [TestMethod]
    public void Inject_ReplacesInterfaceTextInPlace_EverywhereItIsUsed_PaddedWithSpaces()
    {
        byte[] data = StartScript();
        var translations = new Dictionary<string, string>
        {
            ["START.SCN#t001"] = "Insert the game disc.",
            ["START.SCN#t003"] = "Quit",
            ["START.SCN#t005"] = "Choice",
        };

        byte[] patched = _format.Inject(StartPath, data, new PatchContent(translations, PatchContent.NoNames), Profile);

        Assert.AreEqual(data.Length, patched.Length, "Nothing moves.");
        string text = RioText.LenientShiftJis.GetString(patched);
        Assert.AreEqual(2, text.Split("Insert the game disc.         \0").Length - 1, "Both message boxes, padded to 30 bytes.");
        StringAssert.Contains(text, "\u0010Quit\0");
        StringAssert.Contains(text, "...\0Choice    \0");
        StringAssert.Contains(text, "(標準)", "Untranslated text stays.");
        Assert.IsFalse(text.Contains(Disc, StringComparison.Ordinal));
        CollectionAssert.AreEqual(
            new[] { "ぬきたし", "(標準)" },
            _format.Extract(StartPath, patched, Profile).Select(u => u.Source).ToArray(),
            "The translated texts are no longer Japanese, so they aren't offered again.");
    }

    [TestMethod]
    public void InterfaceText_CantBeLongerThanTheJapanese()
    {
        TextUnit quit = _format.Extract(StartPath, StartScript(), Profile).Single(u => u.Source == "終了");

        Assert.AreEqual(0, _format.CheckTranslation(quit, "Quit").Count);
        Assert.AreEqual("it takes 5 characters, but the script has room for 4 here (full-width characters count 2)", _format.CheckTranslation(quit, "Close").Single());
        StringAssert.Contains(_format.CheckTranslation(quit, "Q\nX").Single(), "one line");

        var content = new PatchContent(new Dictionary<string, string> { [quit.Id] = "Close" }, PatchContent.NoNames);
        StringAssert.Contains(
            Assert.ThrowsExactly<VntException>(() => _format.Inject(StartPath, StartScript(), content, Profile)).Message,
            "longer than the 4 characters the script has room for");
    }

    [TestMethod]
    public void ErrorsOnlyDevelopersSee_AreRecognized()
    {
        foreach (string message in new[]
        {
            "$EX,8:ウィンドウ番号エラー", "emotionコマンドエラー", "使用ルビ数オーバー", "アクションキューバッファオーバー(1)",
            "$L_SMOVIE:切替レイヤムービー数エラー:1", "ERROR : PlayMusic : ファイルサイズオーバー(1)", "qload エラー",
        })
        {
            Assert.IsTrue(ScnStrings.IsForDevelopers(message), message);
        }

        foreach (string message in new[] { "エラー：インストールが正しく行われていません", "CPU が SSE2 をサポートしていません", Disc })
        {
            Assert.IsFalse(ScnStrings.IsForDevelopers(message), message);
        }
    }
}
