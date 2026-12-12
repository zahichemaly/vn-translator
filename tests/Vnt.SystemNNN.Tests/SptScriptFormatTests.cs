using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.SystemNNN.Spt;

namespace Vnt.SystemNNN.Tests;

[TestClass]
public sealed class SptScriptFormatTests
{
    private const string Path = "spt/a01.spt";

    private static readonly GameProfile Profile = new(new JsonObject());

    private static readonly SptScriptFormat Format = new();

    private static SptBuilder Sample() => new()
    {
        Texts =
        {
            "しずる\r\n「おはよう。\r\n　今日もいい天気ね」\r\n",
            "窓の外を見る。\r\n　空が青い#心\r\n",
            "途端に周囲からブーイングの嵐が巻き起こり、\r\n「帰れ！」\r\n",
        },
        Symbols = { "label1", "%#黄見ますか？", "見る", "見ない", "var_a" },
        Choice = (1, [2, 3]),
    };

    private static Dictionary<string, TextUnit> Extract(byte[] data) => Format.Extract(Path, data, Profile).ToDictionary(u => u.Id);

    private static byte[] Inject(
        byte[] data, Dictionary<string, string> translations, Dictionary<string, string>? names = null,
        Dictionary<string, string>? speakers = null, GameProfile? profile = null) =>
        Format.Inject(Path, data, new PatchContent(translations, names ?? new Dictionary<string, string>(), speakers), profile ?? Profile);

    [TestMethod]
    public void Extract_GivesMessagesWithTheirSpeaker_ThenTheChoices()
    {
        IReadOnlyList<TextUnit> units = Format.Extract(Path, Sample().Build(), Profile);

        CollectionAssert.AreEqual(
            new[] { "spt/a01.spt#0", "spt/a01.spt#1", "spt/a01.spt#2", "spt/a01.spt#s1", "spt/a01.spt#s2", "spt/a01.spt#s3" },
            units.Select(u => u.Id).ToArray());
        Assert.AreEqual("しずる", units[0].Speaker);
        Assert.AreEqual("「おはよう。今日もいい天気ね」", units[0].Source, "The rows are joined without their indent.");
        Assert.IsNull(units[1].Speaker);
        Assert.AreEqual("窓の外を見る。空が青い{#心}", units[1].Source, "Codes are placeholders.");
        Assert.IsNull(units[2].Speaker, "A row that ends in 、 is narration, not a name.");
        Assert.AreEqual(TextKind.Choice, units[3].Kind);
        Assert.AreEqual("{%#黄}見ますか？", units[3].Source);
        Assert.AreEqual("question shown with the choices", units[3].Context.Note);
        Assert.AreEqual("見る", units[4].Source);
        Assert.IsNull(units[4].Context.Note);
    }

    [TestMethod]
    public void Inject_NothingTranslated_IsTheOriginal()
    {
        byte[] data = Sample().Build();

        CollectionAssert.AreEqual(data, Inject(data, []));
        CollectionAssert.AreEqual(data, Inject(data, Format.Extract(Path, data, Profile).ToDictionary(u => u.Id, u => u.Source)));
    }

    [TestMethod]
    public void Inject_WritesTheEnglishUnderTheName_WithTheGamesLineBreaks()
    {
        byte[] data = Sample().Build();

        byte[] patched = Inject(data, new() { ["spt/a01.spt#0"] = "“Morning.\nNice weather…”" });

        SptFile script = SptFile.Read(patched);
        Assert.AreEqual("しずる\r\n\"Morning.\r\nNice weather...\"\r\n", NnnText.Decode(script.Texts[0]));
        TextUnit unit = Extract(patched)["spt/a01.spt#0"];
        Assert.AreEqual("しずる", unit.Speaker, "An English line under a Japanese name keeps its speaker.");
        Assert.AreEqual("\"Morning.\nNice weather...\"", unit.Source, "English rows keep their break.");
    }

    [TestMethod]
    public void Inject_TranslatedNames_ReplaceTheFirstRow_OfTranslatedAndUntranslatedLines()
    {
        SptBuilder builder = Sample();
        builder.Texts.Add("しずる\r\n「またね」\r\n");
        byte[] data = builder.Build();

        byte[] patched = Inject(data, new() { ["spt/a01.spt#0"] = "Good morning." }, new() { ["しずる"] = "Shizuru" });

        Dictionary<string, TextUnit> units = Extract(patched);
        Assert.AreEqual("Shizuru", units["spt/a01.spt#0"].Speaker);
        Assert.AreEqual("Good morning.", units["spt/a01.spt#0"].Source);
        Assert.AreEqual("Shizuru", units["spt/a01.spt#3"].Speaker);
        Assert.AreEqual("「またね」", units["spt/a01.spt#3"].Source);
    }

    [TestMethod]
    public void Inject_CodesBecomeSingleByte_AndAHashOfTheTranslationsOwnIsLeftOut()
    {
        byte[] data = Sample().Build();

        byte[] patched = Inject(data, new()
        {
            ["spt/a01.spt#1"] = "I look outside. The sky is blue{#心} #1",
            ["spt/a01.spt#s1"] = "{%#黄}Watch it?",
            ["spt/a01.spt#s2"] = "Watch {{it}}",
        });

        SptFile script = SptFile.Read(patched);
        Assert.AreEqual("I look outside. The sky is blue#h 1\r\n", NnnText.Decode(script.Texts[1]));
        Assert.AreEqual("%#YWatch it?", NnnText.Decode(script.Symbols[1]));
        Assert.AreEqual("Watch {it}", NnnText.Decode(script.Symbols[2]));
        Assert.AreEqual("見ない", NnnText.Decode(script.Symbols[3]));
        Assert.AreEqual("label1", NnnText.Decode(script.Symbols[0]));
    }

