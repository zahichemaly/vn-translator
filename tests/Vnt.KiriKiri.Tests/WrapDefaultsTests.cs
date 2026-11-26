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

    /// <summary>
    /// An encrypted game, set up like the second test game (dev-docs/games/nikuniku.md): nothing readable in the game folder,
    /// the files extracted elsewhere, and the message face registered to a bundled OpenType font.
    /// </summary>
    [TestMethod]
    public async Task ExtractedFiles_GiveTheWindowAndTheRegisteredFont()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.Combine("game"));
        void WriteScript(string relativePath, string text) =>
            File.WriteAllText(temp.WriteFile(relativePath, ""), text, System.Text.Encoding.Unicode); // UTF-16 with a BOM, like the game's

        WriteScript("extracted/main/Config.tjs", """
            ;global.MessageDefaultFontFace = "源ノ角ゴシックB"; // "ＭＳ ゴシック";
            ;marginL = 8;
            ;marginR = 8;
            ;mw = 800-32;
            ;marginRCh = 2;
            ;defaultFontSize = 26;
            """);
        WriteScript("extracted/sysscn/embfontlist.tjs", """
            return [ "SourceHanSansJP-LICENSE.txt", (const)[
            (const)%[ "name"=>"源ノ角ゴシックL", "file"=>"SourceHanSansJP-Light.otf",   "face"=>"源ノ角ゴシック JP Light"   ],
            (const)%[ "name"=>"源ノ角ゴシックB", "file"=>"SourceHanSansJP-Bold.otf",    "face"=>"源ノ角ゴシック JP Bold"    ] ]];
            """);
        File.WriteAllBytes(temp.Combine("extracted", "sysscn", "MTLc3m.ttf"), TestFont.Build());
        File.WriteAllBytes(temp.Combine("extracted", "sysscn", "SourceHanSansJP-Light.otf"), TestFont.Build());
        File.WriteAllBytes(temp.Combine("extracted", "sysscn", "SourceHanSansJP-Bold.otf"), TestFont.Build());
        var engine = new KiriKiriEngine();

        Assert.IsNull(await engine.SuggestWrapAsync(temp.Combine("game"), temp.Combine("project"), null, CancellationToken.None));
        WrapSettings? wrap = await engine.SuggestWrapAsync(
            temp.Combine("game"), temp.Combine("project"), temp.Combine("extracted"), CancellationToken.None);

        Assert.IsNotNull(wrap);
        Assert.AreEqual(700, wrap.Width, "768 px window − 2 × 8 px margins − 2 characters of 26 px.");
        Assert.AreEqual("fonts/SourceHanSansJP-Bold.otf", wrap.Font, "The file registered for the message face, not the first font.");
        Assert.AreEqual(80, wrap.MinScale, "A font drawn at any size lets long lines shrink.");
        Assert.IsTrue(File.Exists(temp.Combine("project", "fonts", "SourceHanSansJP-Bold.otf")));
    }
}
