using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.KiriKiri.Ks;
using Vnt.KiriKiri.Text;

namespace Vnt.KiriKiri.Tests;

[TestClass]
public sealed class KsScriptFormatTests
{
    private const string Path = "scenario/test.ks";
    private static readonly GameProfile Profile = new(new JsonObject());
    private readonly KsScriptFormat _format = new();

    /// <summary>
    /// A scenario in the style of the third test game (dev-docs/games/meiki.md), with the other KAG constructs vnt
    /// must handle: speakers, multi-line messages, inline tags, ruby, script and macro blocks, escapes, labels.
    /// <remarks>
    /// Its line breaks are made "\n" explicitly: a raw string takes the source file's line endings, and Git may check
    /// this file out with "\r\n" (core.autocrlf).
    /// </remarks>
    private static readonly string Scenario = ScenarioText.ReplaceLineEndings("\n");

    private const string ScenarioText = """
        ;a comment
        *start|Title
        [cs]
        [name fn="双葉"]「待って」[ps]

        *label2|
        @nm t="ハル"
        　一行目。[r]
        　二行目。[l][r]
        　[ruby text=よ]読む[ps]
        [iscript]
        var x = "[not a tag] text";
        [endscript]
        [macro name=ps2]
        text inside a macro
        [endmacro]
        [ruby text=丶]自分[ps]
        [cs]
        　[[括弧]と{波括弧}[ps]
        *label2|again
        @r
        	　重複ラベル[ps]
        """;

    private static byte[] ShiftJis(string text) => KiriKiriText.ShiftJis.GetBytes(text);

    private static string Decode(byte[] data) => KiriKiriText.Decode(data).Text;

    [TestMethod]
    public void CanHandle_KsFiles()
    {
        Assert.IsTrue(_format.CanHandle("scenario/scenario01-1.ks"));
        Assert.IsTrue(_format.CanHandle("FIRST.KS"));
        Assert.IsFalse(_format.CanHandle("scn/s101.txt.scn"));
    }

    [TestMethod]
    public void Extract_FindsMessagesSpeakersAndInlineTags()
    {
        IReadOnlyList<TextUnit> units = _format.Extract(Path, ShiftJis(Scenario), Profile);

        CollectionAssert.AreEqual(
            new[] { "#start.0", "#label2.0", "#label2.1", "#label2.2", "#label2~2.0" },
            units.Select(u => u.Id[Path.Length..]).ToArray(),
            "IDs follow labels; a label used twice gets ~2; script and macro blocks hold no text.");
        CollectionAssert.AreEqual(new[] { "双葉", "ハル", null, null, null }, units.Select(u => u.Speaker).ToArray());
        Assert.AreEqual("「待って」", units[0].Source);
        Assert.AreEqual("　一行目。\n　二行目。{[l]}\n　[よ]読む", units[1].Source, "[r] is a line break, [l] a placeholder, ruby shown as [よみ]字.");
        Assert.AreEqual("[丶]自分", units[2].Source, "Ruby before the first character belongs to the message.");
        Assert.AreEqual("　[括弧]と{{波括弧}}", units[3].Source, "[[ is a literal bracket; braces are doubled.");
        Assert.AreEqual("　重複ラベル", units[4].Source, "Leading tabs aren't text.");
        Assert.AreEqual("*label2", units[1].Context.Label);
        Assert.IsTrue(units.All(u => u.Kind == TextKind.Dialogue));
    }

    [TestMethod]
    public void Extract_ReadsWindowsLineEndingsTheSame()
    {
        IReadOnlyList<TextUnit> lf = _format.Extract(Path, ShiftJis(Scenario), Profile);
        IReadOnlyList<TextUnit> crlf = _format.Extract(Path, ShiftJis(Scenario.ReplaceLineEndings("\r\n")), Profile);

        CollectionAssert.AreEqual(lf.Select(u => u.Source).ToArray(), crlf.Select(u => u.Source).ToArray());
    }