    [TestMethod]
    public void Inject_InTheGamesOwnMode_CodesComeBack_AndAHashOfTheTranslationsOwnIsFullWidth()
    {
        var fullWidth = new GameProfile(new JsonObject { ["codeByte"] = 2 });

        byte[] patched = Inject(Sample().Build(), new()
        {
            ["spt/a01.spt#1"] = "I look outside. The sky is blue{#心} #1",
            ["spt/a01.spt#s1"] = "{%#黄}Watch it?",
        }, profile: fullWidth);

        SptFile script = SptFile.Read(patched);
        Assert.AreEqual("I look outside. The sky is blue#心 ＃1\r\n", NnnText.Decode(script.Texts[1]));
        Assert.AreEqual("%#黄Watch it?", NnnText.Decode(script.Symbols[1]));
    }

    [TestMethod]
    public void Inject_ATestPatchsSpeakers_ReplaceOrRemoveTheName()
    {
        byte[] data = Sample().Build();

        byte[] patched = Inject(
            data,
            new() { ["spt/a01.spt#0"] = "T1: narration", ["spt/a01.spt#1"] = "T2: a speaker" },
            new() { ["しずる"] = "Shizuru" },
            new() { ["spt/a01.spt#0"] = "", ["spt/a01.spt#1"] = "Testa" });

        Dictionary<string, TextUnit> units = Extract(patched);
        Assert.IsNull(units["spt/a01.spt#0"].Speaker);
        Assert.AreEqual("T1: narration", units["spt/a01.spt#0"].Source);
        Assert.AreEqual("Testa", units["spt/a01.spt#1"].Speaker);
        Assert.IsTrue(Format.CanSetSpeakers(Path, data));
    }

    [TestMethod]
    public void Inject_RefusesWhatShiftJisCantHold()
    {
        byte[] data = Sample().Build();

        VntException error = Assert.ThrowsExactly<VntException>(() => Inject(data, new() { ["spt/a01.spt#1"] = "Café ☃" }));
        StringAssert.Contains(error.Message, "spt/a01.spt#1");
    }

    [TestMethod]
    public void CheckTranslation_AllowsOnlyPlainAscii_WithoutAHash()
    {
        Assert.AreEqual(0, Format.CheckTranslation("“Quotes” — and dots… – and a dash").Count, "Typography becomes ASCII first.");
        Assert.AreEqual(0, Format.CheckTranslation("Pink{#心}, and {%#黄}a code").Count, "Codes are the game's own.");
        Assert.AreEqual(1, Format.CheckTranslation("A snowman ☃").Count);
        Assert.AreEqual(1, Format.CheckTranslation("Café").Count);
        Assert.AreEqual(1, Format.CheckTranslation("Full-width！").Count);
        StringAssert.Contains(Format.CheckTranslation("Room #5").Single(), "'#'");
    }

    [TestMethod]
    public void CheckTranslation_KeepsAChoiceToOneRow()
    {
        TextUnit Unit(TextKind kind) => new() { Id = "spt/a01.spt#s5", Kind = kind, Source = "先に進まない", Context = new TextContext(0) };
        string fits = "Stay here and look around a little longer first.";
        Assert.AreEqual(48, fits.Length);

        Assert.AreEqual(0, Format.CheckTranslation(Unit(TextKind.Choice), fits).Count, "48 characters fit, as 47 did in the game.");
        Assert.AreEqual(0, Format.CheckTranslation(Unit(TextKind.Choice), "{%#黄}" + fits).Count, "Codes aren't drawn.");
        StringAssert.Contains(Format.CheckTranslation(Unit(TextKind.Choice), "Wait… " + new string('x', 41)).Single(), "49 characters", "'…' is written as '...'.");
        StringAssert.Contains(Format.CheckTranslation(Unit(TextKind.Choice), fits + "!").Single(), "49 characters");
        StringAssert.Contains(Format.CheckTranslation(Unit(TextKind.Choice), "Go\non").Single(), "one line");
        Assert.AreEqual(0, Format.CheckTranslation(Unit(TextKind.Dialogue), fits + fits).Count, "Messages are wrapped instead.");
        Assert.IsTrue(Format.TranslationRules.Any(r => r.Contains("48", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow("しずる", "「おはよう」", true)]
    [DataRow("しずる", "Good morning.", true)]
    [DataRow("Shizuru", "\"Morning.\"", true)]
    [DataRow("???", "Who's there?", true)]
    [DataRow("窓の外を見る。", "　空が青い", false)]
    [DataRow("途端に嵐が巻き起こり、", "「帰れ！」", false)]
    [DataRow("A girl's voice echoing through the cloudless", "darkness.", false)]
    [DataRow("「あ」", "「い」", false)]
    public void IsSpeaker(string first, string second, bool expected) =>
        Assert.AreEqual(expected, SptScriptFormat.IsSpeaker(first, second));

    [TestMethod]
    public void CheckName_ReportsNamesTheGameCantShow()
    {
        Assert.AreEqual(0, Format.CheckName("Shizuru").Count);
        Assert.AreEqual(2, Format.CheckName("「Shizuru").Count, "Not ASCII, and it marks speech.");
        Assert.AreEqual(1, Format.CheckName("Shizuru\nKurosaki").Count);
        Assert.AreEqual(1, Format.CheckName("Maximilian Testa the Second").Count);
        Assert.AreEqual(1, Format.CheckName("しずる").Count);
        Assert.AreEqual(1, Format.CheckName("Guard #2").Count);
    }
}
