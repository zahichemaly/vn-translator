using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.KiriKiri.Psb;
using Vnt.KiriKiri.Scn;
using static Vnt.KiriKiri.Tests.PsbTests;

namespace Vnt.KiriKiri.Tests;

[TestClass]
public sealed class ScnScriptFormatTests
{
    private const string Path = "1_01.ks.scn";
    private static readonly GameProfile Profile = new(new JsonObject());
    private readonly ScnScriptFormat _format = new();

    private static PatchContent Lines(Dictionary<string, string> translations) => new(translations, PatchContent.NoNames);

    /// <summary>A scenario in the layout the test game uses: texts are [name, display_name, text, voice, number, state].</summary>
    private static byte[] V1Scenario() => PsbWriter.Write(FileWith(Obj(
        ("name", Str("1_01.ks")),
        ("scenes", List(
            Obj(("label", Str("*init")), ("title", Str("")), ("texts", List()), ("selects", List())),
            Obj(
                ("label", Str("*start")),
                ("title", Str("第一話")),
                ("texts", List(
                    List(PsbNull.Instance, PsbNull.Instance, Str("これは、"), PsbNull.Instance, new PsbInt(88), Obj(("data", List()))),
                    List(Str("ハル"), PsbNull.Instance, Str("「待って！%D500　行かないで」"), List(Str("haru_0001")), new PsbInt(72), Obj()),
                    List(Str("ナツ"), Str("？？？"), Str("誰？{本当に}"), PsbNull.Instance, new PsbInt(10), Obj()))),
                ("selects", List(Obj(("target", Str("*a")), ("text", Str("リンゴ飴？")))))))))));

    /// <summary>
    /// A scenario in the layout the second test game uses (dev-docs/games/nikuniku.md): line breaks are the escape \n, and
    /// some texts end with [nowait, speech_text, search_text].
    /// </summary>
    private static byte[] EscapedScenario() => PsbWriter.Write(FileWith(Obj(
        ("name", Str("s101.txt")),
        ("scenes", List(Obj(
            ("label", Str("*start")),
            ("title", Str("")),
            ("texts", List(
                List(PsbNull.Instance, PsbNull.Instance, Str(@"人間の法律を\n当てはめれば。"), PsbNull.Instance, new PsbInt(64), Obj(),
                    PsbNull.Instance, Str("人間の法律を当てはめれば。"), Str("人間の法律を当てはめれば。")),
                List(Str("美亜"), PsbNull.Instance, Str("「待って」"), PsbNull.Instance, new PsbInt(64), Obj())))))))));

    [TestMethod]
    public void CanHandle_ScnFiles()
    {
        Assert.IsTrue(_format.CanHandle("scn/1_01.ks.scn"));
        Assert.IsTrue(_format.CanHandle("1_01.KS.SCN"));
        Assert.IsTrue(_format.CanHandle("scn/s101.txt.scn"), "Scenarios compiled from .txt sources.");
        Assert.IsTrue(_format.CanHandle("charvoice.scn"), "Read, but data tables have no scenes and so no text.");
        Assert.IsFalse(_format.CanHandle("main/custom.ks"));
    }

    [TestMethod]
    public void NewlineEscapes_ShowAsLineBreaksAndAreWrittenBackAsEscapes()
    {
        const string path = "s101.txt.scn";
        byte[] original = EscapedScenario();

        IReadOnlyList<TextUnit> units = _format.Extract(path, original, Profile);
        Assert.AreEqual("人間の法律を\n当てはめれば。", units[0].Source, "The escape becomes a line break, not a placeholder.");

        byte[] patched = _format.Inject(path, original, Lines(new() { [units[0].Id] = "By human law,\nthat is." }), Profile);
        List<PsbValue> text = SceneText(patched, 0);
        Assert.AreEqual(@"By human law,\nthat is.", ((PsbString)text[2]).Value, "Written in the form the file uses.");

        byte[] restored = _format.Inject(path, patched, Lines(new() { [units[0].Id] = units[0].Source }), Profile);
        Assert.AreEqual(@"人間の法律を\n当てはめれば。", ((PsbString)SceneText(restored, 0)[2]).Value);
    }

