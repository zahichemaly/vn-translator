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
}
