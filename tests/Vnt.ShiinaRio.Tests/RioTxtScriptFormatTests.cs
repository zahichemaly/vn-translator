using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.ShiinaRio.Txt;
using Vnt.Testing;

namespace Vnt.ShiinaRio.Tests;

[TestClass]
public sealed class RioTxtScriptFormatTests
{
    private static readonly GameProfile Profile = new(new JsonObject());
    private readonly RioTxtScriptFormat _format = new();

    /// <summary>The shapes of the test game's scripts: comments, commands, speakers, ruby, two rows in one message.</summary>
    private const string Script =
        "\r\n;;① comment\r\n$MUSIC,m\\m01a.ogv,1\r\n\r\n――どぉぉぉぉぉん……。\r\n\r\n" +
        "大地を揺るがす音――_t!250,1,1,そ/其は破滅の先触れ。\r\n\r\n" +
        "$VOICE,v\\RUN0001.ogv,0\r\n【少女１】\r\n「それでも、最後まで戦うべきだ！」\r\n" +
        "【ルナ】,1\r\n「逃がすか！！」\r\n\r\n" +
        "　一行目。\r\n二行目。\r\n\r\n" +
        "“_t!250,2,2,モン/_t!250,5,2,デュナミス/異能”\r\n;end";

    private static byte[] Bytes(string text) => RioText.ShiftJis.GetBytes(text);

    private IReadOnlyList<TextUnit> Extract(string text) => _format.Extract("OP001.TXT", Bytes(text), Profile);

    [TestMethod]
    public void Extract_FindsMessagesSpeakersAndRuby()
    {
        IReadOnlyList<TextUnit> units = Extract(Script);

        CollectionAssert.AreEqual(
            new[] { "OP001.TXT#0", "OP001.TXT#1", "OP001.TXT#2", "OP001.TXT#3", "OP001.TXT#4", "OP001.TXT#5" },
            units.Select(u => u.Id).ToArray());
        Assert.AreEqual("――どぉぉぉぉぉん……。", units[0].Source);
        Assert.IsNull(units[0].Speaker);
        Assert.AreEqual("大地を揺るがす音――[そ]其は破滅の先触れ。", units[1].Source);
        Assert.AreEqual("少女１", units[2].Speaker);
        Assert.AreEqual("ルナ", units[3].Speaker, "Arguments after the name don't belong to it.");
        Assert.AreEqual("一行目。\n二行目。", units[4].Source, "Lines with nothing between them are one message; indentation goes.");
        Assert.AreEqual(new TextContext(5, Line: 15), units[4].Context);
        Assert.AreEqual("“[モン][デュナミス]異能”", units[5].Source);
    }

    [TestMethod]
    public void Extract_ShowsNestedRubyAndDoublesBraces()
    {
        IReadOnlyList<TextUnit> units = Extract("“_t!250,2,2,モン/_t!250,5,2,デュナミス/異能”\r\n\r\n{波括弧}\r\n\r\nA_rB\r\n");

        Assert.AreEqual("“[モン][デュナミス]異能”", units[0].Source);
        Assert.AreEqual("{{波括弧}}", units[1].Source);
        Assert.AreEqual("A\nB", units[2].Source, "The line-break code is a line break.");
    }

    [TestMethod]
    public void Extract_ReadsRubyWhoseLengthsAreWrong()
    {
        // Both kinds are in the test game: the reading runs to the slash, whatever length the code states.
        IReadOnlyList<TextUnit> units = Extract("_t!250,5,4,クリーニング/通常分解もしない\r\n\r\n_t!250,4,1,/ブレード刀だ。\r\n");

        Assert.AreEqual("[クリーニング]通常分解もしない", units[0].Source);
        Assert.AreEqual("ブレード刀だ。", units[1].Source);
    }

    [TestMethod]
    public void Inject_WithoutTranslations_KeepsTheBytes()
    {
        byte[] data = Bytes(Script);

        byte[] result = _format.Inject("OP001.TXT", data, new PatchContent(new Dictionary<string, string>(), PatchContent.NoNames), Profile);

        CollectionAssert.AreEqual(data, result);
    }