    [TestMethod]
    public void SpeechAndSearchCopies_FollowTheTranslation()
    {
        const string path = "s101.txt.scn";
        byte[] original = EscapedScenario();
        IReadOnlyList<TextUnit> units = _format.Extract(path, original, Profile);
        var translations = new Dictionary<string, string>
        {
            [units[0].Id] = "By human{%p-1;} law,\nthat is.",
            [units[1].Id] = "\"Wait.\"",
        };

        byte[] patched = _format.Inject(path, original, Lines(translations), Profile);

        List<PsbValue> first = SceneText(patched, 0);
        Assert.AreEqual(9, first.Count);
        Assert.AreEqual("By human law, that is.", ((PsbString)first[7]).Value, "Speech text: no codes or line breaks.");
        Assert.AreEqual("By human law, that is.", ((PsbString)first[8]).Value, "Search text.");
        Assert.AreEqual(6, SceneText(patched, 1).Count, "Texts without copies don't get any.");

        // An unchanged line keeps its copies, so putting the Japanese back gives the original file.
        byte[] untouched = _format.Inject(path, original, Lines(new() { [units[0].Id] = units[0].Source }), Profile);
        Assert.IsTrue(PsbValue.StructuralEquals(PsbReader.Read(original).Root, PsbReader.Read(untouched).Root));
    }

    [TestMethod]
    public void SpeechAndSearchCopies_InTheV2Layout()
    {
        byte[] data = PsbWriter.Write(FileWith(Obj(("scenes", List(Obj(
            ("label", Str("*a")),
            ("texts", List(List(Str("ハル"), List(List(PsbNull.Instance, Str("一つ目"), Str("ひとつめ"), Str("一つ目"))))))))))));

        byte[] patched = _format.Inject(Path, data, Lines(new() { ["1_01.ks.scn#s0.t0.d0"] = "First" }), Profile);

        List<PsbValue> dialogue = ((PsbList)((PsbList)SceneText(patched, 0)[1]).Items[0]).Items;
        CollectionAssert.AreEqual(new[] { "First", "First", "First" }, dialogue.Skip(1).Select(v => ((PsbString)v).Value).ToArray());
    }

    private static List<PsbValue> SceneText(byte[] data, int index) =>
        ((PsbList)((PsbList)((PsbObject)((PsbList)((PsbObject)PsbReader.Read(data).Root)["scenes"]!).Items[0])["texts"]!).Items[index]).Items;