    [TestMethod]
    public void Inject_SplicesTranslationsAndNamesBackByPosition()
    {
        byte[] original = ShiftJis(Scenario);
        var translations = new Dictionary<string, string>
        {
            [Path + "#start.0"] = "\"Wait!\"",
            [Path + "#label2.0"] = "Line one.\nLine two.{[l]}\nRead.",
            [Path + "#label2.1"] = "*sigh* Myself",
            [Path + "#label2.2"] = "[brackets] and {{braces}}",
        };
        var names = new Dictionary<string, string> { ["双葉"] = "Futaba", ["ハル"] = "Haru Kun" };

        byte[] patched = _format.Inject(Path, original, new PatchContent(translations, names), Profile);

        CollectionAssert.AreEqual(new byte[] { 0xFF, 0xFE }, patched[..2], "Written as UTF-16 with a byte order mark.");
        string expected = Scenario
            .Replace("[name fn=\"双葉\"]「待って」", "[name fn=\"Futaba\"]\"Wait!\"", StringComparison.Ordinal)
            .Replace("@nm t=\"ハル\"", "@nm t=\"Haru Kun\"", StringComparison.Ordinal)
            .Replace("　一行目。[r]\n　二行目。[l][r]\n　[ruby text=よ]読む", "Line one.[r]Line two.[l][r]Read.", StringComparison.Ordinal)
            .Replace("[ruby text=丶]自分", "[ch text=\"*\"]sigh* Myself", StringComparison.Ordinal)
            .Replace("　[[括弧]と{波括弧}", "[[brackets] and {braces}", StringComparison.Ordinal);
        Assert.AreEqual(expected, Decode(patched));

        IReadOnlyList<TextUnit> after = _format.Extract(Path, patched, Profile);
        Assert.AreEqual("Line one.\nLine two.{[l]}\nRead.", after[1].Source);
        Assert.AreEqual("Futaba", after[0].Speaker);
        Assert.AreEqual("　重複ラベル", after[4].Source, "Untranslated messages stay as they were.");
    }

    [TestMethod]
    public void Inject_UnquotedNamesGetQuotesWhenNeeded()
    {
        byte[] original = ShiftJis("[name fn=双葉]「はい」[ps]\n");

        byte[] patched = _format.Inject(Path, original, new PatchContent(new Dictionary<string, string>(), new Dictionary<string, string> { ["双葉"] = "Futaba K." }), Profile);

        Assert.AreEqual("[name fn=\"Futaba K.\"]「はい」[ps]\n", Decode(patched));
    }

    [TestMethod]
    public void Inject_LeavesUntouchedScriptsByteForByte()
    {
        byte[] original = ShiftJis(Scenario);
        IReadOnlyList<TextUnit> units = _format.Extract(Path, original, Profile);

        byte[] same = _format.Inject(Path, original, new PatchContent(units.ToDictionary(u => u.Id, u => u.Source), PatchContent.NoNames), Profile);

        Assert.AreSame(original, same, "Putting the Japanese back changes nothing, not even the encoding.");
    }

    [TestMethod]
    public void ScaledText_SetsTheFontSizeAndPutsItBack()
    {
        Assert.AreEqual("{[font size=31]}A line{[font size=default]}", _format.ScaleText("A line", 90, 35), "31.5 px rounds down.");
        Assert.AreEqual("{[font size=28]}A line{[font size=default]}", _format.ScaleText("A line", 80, 35));
        Assert.AreEqual("{[font size=22]}A line{[font size=default]}", _format.ScaleText("A line", 95, 24));

        byte[] original = ShiftJis(Scenario);
        var translations = new Dictionary<string, string>
        {
            [Path + "#start.0"] = _format.ScaleText("A long line,\nshrunk.", 90, 35)!,
            [Path + "#label2.1"] = _format.ScaleText("*sigh* Myself", 90, 35)!,
        };

        byte[] patched = _format.Inject(Path, original, new PatchContent(translations, PatchContent.NoNames), Profile);

        string expected = Scenario
            .Replace("「待って」", "[font size=31]A long line,[r]shrunk.[font size=default]", StringComparison.Ordinal)
            .Replace("[ruby text=丶]自分", "[font size=31]*sigh* Myself[font size=default]", StringComparison.Ordinal);
        Assert.AreEqual(expected, Decode(patched), "A '*' after the size tag no longer starts the line, so it needs no [ch].");

        IReadOnlyList<TextUnit> after = _format.Extract(Path, patched, Profile);
        Assert.AreEqual(
            "{[font size=31]}A long line,\nshrunk.", after[0].Source,
            "The size tags are inline, so the message stays whole; like any tag after the last text, the closing one stays outside it.");
        Assert.AreEqual("双葉", after[0].Speaker);
    }

    [TestMethod]
    public void AStrayQuoteInATag_DoesNotHideItsEnd()
    {
        // From the third test game: a doubled quote after an attribute value. KAG only treats a quote as quoting
        // when it starts a value, so the tag still ends at its bracket.
        const string script = """
            *label002300|
            [rireki-c fn='通学路' キャラ中央 charac="倉科双葉_50"" leftc="92" topc="-235" exp="a[0] = 1"]
            [name fn="環"]「わかってるよ」[ps]
            """;

        IReadOnlyList<TextUnit> units = _format.Extract(Path, ShiftJis(script), Profile);

        Assert.AreEqual("「わかってるよ」", units.Single().Source, "The tag line isn't text, and ']' inside a quoted value doesn't end it.");
        Assert.AreEqual("環", units.Single().Speaker);
    }

