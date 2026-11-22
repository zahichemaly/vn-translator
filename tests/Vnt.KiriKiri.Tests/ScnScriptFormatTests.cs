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

    [TestMethod]
    public void CanHandle_OnlyScenarioFiles()
    {
        Assert.IsTrue(_format.CanHandle("scn/1_01.ks.scn"));
        Assert.IsTrue(_format.CanHandle("1_01.KS.SCN"));
        Assert.IsFalse(_format.CanHandle("charvoice.scn"));
        Assert.IsFalse(_format.CanHandle("main/custom.ks"));
    }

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
    [DataRow("[恋]天体", "[恋]天体")]
    [DataRow("{x}", "{{x}}")]
    public void Placeholders_RoundTrip(string raw, string source)
    {
        Assert.AreEqual(source, ScnText.ToSource(raw));
        Assert.AreEqual(raw, ScnText.FromTranslation(source));
    }

    [TestMethod]
    public void UnmatchedBraces_StayAsTheyAre()
    {
        Assert.AreEqual("a { b", ScnText.FromTranslation("a { b"));
        Assert.AreEqual("a } b", ScnText.FromTranslation("a } b"));
    }
}