    [TestMethod]
    public void Extract_FindsDialogueChoicesAndTitles()
    {
        IReadOnlyList<TextUnit> units = _format.Extract(Path, V1Scenario(), Profile);

        CollectionAssert.AreEqual(
            new[] { "1_01.ks.scn#s1.title", "1_01.ks.scn#s1.t0", "1_01.ks.scn#s1.t1", "1_01.ks.scn#s1.t2", "1_01.ks.scn#s1.c0" },
            units.Select(u => u.Id).ToArray());
        CollectionAssert.AreEqual(
            new[] { TextKind.Title, TextKind.Dialogue, TextKind.Dialogue, TextKind.Dialogue, TextKind.Choice },
            units.Select(u => u.Kind).ToArray());

        Assert.AreEqual("第一話", units[0].Source);
        Assert.IsNull(units[1].Speaker);
        Assert.AreEqual("ハル", units[2].Speaker);
        Assert.AreEqual("？？？", units[3].Speaker, "The display name wins over the internal name.");
        Assert.AreEqual("「待って！{%D500}　行かないで」", units[2].Source, "Formatting codes become placeholders.");
        Assert.AreEqual("誰？{{本当に}}", units[3].Source, "Literal braces are doubled.");
        Assert.AreEqual("*start", units[1].Context.Label);
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, units.Select(u => u.Context.Order).ToArray());
    }

    [TestMethod]
    public void Inject_ReplacesOnlyTheTranslatedStrings()
    {
        byte[] original = V1Scenario();
        var translations = new Dictionary<string, string>
        {
            ["1_01.ks.scn#s1.t1"] = "\"Wait!{%D500} Don't go.\"",
            ["1_01.ks.scn#s1.c0"] = "Candy apple?",
        };

        byte[] patched = _format.Inject(Path, original, Lines(translations), Profile);

        IReadOnlyList<TextUnit> units = _format.Extract(Path, patched, Profile);
        Assert.AreEqual("\"Wait!{%D500} Don't go.\"", units[2].Source);
        Assert.AreEqual("Candy apple?", units[4].Source);
        Assert.AreEqual("これは、", units[1].Source);

        // Everything else in the file is unchanged: putting the Japanese back gives the original tree.
        var restore = new Dictionary<string, string>
        {
            ["1_01.ks.scn#s1.t1"] = "「待って！{%D500}　行かないで」",
            ["1_01.ks.scn#s1.c0"] = "リンゴ飴？",
        };
        byte[] restored = _format.Inject(Path, patched, Lines(restore), Profile);
        Assert.IsTrue(PsbValue.StructuralEquals(PsbReader.Read(original).Root, PsbReader.Read(restored).Root));
    }

    [TestMethod]
    public void Symbols_InMessages_AreEscaped_SoTheGameShowsThem()
    {
        // KAGEX reads %, $, &, # and \ in message text as codes: "50% & more" stopped Tsukikage with "Syntax error".
        byte[] original = V1Scenario();
        var translations = new Dictionary<string, string>
        {
            ["1_01.ks.scn#s1.title"] = "50% & more",
            ["1_01.ks.scn#s1.t0"] = "50% & more{%D500}",
            ["1_01.ks.scn#s1.c0"] = "50% & more",
        };

        byte[] patched = _format.Inject(Path, original, Lines(translations), Profile);

        var scene = (PsbObject)((PsbList)((PsbObject)PsbReader.Read(patched).Root)["scenes"]!).Items[1];
        List<PsbValue> message = ((PsbList)((PsbList)scene["texts"]!).Items[0]).Items;
        Assert.AreEqual(@"50\% \& more%D500", ((PsbString)message[2]).Value, "The message; the placeholder stays a code.");
        Assert.AreEqual("50% & more", ((PsbString)scene["title"]!).Value, "Titles may be drawn as they are.");
        Assert.AreEqual("50% & more", ((PsbString)((PsbObject)((PsbList)scene["selects"]!).Items[0])["text"]!).Value, "So may choices.");

        const string path = "s101.txt.scn";
        byte[] escaped = EscapedScenario();
        IReadOnlyList<TextUnit> units = _format.Extract(path, escaped, Profile);
        List<PsbValue> withCopies = SceneText(_format.Inject(path, escaped, Lines(new() { [units[0].Id] = "50% & more" }), Profile), 0);
        Assert.AreEqual(@"50\% \& more", ((PsbString)withCopies[2]).Value);
        Assert.AreEqual("50% ＆ more", ((PsbString)withCopies[7]).Value, "The speech copy: plain text, without a plain &.");
        Assert.AreEqual("50% & more", ((PsbString)withCopies[8]).Value, "The search copy: plain text.");
    }

    [TestMethod]
    public void SpeechCopies_NeverHoldAPlainAmpersandOrDollar_SoTheGameCanEvaluateThem()
    {
        // KAGEX evaluates the speech copy, or the text when there is none, as a TJS string where & and ${ start an
        // expression. A text without copies gets them when its English has one of those characters.
        const string path = "s101.txt.scn";
        byte[] original = EscapedScenario();
        IReadOnlyList<TextUnit> units = _format.Extract(path, original, Profile);

        byte[] patched = _format.Inject(path, original, Lines(new() { [units[0].Id] = "R&D costs $5.", [units[1].Id] = "\"Q&A?\"" }), Profile);

        List<PsbValue> withCopies = SceneText(patched, 0);
        Assert.AreEqual("R＆D costs ＄5.", ((PsbString)withCopies[7]).Value);
        Assert.AreEqual("R&D costs $5.", ((PsbString)withCopies[8]).Value);
        List<PsbValue> added = SceneText(patched, 1);
        Assert.AreEqual(9, added.Count, "Speech and search copies added.");
        Assert.IsInstanceOfType<PsbNull>(added[6], "The nowait value stays empty.");
        Assert.AreEqual("\"Q＆A?\"", ((PsbString)added[7]).Value);
        Assert.AreEqual("\"Q&A?\"", ((PsbString)added[8]).Value);

        byte[] plain = _format.Inject(path, original, Lines(new() { [units[1].Id] = "\"Wait.\"" }), Profile);
        Assert.AreEqual(6, SceneText(plain, 1).Count, "Not needed without those characters.");

        byte[] v2 = PsbWriter.Write(FileWith(Obj(("scenes", List(Obj(
            ("label", Str("*a")),
            ("texts", List(List(Str("ハル"), List(List(PsbNull.Instance, Str("一つ目"))))))))))));
        List<PsbValue> dialogue = ((PsbList)((PsbList)SceneText(_format.Inject(Path, v2, Lines(new() { ["1_01.ks.scn#s0.t0.d0"] = "Q&A" }), Profile), 0)[1]).Items[0]).Items;
        CollectionAssert.AreEqual(new[] { @"Q\&A", "Q＆A", "Q&A" }, dialogue.Skip(1).Select(v => ((PsbString)v).Value).ToArray(), "v2: [display, text, speech, search].");
    }

    [TestMethod]
    public void EscapedSymbols_GetABackslash_ExceptInPlaceholdersAndLineBreaks()
    {
        Assert.AreEqual(@"50\% \& more, \$5 or \#1 a\\b%D500.{x}\n", ScnText.FromTranslation(@"50% & more, $5 or #1 a\b{%D500}.{{x}}\n", escapeSymbols: true));
        Assert.AreEqual(@"a\\", ScnText.FromTranslation(@"a\", escapeSymbols: true), "A backslash at the end.");
        Assert.AreEqual("50% & more", ScnText.FromTranslation("50% & more"), "Only when asked.");
    }

    [TestMethod]
    public void Extract_HandlesTheV2Layout()
    {
        byte[] data = PsbWriter.Write(FileWith(Obj(("scenes", List(Obj(
            ("label", Str("*a")),
            ("texts", List(
                List(Str("ハル"), List(List(PsbNull.Instance, Str("一つ目")), List(Str("ハルちゃん"), Str("二つ目")))),
                List(Str("ナツ"), new PsbInt(3), List(List(PsbNull.Instance, Str("三つ目"))))))))))));

        IReadOnlyList<TextUnit> units = _format.Extract(Path, data, Profile);

        CollectionAssert.AreEqual(
            new[] { "1_01.ks.scn#s0.t0.d0", "1_01.ks.scn#s0.t0.d1", "1_01.ks.scn#s0.t1.d0" },
            units.Select(u => u.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "ハル", "ハルちゃん", "ナツ" }, units.Select(u => u.Speaker).ToArray());

        byte[] patched = _format.Inject(Path, data, Lines(new() { ["1_01.ks.scn#s0.t0.d1"] = "Second" }), Profile);
        Assert.AreEqual("Second", _format.Extract(Path, patched, Profile)[1].Source);
    }

    [TestMethod]
    public void Names_AreTranslatedThroughTheDisplayName()
    {
        var names = new Dictionary<string, string> { ["ハル"] = "Haru", ["？？？"] = "???" };

        byte[] patched = _format.Inject(Path, V1Scenario(), new PatchContent(new Dictionary<string, string>(), names), Profile);

        PsbList texts = (PsbList)((PsbObject)((PsbList)((PsbObject)PsbReader.Read(patched).Root)["scenes"]!).Items[1])["texts"]!;
        List<PsbValue> haru = ((PsbList)texts.Items[1]).Items;
        List<PsbValue> natsu = ((PsbList)texts.Items[2]).Items;
        Assert.AreEqual("ハル", ((PsbString)haru[0]).Value, "The internal name stays, since the game uses it as an ID.");
        Assert.AreEqual("Haru", ((PsbString)haru[1]).Value);
        Assert.AreEqual("ナツ", ((PsbString)natsu[0]).Value);
        Assert.AreEqual("???", ((PsbString)natsu[1]).Value, "An existing display name is translated in place.");
        Assert.IsInstanceOfType<PsbNull>(((PsbList)texts.Items[0]).Items[1], "Narration has no speaker to translate.");
        Assert.AreEqual("Haru", _format.Extract(Path, patched, Profile)[2].Speaker);
    }

    [TestMethod]
    public void Speakers_NameANarrationLine_ChangeOne_OrClearIt()
    {
        var translations = new Dictionary<string, string>
        {
            ["1_01.ks.scn#s1.t0"] = "Named narration.",
            ["1_01.ks.scn#s1.t1"] = "Now narration.",
            ["1_01.ks.scn#s1.t2"] = "Another name.",
        };
        var speakers = new Dictionary<string, string>
        {
            ["1_01.ks.scn#s1.t0"] = "Testa",
            ["1_01.ks.scn#s1.t1"] = "",
            ["1_01.ks.scn#s1.t2"] = "Maximilian Testa",
        };
        Assert.IsTrue(_format.CanSetSpeakers(Path, V1Scenario()));

        byte[] patched = _format.Inject(Path, V1Scenario(), new PatchContent(translations, PatchContent.NoNames, speakers), Profile);

        PsbList texts = (PsbList)((PsbObject)((PsbList)((PsbObject)PsbReader.Read(patched).Root)["scenes"]!).Items[1])["texts"]!;
        List<PsbValue> narration = ((PsbList)texts.Items[0]).Items;
        List<PsbValue> haru = ((PsbList)texts.Items[1]).Items;
        List<PsbValue> natsu = ((PsbList)texts.Items[2]).Items;
        Assert.AreEqual("ハル", ((PsbString)narration[0]).Value, "A name the script uses, for the game's character lookup.");
        Assert.AreEqual("Testa", ((PsbString)narration[1]).Value);
        Assert.IsInstanceOfType<PsbNull>(haru[0]);
        Assert.IsInstanceOfType<PsbNull>(haru[1]);
        Assert.AreEqual(Str("haru_0001").Value, ((PsbString)((PsbList)haru[3]).Items[0]).Value, "The voice stays.");
        Assert.AreEqual("ナツ", ((PsbString)natsu[0]).Value, "A spoken line keeps its character.");
        Assert.AreEqual("Maximilian Testa", ((PsbString)natsu[1]).Value);
        CollectionAssert.AreEqual(
            new[] { "Testa", null, "Maximilian Testa" },
            _format.Extract(Path, patched, Profile).Where(u => u.Kind == TextKind.Dialogue).Select(u => u.Speaker).ToArray());
    }

    [TestMethod]
    public void CheckTranslation_FlagsTextTheGameWouldMisread()
    {
        Assert.AreEqual(0, _format.CheckTranslation("\"Wait!{%D500} Don't go.\" {{braces}} (fine)").Count);
        StringAssert.Contains(_format.CheckTranslation("[Laughs] Hello").Single(), "ruby reading");
        StringAssert.Contains(_format.CheckTranslation("Wait%D500 now").Single(), "'%D500'");
    }

    [TestMethod]
    public void FilesWithoutScenes_HaveNoText()
    {
        byte[] data = PsbWriter.Write(FileWith(Obj(("list", List(Str("x"))))));

        Assert.AreEqual(0, _format.Extract("charvoice.ks.scn", data, Profile).Count);
    }

    [TestMethod]
    [DataRow("plain", "plain")]
    [DataRow("a%D1149　b", "a{%D1149}　b")]
    [DataRow("%f明朝;x%r", "{%f明朝;}x{%r}")]
    [DataRow("#FF0000;赤%C", "{#FF0000;}赤{%C}")]
    [DataRow("そして%p-1;%fＭＳ ゴシック;――%p;%fuser;殺人", "そして{%p-1;}{%fＭＳ ゴシック;}――{%p;}{%fuser;}殺人")]
    [DataRow("a%d50b%w;c", "a{%d50}b{%w;}c")]
    [DataRow(@"\i字下げ\r", @"{\i}字下げ{\r}")]
    [DataRow("[恋]天体", "[恋]天体")]
    [DataRow("{x}", "{{x}}")]
    public void Placeholders_RoundTrip(string raw, string source)
    {
        Assert.AreEqual(source, ScnText.ToSource(raw));
        Assert.AreEqual(raw, ScnText.FromTranslation(source));
    }

    [TestMethod]
    public void ScaledText_UsesTheSizeCodeAndResetsIt()
    {
        const string path = "s101.txt.scn";
        byte[] original = EscapedScenario();
        IReadOnlyList<TextUnit> units = _format.Extract(path, original, Profile);
        string scaled = _format.ScaleText("A long line,\nshrunk.", 90, 24)!;

        byte[] patched = _format.Inject(path, original, Lines(new() { [units[0].Id] = scaled }), Profile);

        List<PsbValue> text = SceneText(patched, 0);
        Assert.AreEqual(@"%90;A long line,\nshrunk.%;", ((PsbString)text[2]).Value, "Draw at 90%, then back to the normal size.");
        Assert.AreEqual("A long line, shrunk.", ((PsbString)text[7]).Value, "The speech copy has no codes.");
        Assert.AreEqual("{%90;}A long line,\nshrunk.{%;}", _format.Extract(path, patched, Profile)[0].Source);
    }

    [TestMethod]
    public void PlainText_DropsCodesAndLineBreaks()
    {
        Assert.AreEqual("And then--murder.", ScnText.ToPlainText("And then{%p-1;}{%fＭＳ ゴシック;}--{%p;}{%fuser;}murder."));
        Assert.AreEqual("One two {braces}", ScnText.ToPlainText("One\ntwo  {{braces}}"));
    }

    [TestMethod]
    public void UnmatchedBraces_StayAsTheyAre()
    {
        Assert.AreEqual("a { b", ScnText.FromTranslation("a { b"));
        Assert.AreEqual("a } b", ScnText.FromTranslation("a } b"));
    }
}
