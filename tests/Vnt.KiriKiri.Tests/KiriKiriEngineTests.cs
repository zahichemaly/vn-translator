using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Testing;

namespace Vnt.KiriKiri.Tests;

[TestClass]
public sealed class KiriKiriEngineTests
{
    private readonly KiriKiriEngine _engine = new();

    private static string GameWith(TempDirectory temp, params string[] files)
    {
        string game = temp.CreateDirectory("game");
        foreach (string file in files)
        {
            File.WriteAllText(Path.Combine(game, file), "");
        }

        return game;
    }

    [TestMethod]
    public async Task Inspect_NamesTheEngineVersionFromTheExecutable()
    {
        using var temp = new TempDirectory();
        string game = GameWith(temp, "data.xp3");
        File.WriteAllBytes(Path.Combine(game, "krkr.exe"), System.Text.Encoding.Unicode.GetBytes("…TVP(KIRIKIRI) Z core…"));
        using var other = new TempDirectory();
        string noExe = other.CreateDirectory("game");

        InspectionReport report = await _engine.InspectAsync(game, null, CancellationToken.None);
        InspectionReport unknown = await _engine.InspectAsync(noExe, null, CancellationToken.None);

        Assert.AreEqual("KiriKiri Z (krkr.exe)", report.Engine);
        Assert.IsNull(unknown.Engine, "Without an executable, only the engine's name is known.");
    }

    [TestMethod]
    public void Detect_IsSureWithDataXp3()
    {
        using var temp = new TempDirectory();
        Assert.AreEqual(1.0, _engine.Detect(GameWith(temp, "data.xp3", "game.exe")));
    }

    [TestMethod]
    public void Detect_IsFairlySureWithOtherXp3Files()
    {
        using var temp = new TempDirectory();
        Assert.AreEqual(0.8, _engine.Detect(GameWith(temp, "scenario.xp3")));
    }

    [TestMethod]
    public void Detect_IsNotSureWithoutXp3Files()
    {
        using var temp = new TempDirectory();
        Assert.AreEqual(0.0, _engine.Detect(GameWith(temp, "game.exe")));
        Assert.AreEqual(0.0, _engine.Detect(temp.Combine("missing")));
    }

    [TestMethod]
    public void FindArchives_ListsThemInLoadOrder()
    {
        using var temp = new TempDirectory();
        string game = GameWith(temp, "patch2.xp3", "voice.xp3", "data.xp3", "patch.xp3", "evimage.xp3", "readme.txt", "patch10.xp3");

        string[] names = _engine.FindArchives(game, null).Select(p => Path.GetFileName(p)).ToArray();

        CollectionAssert.AreEqual(
            new[] { "data.xp3", "evimage.xp3", "voice.xp3", "patch.xp3", "patch2.xp3", "patch10.xp3" }, names);
    }

    [TestMethod]
    public void FindArchives_LeavesOutOurOwnPatch()
    {
        using var temp = new TempDirectory();
        string game = GameWith(temp, "data.xp3", "patch.xp3", "patch2.xp3");

        string[] names = _engine.FindArchives(game, "PATCH2.xp3").Select(p => Path.GetFileName(p)).ToArray();

        CollectionAssert.AreEqual(new[] { "data.xp3", "patch.xp3" }, names);
    }

    [TestMethod]
    [DataRow("patch.xp3", new[] { "data.xp3" })]
    [DataRow("patch2.xp3", new[] { "data.xp3", "patch.xp3" })]
    [DataRow("patch4.xp3", new[] { "data.xp3", "patch.xp3", "patch3.xp3" })]
    [DataRow("patch.xp3", new[] { "data.xp3", "patchy.xp3", "patch1.xp3" })]
    public void ChoosePatchFileName_LoadsAfterEveryExistingPatch(string expected, string[] files)
    {
        using var temp = new TempDirectory();
        Assert.AreEqual(expected, _engine.ChoosePatchFileName(GameWith(temp, files)));
    }

