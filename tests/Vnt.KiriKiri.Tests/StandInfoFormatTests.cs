using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.KiriKiri.Stand;
using Vnt.KiriKiri.Text;

namespace Vnt.KiriKiri.Tests;

/// <summary>KAGEX's sprite information files (<see cref="StandInfoFormat"/>), on one laid out like the fourth test game's.</summary>
[TestClass]
public sealed class StandInfoFormatTests
{
    private const string Path = "info/02：如月紅a_info.txt";
    private static readonly GameProfile Profile = new(new JsonObject());
    private readonly StandInfoFormat _format = new();

    /// <summary>Shift-JIS with "\r\n", tab-separated, as the game's files are.</summary>
    private static readonly byte[] Info = KiriKiriText.ShiftJis.GetBytes(string.Join("\r\n",
        "#如月紅ａポーズ",
        "",
        "#dress\t服装名\t種別\t差分名\tレイヤ名",
        "dress\t私服\tdiff\t基本\t私服",
        "dress\t私服\tdiff\t別\t私服２",
        "DRESS\t着物\tdiff\t基本\t着物",
        "dress\tB\tdiff\t基本\tB",
        "",
        "#face\t表情名\tベース指定\tレイヤ名",
        "face\t通常\tbase\t表情/01",
        "face\tジト目\tbase\t表情/08",
        "face\t{記号}\tbase\t表情/09",
        "fgname\t目\t1",
        "#表情/01",
        ""));

    [TestMethod]
    public void CanHandle_SpriteInformationFiles()
    {
        Assert.IsTrue(_format.CanHandle(Path));
        Assert.IsTrue(_format.CanHandle("ROSE_INFO.TXT"));
        Assert.IsFalse(_format.CanHandle("info/readme.txt"));
        Assert.IsTrue(_format.HasShownKeys, "The scripts pick sprites by these names.");
    }

    [TestMethod]
    public void Extract_OffersEachOutfitAndExpressionOnce()
    {
        IReadOnlyList<TextUnit> units = _format.Extract(Path, Info, Profile);

        CollectionAssert.AreEqual(
            new[] { "#4 私服", "#6 着物", "#10 通常", "#11 ジト目" },
            units.Select(u => u.Id[Path.Length..] + " " + u.Source).ToArray(),
            "Once each, with Japanese, and not one a translator would read as a placeholder.");
        Assert.IsTrue(units.All(u => u.Kind == TextKind.System));
        Assert.AreEqual("sprite viewer: an outfit, on a small button", units[0].Context.Note);
        Assert.AreEqual("sprite viewer: an expression, on a small button", units[3].Context.Note);
        Assert.AreEqual(11, units[3].Context.Line);
    }

    [TestMethod]
    public void Inject_LeavesTheFileAsItIs()
    {
        var translations = _format.Extract(Path, Info, Profile).ToDictionary(u => u.Id, u => "English");

        CollectionAssert.AreEqual(Info, _format.Inject(Path, Info, new PatchContent(translations, PatchContent.NoNames), Profile));
    }

    [TestMethod]
    public void CheckTranslation_RefusesALineBreak()
    {
        Assert.AreEqual(0, _format.CheckTranslation("Half-lidded").Count);
        Assert.AreEqual(1, _format.CheckTranslation("Half-\nlidded").Count);
    }
}