    [TestMethod]
    public void Inject_WritesOneLinePerMessage_AndRenamesSpeakers()
    {
        byte[] data = Bytes(Script);
        var translations = new Dictionary<string, string>
        {
            ["OP001.TXT#0"] = "--Boooom...",
            ["OP001.TXT#2"] = "“We fight to the end!”",
            ["OP001.TXT#4"] = "First row,\nsecond row.",
        };
        var names = new Dictionary<string, string> { ["少女１"] = "Girl 1", ["ルナ"] = "Luna" };

        byte[] result = _format.Inject("OP001.TXT", data, new PatchContent(translations, names), Profile);
        string text = RioText.ShiftJis.GetString(result);

        StringAssert.Contains(text, "\r\n--Boooom...\r\n");
        StringAssert.Contains(text, "\r\n【Girl 1】\r\n\"We fight to the end!\"\r\n");
        StringAssert.Contains(text, "\r\n【Luna】,1\r\n「逃がすか！！」\r\n", "The arguments after the name stay.");
        StringAssert.Contains(text, "\r\nFirst row,_rsecond row.\r\n\r\n“_t!250", "Both rows of the message become one line.");
        Assert.IsTrue(text.EndsWith("\r\n;end", StringComparison.Ordinal), "Untouched lines stay, without a line break added.");
        IReadOnlyList<TextUnit> again = _format.Extract("OP001.TXT", result, Profile);
        Assert.AreEqual(6, again.Count);
        Assert.AreEqual("First row,\nsecond row.", again[4].Source);
    }

    [TestMethod]
    public void Inject_SplitMessages_RepeatTheSpeakerLine()
    {
        byte[] data = Bytes("$VOICE,v\\A.ogv,0\r\n【ルナ】,1\r\n「長い台詞」\r\n\r\n短い\r\n");
        var translations = new Dictionary<string, string>
        {
            ["A.TXT#0"] = "Row one\nrow two\nrow three\frow four",
            ["A.TXT#1"] = "First part.\fSecond part.",
        };
        var names = new Dictionary<string, string> { ["ルナ"] = "Luna" };

        byte[] result = _format.Inject("A.TXT", data, new PatchContent(translations, names), Profile);

        Assert.AreEqual(
            "$VOICE,v\\A.ogv,0\r\n【Luna】,1\r\nRow one_rrow two_rrow three\r\n\r\n【Luna】,1\r\nrow four\r\n\r\n" +
            "First part.\r\n\r\nSecond part.\r\n",
            RioText.ShiftJis.GetString(result));
        Assert.IsTrue(_format.CanSplitMessages);
        Assert.AreEqual("\"It's...\" -- 'ok'", _format.PrepareTranslation("“It’s…” — ‘ok’"));
    }

    [TestMethod]
    public void Inject_Speakers_NameANarrationLine_RenameOneLine_OrTakeTheNameAway()
    {
        byte[] data = Bytes("地の文。\r\n\r\n$VOICE,v\\A.ogv,0\r\n【ルナ】,1\r\n「一」\r\n\r\n【ルナ】\r\n「二」\r\n\r\n【少女】\r\n「三」\r\n");
        var translations = new Dictionary<string, string>
        {
            ["A.TXT#0"] = "Named narration.",
            ["A.TXT#1"] = "Another name.",
            ["A.TXT#2"] = "Now narration.",
            ["A.TXT#3"] = "Untouched speaker.",
        };
        var speakers = new Dictionary<string, string> { ["A.TXT#0"] = "Testa", ["A.TXT#1"] = "Maximilian Testa", ["A.TXT#2"] = "" };
        Assert.IsTrue(_format.CanSetSpeakers("A.TXT", data));

        byte[] result = _format.Inject("A.TXT", data, new PatchContent(translations, PatchContent.NoNames, speakers), Profile);

        Assert.AreEqual(
            "【Testa】\r\nNamed narration.\r\n\r\n$VOICE,v\\A.ogv,0\r\n【Maximilian Testa】\r\nAnother name.\r\n\r\n" +
            "Now narration.\r\n\r\n【少女】\r\nUntouched speaker.\r\n",
            RioText.ShiftJis.GetString(result),
            "Speaker lines name one message: added, replaced without the ',1' that hides the plate, or taken away.");
        CollectionAssert.AreEqual(
            new[] { "Testa", "Maximilian Testa", null, "少女" },
            _format.Extract("A.TXT", result, Profile).Select(u => u.Speaker).ToArray());
        Assert.ThrowsExactly<VntException>(
            () => _format.Inject("A.TXT", data, new PatchContent(translations, PatchContent.NoNames, new Dictionary<string, string> { ["A.TXT#0"] = "A name far too long for the plate" }), Profile));
    }

    [TestMethod]
    public void Inject_KeepsUntouchedLinesItCantDecode()
    {
        // 0xFA 0x54 (IBM ¬) isn't in .NET's code page 932. The line is read leniently and written back as it was.
        byte[] data = [.. Bytes("\r\n;"), 0xFA, 0x54, .. Bytes("\r\nあ\r\n")];

        byte[] result = _format.Inject(
            "A.TXT", data, new PatchContent(new Dictionary<string, string> { ["A.TXT#0"] = "Hi" }, PatchContent.NoNames), Profile);

        byte[] expected = [.. Bytes("\r\n;"), 0xFA, 0x54, .. Bytes("\r\nHi\r\n")];
        CollectionAssert.AreEqual(expected, result);
    }

