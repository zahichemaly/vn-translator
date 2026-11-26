using System.Buffers.Binary;
using Microsoft.VisualStudio.TestTools.UnitTesting;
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
        Assert.AreEqual(0, _format.CheckTranslation(new string('a', 44)).Count);
        StringAssert.Contains(_format.CheckTranslation(new string('a', 45)).Single(), "too long for the menu box");
        StringAssert.Contains(_format.CheckTranslation(new string('あ', 23)).Single(), "46 characters", "Full-width characters take two columns.");
        StringAssert.Contains(_format.CheckTranslation("one\ntwo").Single(), "one line");
        StringAssert.Contains(_format.CheckTranslation("{x}").Single(), "braces");
        Assert.AreEqual(0, _format.CheckTranslation("“Fine,” she said…").Count, "Typography becomes ASCII.");
    }
}
