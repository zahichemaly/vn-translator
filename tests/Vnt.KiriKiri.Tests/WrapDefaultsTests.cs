using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Text;
using Vnt.Testing;

namespace Vnt.KiriKiri.Tests;

[TestClass]
public sealed class WrapDefaultsTests
{
    [TestMethod]
    public void ConfigSettings_AreReadFromKagStyleAssignments()
    {
        const string config = """
            // ◆ マージン
            ;marginL = 8; // 左余白
            ;marginR = 8; // 右余白
            ;ml = 16+210;  // 左端位置
            ;mw = 860-32;   // 幅
            ;mh = 160 - 32;
            ;marginRCh = 2;
            ;defaultFontSize = 24;
            ;defaultPitch = -2;
            // a later layer: only the first assignment counts
            marginL = 90;
            ;defaultLineSpacing = name; // not a number, ignored
            """;

        Dictionary<string, double> values = KiriKiriWrapDefaults.ParseSettings(config);

        Assert.AreEqual(828, values["mw"]);
        Assert.AreEqual(128, values["mh"]);
        Assert.AreEqual(8, values["marginL"]);
        Assert.AreEqual(-2, values["defaultPitch"]);
        Assert.AreEqual(2, values["marginRCh"]);
        Assert.IsFalse(values.ContainsKey("defaultLineSpacing"));
    }

    /// <summary>Runs against the real test game when VNT_TEST_GAME points to it (see docs/TEST-GAME.md).</summary>
    [TestMethod]
    public async Task RealGame_GetsItsMessageWindowAndFont()
    {
        string? game = Environment.GetEnvironmentVariable("VNT_TEST_GAME");
        if (string.IsNullOrEmpty(game))
        {
            Assert.Inconclusive("Set VNT_TEST_GAME to the test game's folder to run this test.");
            return;
        }

        using var temp = new TempDirectory();
        var engine = new KiriKiriEngine();

        WrapSettings? wrap = await engine.SuggestWrapAsync(game, temp.Root, CancellationToken.None);

        Assert.IsNotNull(wrap);
        Assert.AreEqual(WrapMode.Proportional, wrap.Mode);
        Assert.AreEqual(764, wrap.Width, "Config.tjs: 828 px window − 2 × 8 px margins − 2 characters kept free at the right.");
        Assert.AreEqual(24, wrap.FontSize);
        Assert.AreEqual(-2, wrap.Pitch);
        Assert.AreEqual(3, wrap.MaxLines);
        Assert.AreEqual("fonts/font8_24.tft", wrap.Font, "custom.tjs: MessageDefaultFontFace = \"アニト\", mapped to font8.");

        ITextMeasurer measurer = wrap.CreateMeasurer(temp.Root, engine.LoadFont);
        Assert.AreEqual(17, measurer.Width('0'), "19 px advance − 2 px pitch.");
        Assert.AreEqual(measurer.Width('0'), measurer.Width('9'), "Digits share one width, which the wrap-test ruler relies on.");

        // What the game showed in the wrap test: 36 ruler digits per row, and the English row
        // "This line … with the" fitting while one more space didn't. Both must hold for the measured window.
        double digits36 = WordWrapper.Measure(new string('0', 36), measurer);
        double digits37 = WordWrapper.Measure(new string('0', 37), measurer);
        double row = WordWrapper.Measure("This line shows how vnt wraps English text with the", measurer);
        double rowAndSpace = WordWrapper.Measure("This line shows how vnt wraps English text with the ", measurer);
        Assert.IsTrue(Math.Max(digits36, row) < Math.Min(digits37, rowAndSpace), $"{digits36}-{digits37} vs {row}-{rowAndSpace}");
    }
}