    [TestMethod]
    public void PatchEntries_AreStoredByFileName()
    {
        // The game reads patch archives flat: "パッチ内サブフォルダは使えない" (system/Initialize.tjs).
        Assert.AreEqual("1_01.ks.scn", _engine.GetPatchEntryPath("scn/1_01.ks.scn"));
        Assert.AreEqual("custom.ks", _engine.GetPatchEntryPath("main/custom.ks"));
        Assert.IsNotNull(_engine.Archive);
    }

    [TestMethod]
    public void RootFilesOfDataXp3_CantBeReplaced()
    {
        Assert.IsFalse(_engine.IsReplaceable(@"D:\Game\data.xp3", "AppConfig.tjs"));
        Assert.IsFalse(_engine.IsReplaceable(@"D:\Game\DATA.XP3", "startup.tjs"));
        Assert.IsTrue(_engine.IsReplaceable(@"D:\Game\data.xp3", "system/Utils.tjs"));
        Assert.IsTrue(_engine.IsReplaceable(@"D:\Game\patch.xp3", "1_01.ks.scn"));
    }

    [TestMethod]
    public void UiImages_AreEditablePicturesOutsideTheArt()
    {
        const string data = @"D:\Game\data.xp3";
        Assert.IsTrue(_engine.IsUiImage(data, "uipsd/dialog@終了しますか%layer.png"), "The first test game's yes/no question.");
        Assert.IsTrue(_engine.IsUiImage(data, "image/config-title.png"));
        Assert.IsTrue(_engine.IsUiImage(data, "image/BI03.JPG"));
        Assert.IsTrue(_engine.IsUiImage(null, "sysscn/brows_back.png"), "Files from a folder have no archive.");
        Assert.IsTrue(_engine.IsUiImage(@"D:\Game\patch.xp3", "title_new.png"), "New in a flat patch: nothing says it's art.");

        Assert.IsFalse(_engine.IsUiImage(data, "fgimage/いろは１/a.tlg"), "KiriKiri's own format can't be edited.");
        Assert.IsFalse(_engine.IsUiImage(data, "bgimage/bg01.jpg"));
        Assert.IsFalse(_engine.IsUiImage(@"D:\Game\evimage.xp3", "ev_mina_01a.png"), "The first test game's CGs, at the archive's root.");
        Assert.IsFalse(_engine.IsUiImage(data, "kao/face01.png"), "The third test game's faces.");
        Assert.IsFalse(_engine.IsUiImage(data, "cg-sam/CG01m.png"), "Gallery thumbnails.");
        Assert.IsFalse(_engine.IsUiImage(data, "eff/CG01_0_l.jpg"));
        Assert.IsFalse(_engine.IsUiImage(data, "thum/scthum_a.jpg"));
        Assert.IsFalse(_engine.IsUiImage(data, "rule/uni/01.png"));
        Assert.IsTrue(_engine.IsUiImage(data, "cgmode/button.png"), "cg followed by a letter isn't art.");
        Assert.IsFalse(_engine.IsUiImage(data, "scenario/first.ks"));
    }

    [TestMethod]
    public void OverrideKey_IsTheFileName()
    {
        Assert.AreEqual("1_01.ks.scn", _engine.GetOverrideKey("scn/1_01.ks.scn"));
        Assert.AreEqual(_engine.GetOverrideKey("scn/1_01.ks.scn"), _engine.GetOverrideKey("1_01.KS.scn"));
    }

    /// <summary>Runs against the real test game when VNT_TEST_GAME points to it (see dev-docs/TEST-GAME1.md).</summary>
    [TestMethod]
    public void RealTestGame_IsDetectedAndGetsPatch2()
    {
        string? game = Environment.GetEnvironmentVariable("VNT_TEST_GAME");
        if (string.IsNullOrEmpty(game))
        {
            Assert.Inconclusive("Set VNT_TEST_GAME to the test game's folder to run this test.");
            return;
        }

        Assert.AreEqual(1.0, _engine.Detect(game));
        IReadOnlyList<string> archives = _engine.FindArchives(game, null);
        Assert.AreEqual("data.xp3", Path.GetFileName(archives[0]));
        Assert.AreEqual("patch.xp3", Path.GetFileName(archives[^1]));
        Assert.AreEqual("patch2.xp3", _engine.ChoosePatchFileName(game));
    }
}