    [TestMethod]
    public void Inject_RefusesWhatTheGameCantShow()
    {
        byte[] data = Bytes("【ルナ】\r\nあ\r\n");
        PatchContent Content(string translation, string name = "Luna") =>
            new(new Dictionary<string, string> { ["A.TXT#0"] = translation }, new Dictionary<string, string> { ["ルナ"] = name });

        Assert.ThrowsExactly<VntException>(() => _format.Inject("A.TXT", data, Content("A {brace}"), Profile));
        Assert.ThrowsExactly<VntException>(() => _format.Inject("A.TXT", data, Content("Café"), Profile));
        Assert.ThrowsExactly<VntException>(() => _format.Inject("A.TXT", data, Content(";comment"), Profile));
        Assert.ThrowsExactly<VntException>(() => _format.Inject("A.TXT", data, Content(" ;comment"), Profile), "The game skipped it.");
        Assert.ThrowsExactly<VntException>(() => _format.Inject("A.TXT", data, Content("Fine.", new string('N', 19)), Profile));
        _format.Inject("A.TXT", data, Content("Fine.", new string('N', 18)), Profile);
    }

    [TestMethod]
    public void CheckTranslation_ReportsCharactersTheGameMisreads()
    {
        Assert.AreEqual(0, _format.CheckTranslation("“Hello,” she said… it's fine—really. 100% (ok) #1 = 1 - 0").Count);
        Assert.AreEqual(1, _format.CheckTranslation("{x}").Count, "Both braces are one problem.");
        Assert.AreEqual(1, _format.CheckTranslation("[yes]").Count, "The sixth test game drops brackets.");
        Assert.AreEqual(4, _format.CheckTranslation("a*b a+b a@b a~b").Count);
        StringAssert.Contains(_format.CheckTranslation("$5").Single(), "'$'");
        StringAssert.Contains(_format.CheckTranslation("snake_case").Single(), "'_'");
        StringAssert.Contains(_format.CheckTranslation("Café").Single(), "'é'");
        StringAssert.Contains(_format.CheckTranslation(";wink").Single(), "comment");
        Assert.AreEqual(3, _format.TranslationRules.Count);
    }

    [TestMethod]
    public void CheckName_LimitsLengthAndCharacters()
    {
        Assert.AreEqual(0, _format.CheckName("Shinkurou Takamine").Count, "18 bytes, the most the name plate showed");
        Assert.AreEqual(0, _format.CheckName("サラリーマン風の男").Count, "The game's own longest name, 18 bytes");
        Assert.AreEqual(1, _format.CheckName("Shinkurou Takamine!").Count, "19 bytes came out garbled");
        Assert.AreEqual(1, _format.CheckName("Shinkurou Takamine of the Night").Count, "31 bytes left the plate empty");
        Assert.AreEqual(1, _format.CheckName("Ren_2").Count);
    }

    [TestMethod]
    public async Task ExtractedFiles_AreCheckedAgainstTheIndex()
    {
        using var temp = new TempDirectory();
        string game = temp.CreateDirectory("game");
        new WarcTestBuilder()
            .Add("OP001.TXT", new byte[20], 120, 0x80000003)
            .Add("OP002.TXT", new byte[20], 50, 0x80000003)
            .Write(Path.Combine(game, "G_T.WAR"));
        string good = temp.CreateDirectory("good");
        File.WriteAllBytes(Path.Combine(good, "OP001.TXT"), new byte[120]);
        File.WriteAllBytes(Path.Combine(good, "OP002.TXT"), new byte[50]);
        File.WriteAllBytes(Path.Combine(good, "README.TXT"), new byte[5]);
        string bad = temp.CreateDirectory("bad");
        File.WriteAllBytes(Path.Combine(bad, "OP001.TXT"), new byte[119]);

        var engine = new ShiinaRioEngine(_ => null);
        PatchEncryptionResult ok = (await engine.LearnPatchEncryptionAsync(game, null, good, temp.Root, CancellationToken.None))!;
        PatchEncryptionResult wrong = (await engine.LearnPatchEncryptionAsync(game, null, bad, temp.Root, CancellationToken.None))!;

        Assert.IsTrue(ok.Ready);
        StringAssert.Contains(ok.Message, "The 2 extracted scripts match");
        StringAssert.Contains(ok.Message, "README.TXT");
        Assert.IsFalse(wrong.Ready);
        StringAssert.Contains(wrong.Message, "OP001.TXT (119 bytes; the index says 120)");
    }
}
