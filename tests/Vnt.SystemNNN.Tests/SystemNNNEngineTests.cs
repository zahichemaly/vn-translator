using System.Text;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Text;

namespace Vnt.SystemNNN.Tests;

/// <summary>The engine on a small game folder: a script, and the settings files the patch edits.</summary>
[TestClass]
public sealed class SystemNNNEngineTests
{
    private string _game = "";

    [TestInitialize]
    public void CreateGame()
    {
        _game = Directory.CreateTempSubdirectory("vnt-nnn-").FullName;
        Directory.CreateDirectory(Path.Combine(_game, "spt"));
        Directory.CreateDirectory(Path.Combine(_game, "init2"));
        File.WriteAllBytes(Path.Combine(_game, "spt", "a01.spt"), new SptBuilder { Texts = { "朝だ。\r\n" }, Symbols = { "x" } }.Build());
        WriteSettings("printmessage.fxf", "fontSize 22\r\nspace 1\r\nwindowMessageNumber 5\r\n");
        WriteSettings("game.fxf", "windowSizeX 800\r\n");
        File.WriteAllText(Path.Combine(_game, "bloodv7.exe"), "");
    }

    [TestCleanup]
    public void DeleteGame() => Directory.Delete(_game, recursive: true);

    private void WriteSettings(string name, string text) =>
        File.WriteAllBytes(Path.Combine(_game, "init2", name), NnnText.Scramble(Encoding.ASCII.GetBytes(text)));

    private static GameProfile Profile(string json = "{}") => new(JsonNode.Parse(json)!.AsObject());

    private string Setting(PatchSetting setting, string key) =>
        NnnSettings.Read(setting.Data, NnnSettings.IsScrambled(setting.Path)).Get(key)!;

    [TestMethod]
    public void Detect_AFolderWithScriptsAndSettings()
    {
        var engine = new SystemNNNEngine();

        Assert.IsTrue(engine.Detect(_game) > 0.5);
        CollectionAssert.AreEqual(new[] { Path.GetFullPath(_game) }, engine.FindArchives(_game, null).ToArray());
        Assert.AreEqual(0, engine.Detect(Path.Combine(_game, "spt")));
    }

    [TestMethod]
    public void TheFiles_AreReadFromTheirOriginals_WhileAPatchIsInstalled()
    {
        File.Move(Path.Combine(_game, "spt", "a01.spt"), Path.Combine(_game, "spt", "a01.spt.BAK"));
        File.WriteAllText(Path.Combine(_game, "spt", "a01.spt"), "the patch's");

        using var reader = new SystemNNNEngine().Archive!.Open(_game);

        CollectionAssert.AreEqual(
            new[] { "spt/a01.spt", "init2/game.fxf", "init2/printmessage.fxf" }, reader.Entries.Select(e => e.Path).ToArray());
        Assert.AreEqual(new FileInfo(Path.Combine(_game, "spt", "a01.spt.BAK")).Length, reader.Entries[0].Size);
    }

    [TestMethod]
    public void PatchSettings_SwitchToSingleByteMode_ByDefault()
    {
        PatchSetting setting = new SystemNNNEngine().PatchSettings(_game, Profile()).Single();

        Assert.AreEqual("init2/game.fxf", setting.Path);
        Assert.AreEqual("1", Setting(setting, "codeByte"));
        Assert.AreEqual("800", Setting(setting, "windowSizeX"));
    }

    [TestMethod]
    public void PatchSettings_TakeTheProfilesValues()
    {
        IReadOnlyList<PatchSetting> settings = new SystemNNNEngine().PatchSettings(_game, Profile("""{"codeByte": 1, "space": 0}"""));

        Assert.AreEqual("0", Setting(settings.Single(s => s.Path == "init2/printmessage.fxf"), "space"));
        Assert.AreEqual("1", Setting(settings.Single(s => s.Path == "init2/game.fxf"), "codeByte"));
    }

    [TestMethod]
    public void PatchSettings_InTheGamesOwnMode_NarrowTheLetterSpacing()
    {
        PatchSetting setting = new SystemNNNEngine().PatchSettings(_game, Profile("""{"codeByte": 2}""")).Single();

        Assert.AreEqual("init2/printmessage.fxf", setting.Path, "The game has codeByte 2 already, as the engine's default.");
        Assert.AreEqual(SystemNNNEngine.EnglishSpace.ToString(System.Globalization.CultureInfo.InvariantCulture), Setting(setting, "space"));
        Assert.AreEqual("22", Setting(setting, "fontSize"));
    }

    [TestMethod]
    public void PatchSettings_WriteNothing_WhenTheGameHasTheValuesAlready()
    {
        WriteSettings("game.fxf", "windowSizeX 800\r\ncodeByte 1\r\n");

        Assert.AreEqual(0, new SystemNNNEngine().PatchSettings(_game, Profile()).Count);
    }

    [TestMethod]
    public void PlayOrder_IsTheScriptList()
    {
        File.WriteAllText(Path.Combine(_game, "spt", "project.xtx"), "sys\r\nop\r\na01\r\n\r\n");

        CollectionAssert.AreEqual(
            new[] { "spt/sys.spt", "spt/op.spt", "spt/a01.spt" }, new SystemNNNEngine().PlayOrder(_game).ToArray());
        File.Delete(Path.Combine(_game, "spt", "project.xtx"));
        Assert.AreEqual(0, new SystemNNNEngine().PlayOrder(_game).Count);
    }

    [TestMethod]
    public async Task SuggestWrap_48Columns_AndTheRowsUnderTheName()
    {
        WrapSettings? wrap = await new SystemNNNEngine().SuggestWrapAsync(_game, _game, null, CancellationToken.None);

        Assert.IsNotNull(wrap);
        Assert.AreEqual(WrapMode.Fixed, wrap.Mode);
        Assert.AreEqual(48, wrap.Width);
        Assert.AreEqual(4, wrap.MaxLines);
    }

    [TestMethod]
    public async Task Inspect_ReportsTheScriptsAndTheMessageWindow()
    {
        InspectionReport report = await new SystemNNNEngine().InspectAsync(_game, null, CancellationToken.None);

        Assert.AreEqual("SystemNNN (bloodv7.exe)", report.Engine);
        string rows = string.Join("\n", report.Sections.SelectMany(s => s.Rows).Select(r => $"{r.Label}: {r.Value}"));
        StringAssert.Contains(rows, "Scripts: 1 in spt, 1 with text");
        StringAssert.Contains(rows, "Letter spacing: 1");
        Assert.IsTrue(report.Findings.Any(f => f.Contains("codeByte 1", StringComparison.Ordinal)));
    }
}