    [TestMethod]
    public void TextAfterAStrayBracket_IsStillText()
    {
        // A typo found in a real game: an extra "]" after a tag, which KAG shows as text.
        IReadOnlyList<TextUnit> units = _format.Extract(Path, ShiftJis("\t[pmacro name=x zoom=300]]\n"), Profile);

        Assert.AreEqual("]", units.Single().Source);
    }

    /// <summary>
    /// A scenario in line mode, in the style of SINCLIENT (dev-docs/games/sinclient.md): name lines, tab-indented text
    /// lines, [nor], spacer rows, KAGEX ruby and a line continuation.
    /// </summary>
    private static readonly string LineMode = """
        *start|プロローグ
        [initscene]
        @メッセージ窓初期化
        【徹/ 】
        	「はあ、はあっ……」

        @SE L06
        	酸素を貪りながら、銃口を保持している。
        ;	a commented-out line
        	死の穴は微細に震えている。[nor]
        	心臓が不規則な拍動を打っている。
        　[nor]
        	ただでさえ[瞠'みは]られていた少女の瞳が。

        [ミーナ voice=1020001]
        【ミーナ/？】
        	「……あ、あ……」
        @SE F03
        	「とおる、さん」
        【徹】
        	「お前も\
        	……」
        """.ReplaceLineEndings("\n");

    [TestMethod]
    public void LineMode_EachTextLineIsAMessage_WithThePagesSpeaker()
    {
        IReadOnlyList<TextUnit> units = _format.Extract(Path, ShiftJis(LineMode), Profile);

        CollectionAssert.AreEqual(
            new[] { "「はあ、はあっ……」", "酸素を貪りながら、銃口を保持している。", "死の穴は微細に震えている。\n心臓が不規則な拍動を打っている。",
                "ただでさえ[みは]瞠られていた少女の瞳が。", "「……あ、あ……」", "「とおる、さん」", "「お前も……」" },
            units.Select(u => u.Source).ToArray(),
            "[nor] joins the next line on a new row; a spacer row stays out; ruby stays in its line; \\ continues the line.");
        CollectionAssert.AreEqual(
            new[] { null, null, null, null, "？", "？", "徹" }, units.Select(u => u.Speaker).ToArray(),
            "A name line names its page, up to the next blank line; the shown name wins over the character's.");
        Assert.AreEqual("spoken by 徹, whose name the game doesn't show", units[0].Context.Note, "A blank shown name hides the speaker.");
        Assert.IsTrue(KagParser.UsesLineMode(LineMode));
        Assert.IsFalse(KagParser.UsesLineMode(Scenario), "Scripts without name lines or [nor] are read as before.");
    }

    [TestMethod]
    public void LineMode_Inject_WritesShownNamesAndKeepsTheLayout()
    {
        byte[] original = ShiftJis(LineMode);
        var translations = new Dictionary<string, string>
        {
            [Path + "#start.0"] = "\"Hah... hah...\"",
            [Path + "#start.2"] = "The barrel trembles.\nMy heart beats wildly.",
            [Path + "#start.3"] = "【Even】 the girl's eyes widened.",
            [Path + "#start.4"] = "\"Ah...\"",
            [Path + "#start.6"] = "\"You too...\"",
        };
        var names = new Dictionary<string, string> { ["徹"] = "Toru", ["？"] = "???" };

        byte[] patched = _format.Inject(Path, original, new PatchContent(translations, names), Profile);

        string expected = LineMode
            .Replace("「はあ、はあっ……」", "\"Hah... hah...\"", StringComparison.Ordinal)
            .Replace("死の穴は微細に震えている。[nor]\n\t心臓が不規則な拍動を打っている。", "The barrel trembles.[r]My heart beats wildly.", StringComparison.Ordinal)
            .Replace("ただでさえ[瞠'みは]られていた少女の瞳が。", "[nul]【Even】 the girl's eyes widened.", StringComparison.Ordinal)
            .Replace("【ミーナ/？】", "【ミーナ/???】", StringComparison.Ordinal)
            .Replace("「……あ、あ……」", "\"Ah...\"", StringComparison.Ordinal)
            .Replace("【徹】", "【徹/Toru】", StringComparison.Ordinal)
            .Replace("「お前も\\\n\t……」", "\"You too...\"", StringComparison.Ordinal);
        Assert.AreEqual(expected, Decode(patched), "The hidden name stays blank; a name with no shown name gets one; the voice name stays.");

        IReadOnlyList<TextUnit> after = _format.Extract(Path, patched, Profile);
        Assert.AreEqual(7, after.Count, "The layout is the same: no line was joined or split.");
        Assert.AreEqual("Toru", after[6].Speaker);
        Assert.AreEqual("【Even】 the girl's eyes widened.", after[3].Source.Replace("{[nul]}", "", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Speakers_TagMode_AddTheScriptsNameTag_ChangeOne_OrRemoveIt()
    {
        string script = "*start|\n[name fn=\"双葉\"]「一」[ps]\n　地の文。[ps]\n@nm t=\"ハル\"\n「三」[ps]\n";
        byte[] original = ShiftJis(script);
        var translations = new Dictionary<string, string> { [Path + "#start.0"] = "One.", [Path + "#start.1"] = "Two.", [Path + "#start.2"] = "Three." };
        var speakers = new Dictionary<string, string> { [Path + "#start.0"] = "", [Path + "#start.1"] = "Testa", [Path + "#start.2"] = "Maximilian Testa" };
        Assert.IsTrue(_format.CanSetSpeakers(Path, original));
        Assert.IsFalse(_format.CanSetSpeakers(Path, ShiftJis("「一」[ps]\n「二」[ps]\n")), "No name tag to copy.");

        byte[] patched = _format.Inject(Path, original, new PatchContent(translations, PatchContent.NoNames, speakers), Profile);

        Assert.AreEqual("*start|\nOne.[ps]\n[name fn=\"Testa\"]Two.[ps]\n@nm t=\"Maximilian Testa\"\nThree.[ps]\n", Decode(patched));
        CollectionAssert.AreEqual(
            new[] { null, "Testa", "Maximilian Testa" }, _format.Extract(Path, patched, Profile).Select(u => u.Speaker).ToArray());
    }

    [TestMethod]
    public void Speakers_LineMode_GiveTheLineAPageOfItsOwn_AndRestoreThePage()
    {
        byte[] original = ShiftJis(LineMode);
        var translations = new Dictionary<string, string>
        {
            [Path + "#start.0"] = "One.",
            [Path + "#start.1"] = "Two.",
            [Path + "#start.2"] = "Row.",
            [Path + "#start.4"] = "Four.",
        };
        var speakers = new Dictionary<string, string>
        {
            [Path + "#start.0"] = "Testa",             // first on its page: the page's name line becomes this line's
            [Path + "#start.1"] = "",                  // narration already: nothing changes
            [Path + "#start.2"] = "Maximilian Testa",  // in the middle of a narration page: a page of its own
            [Path + "#start.4"] = "",                  // first on a named page, which goes on after it
        };
        Assert.IsTrue(_format.CanSetSpeakers(Path, original));

        byte[] patched = _format.Inject(Path, original, new PatchContent(translations, PatchContent.NoNames, speakers), Profile);
        string text = Decode(patched);

        StringAssert.Contains(text, "【徹/Testa】\n\tOne.\n", "The lookup name is the first the script uses.");
        StringAssert.Contains(text, "\t\n【徹/Maximilian Testa】\nRow.\n\n　[nor]", "A blank line before and after the line's own page.");
        StringAssert.Contains(text, "@メッセージ窓初期化\n【徹/Testa】\n");
        StringAssert.Contains(text, "[ミーナ voice=1020001]\n\n\tFour.\n\n【ミーナ/？】\n@SE F03", "The page gets its name line back after the line.");
        IReadOnlyList<TextUnit> after = _format.Extract(Path, patched, Profile);
        CollectionAssert.AreEqual(
            new[] { "One.", "Two.", "Row.", "ただでさえ[みは]瞠られていた少女の瞳が。", "Four.", "「とおる、さん」", "「お前も……」" },
            after.Select(u => u.Source).ToArray());
        CollectionAssert.AreEqual(
            new[] { "Testa", null, "Maximilian Testa", null, null, "？", "徹" }, after.Select(u => u.Speaker).ToArray(),
            "Each test line shows its own speaker; the game's lines after them keep theirs.");
    }

    [TestMethod]
    public void LineMode_Inject_LeavesUntouchedScriptsByteForByte()
    {
        byte[] original = ShiftJis(LineMode);
        IReadOnlyList<TextUnit> units = _format.Extract(Path, original, Profile);

        Assert.AreSame(original, _format.Inject(Path, original, new PatchContent(units.ToDictionary(u => u.Id, u => u.Source), PatchContent.NoNames), Profile));
    }
}
