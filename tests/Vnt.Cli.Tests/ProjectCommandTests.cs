using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Commands;
using Vnt.Cli.Tests.Fakes;

namespace Vnt.Cli.Tests;

[TestClass]
public sealed class ProjectCommandTests
{
    private static void AssertMentions(string text, string expected) =>
        Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), $"Expected '{expected}' in:\n{text}");

    [TestMethod]
    public async Task Init_CreatesTheProjectAndMakesItActive()
    {
        using var cli = new TestCli();
        string game = FakeGame.Create(cli.Temp);

        CliResult result = await cli.RunOkAsync("init", game);

        AssertMentions(result.Out, "It's now the active project. Next: vnt unpack");
        Assert.IsTrue(File.Exists(Path.Combine(cli.ProjectDirectory("Some Game"), "project.json")));
        AssertMentions((await cli.RunOkAsync("projects")).Out, "* Some Game");
    }

    [TestMethod]
    public async Task Init_WithName_UsesThatName()
    {
        using var cli = new TestCli();

        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp), "--name", "My:Game");

        Assert.IsTrue(Directory.Exists(cli.ProjectDirectory("My_Game")), "Characters not allowed in folder names are replaced.");
    }

    [TestMethod]
    public async Task Init_TwiceForTheSameGame_ReactivatesTheProject()
    {
        using var cli = new TestCli();
        string game = FakeGame.Create(cli.Temp);
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp, "Other Game"));

        CliResult again = await cli.RunOkAsync("init", game.ToUpperInvariant() + Path.DirectorySeparatorChar);

        AssertMentions(again.Out, "Project 'Some Game' already exists for this game. It's now the active project.");
        AssertMentions((await cli.RunOkAsync("projects")).Out, "* Some Game");
    }

    [TestMethod]
    public async Task Init_FolderWithoutAKnownEngine_Fails()
    {
        using var cli = new TestCli();

        CliResult result = await cli.RunAsync("init", cli.Temp.CreateDirectory("not a game"));

        Assert.AreEqual(ExitCodes.Error, result.Code);
        AssertMentions(result.Err, "No supported game engine found");
        AssertMentions(result.Err, "Supported engines: Fake.");
    }

    [TestMethod]
    public async Task Init_MissingFolder_Fails()
    {
        using var cli = new TestCli();

        CliResult result = await cli.RunAsync("init", cli.Temp.Combine("missing"));

        Assert.AreEqual(ExitCodes.Error, result.Code);
        AssertMentions(result.Err, "Folder not found");
    }

    [TestMethod]
    public async Task Init_NameAlreadyUsedByAnotherGame_Fails()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp, "Same Name"));
        string otherCopy = cli.Temp.CreateDirectory("elsewhere", "Same Name");
        File.WriteAllText(Path.Combine(otherCopy, FakeEngine.MarkerFile), "fake");

        CliResult result = await cli.RunAsync("init", otherCopy);

        Assert.AreEqual(ExitCodes.Error, result.Code);
        AssertMentions(result.Err, "A project named 'Same Name' already exists. Choose another name with --name <name>.");
    }

    [TestMethod]
    public async Task Init_InATerminal_AsksForTheName_AndEnterKeepsTheFolders()
    {
        using var cli = new TestCli();
        cli.Input.IsInteractive = true;
        cli.Input.Type("");

        CliResult kept = await cli.RunOkAsync("init", FakeGame.Create(cli.Temp, "Some Game"));

        AssertMentions(kept.Out, "Project name [Some Game]: Created project 'Some Game'");
        Assert.IsTrue(Directory.Exists(cli.ProjectDirectory("Some Game")));
    }

    [TestMethod]
    public async Task Init_InATerminal_TakesATypedName_AndAsksAgainWhenItsTaken()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp, "First Game"), "--name", "Taken");
        cli.Input.IsInteractive = true;
        cli.Input.Type("Taken", "Second: Part 2");

        CliResult result = await cli.RunOkAsync("init", FakeGame.Create(cli.Temp, "Second Game"));

        AssertMentions(result.Out, "A project named 'Taken' already exists. Choose another name.");
        AssertMentions(result.Out, "Using 'Second_ Part 2': a folder name can't contain some of those characters.");
        AssertMentions(result.Out, "Created project 'Second_ Part 2'");
        AssertMentions((await cli.RunOkAsync("projects")).Out, "* Second_ Part 2");
    }

    [TestMethod]
    public async Task Init_WithNameOrInAScript_DoesntAsk()
    {
        using var cli = new TestCli();
        cli.Input.IsInteractive = true;

        CliResult named = await cli.RunOkAsync("init", FakeGame.Create(cli.Temp, "One"), "--name", "Chosen");
        cli.Input.IsInteractive = false;
        CliResult scripted = await cli.RunOkAsync("init", FakeGame.Create(cli.Temp, "Two"));

        Assert.IsFalse(named.Out.Contains("Project name [", StringComparison.Ordinal));
        Assert.IsFalse(scripted.Out.Contains("Project name [", StringComparison.Ordinal));
        AssertMentions(scripted.Out, "Created project 'Two'");
    }

    [TestMethod]
    public async Task Projects_WithNone_SaysHowToStart()
    {
        using var cli = new TestCli();

        AssertMentions((await cli.RunOkAsync("projects")).Out, "No projects yet. Create one with: vnt init <game_dir>");
    }

    [TestMethod]
    public async Task Projects_ShowsAHeaderOverTheColumns()
    {
        using var cli = new TestCli();
        string game = FakeGame.Create(cli.Temp, "A");
        await cli.RunOkAsync("init", game);

        string[] lines = (await cli.RunOkAsync("projects")).Out.Split(Environment.NewLine);

        // The header widens the short columns, so each row lines up under it.
        Assert.AreEqual("  NAME  ENGINE  GAME FOLDER", lines[0]);
        Assert.AreEqual($"* A     Fake    {game}", lines[1]);
    }

    [TestMethod]
    public async Task Use_SwitchesTheActiveProject()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp, "First"));
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp, "Second"));

        AssertMentions((await cli.RunOkAsync("use", "first")).Out, "Active project: First");

        CliResult list = await cli.RunOkAsync("projects");
        AssertMentions(list.Out, "* First");
        AssertMentions(list.Out, "  Second");
        AssertMentions((await cli.RunOkAsync("unpack")).Out, "Project: First");
    }

    [TestMethod]
    public async Task Use_UnknownProject_Fails()
    {
        using var cli = new TestCli();

        CliResult result = await cli.RunAsync("use", "nope");

        Assert.AreEqual(ExitCodes.Error, result.Code);
        AssertMentions(result.Err, "No project named 'nope'");
    }

    [TestMethod]
    public async Task Delete_SaysWhatHappens_AsksFirst_AndRecyclesTheActiveProject()
    {
        using var cli = new TestCli();
        string game = FakeGame.Create(cli.Temp);
        await cli.RunOkAsync("init", game);
        string[] gameFiles = Directory.GetFiles(game);
        string folder = cli.ProjectDirectory("Some Game");
        cli.Input.IsInteractive = true;
        cli.Input.Type("y");

        CliResult result = await cli.RunOkAsync("delete");

        AssertMentions(result.Out, "Project: Some Game");
        AssertMentions(result.Out, "Its folder goes to the Recycle Bin:");
        AssertMentions(result.Out, $"  {folder}");
        AssertMentions(result.Out, "The game itself isn't deleted.");
        AssertMentions(result.Out, "It's the active project, so no project will be active.");
        AssertMentions(result.Out, "Delete 'Some Game'? [y/N]: Deleted 'Some Game'. Its folder is in the Recycle Bin, if you want it back.");
        AssertMentions(result.Out, "No project is active now. Choose one with 'vnt use <name>', or create one with 'vnt init <game_dir>'.");
        CollectionAssert.AreEqual(new[] { folder }, cli.Recycled);
        CollectionAssert.AreEqual(gameFiles, Directory.GetFiles(game), "The game folder isn't touched.");
        AssertMentions((await cli.RunOkAsync("projects")).Out, "No projects yet.");
    }

    [TestMethod]
    public async Task Delete_AnsweredNo_KeepsTheProject()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        cli.Input.IsInteractive = true;
        cli.Input.Type("");

        CliResult result = await cli.RunOkAsync("delete");

        AssertMentions(result.Out, "Delete 'Some Game'? [y/N]: Nothing was deleted.");
        Assert.AreEqual(0, cli.Recycled.Count);
        AssertMentions((await cli.RunOkAsync("projects")).Out, "* Some Game");
    }

    [TestMethod]
    public async Task Delete_InAScript_DeletesOnlyWithYes()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));

        CliResult refused = await cli.RunAsync("delete");

        Assert.AreEqual(ExitCodes.Error, refused.Code);
        AssertMentions(refused.Err, "Nothing was deleted: there's no terminal to answer in. Add --yes to delete without asking.");
        Assert.AreEqual(0, cli.Recycled.Count);

        CliResult deleted = await cli.RunOkAsync("delete", "-y");

        Assert.IsFalse(deleted.Out.Contains("[y/N]", StringComparison.Ordinal));
        AssertMentions(deleted.Out, "Deleted 'Some Game'.");
        CollectionAssert.AreEqual(new[] { cli.ProjectDirectory("Some Game") }, cli.Recycled);
    }

    [TestMethod]
    public async Task Delete_WithProject_DeletesThatOne_AndKeepsTheActiveOne()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp, "First"));
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp, "Second"));

        CliResult result = await cli.RunOkAsync("delete", "--project", "First", "--yes");

        AssertMentions(result.Out, "Project: First");
        Assert.IsFalse(result.Out.Contains("no project will be active", StringComparison.Ordinal));
        Assert.IsFalse(result.Out.Contains("No project is active now", StringComparison.Ordinal));
        CollectionAssert.AreEqual(new[] { cli.ProjectDirectory("First") }, cli.Recycled);
        CliResult list = await cli.RunOkAsync("projects");
        AssertMentions(list.Out, "* Second");
        Assert.IsFalse(list.Out.Contains("First", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Delete_WithoutAnActiveProject_ExplainsHowToGetOne()
    {
        using var cli = new TestCli();

        CliResult result = await cli.RunAsync("delete", "--yes");

        Assert.AreEqual(ExitCodes.Error, result.Code);
        AssertMentions(result.Err, "No active project.");
    }

    [TestMethod]
    public async Task Delete_UninstallsTheInstalledPatchFirst()
    {
        using var cli = new TestCli();
        string game = FakeGame.Create(cli.Temp);
        string[] gameFiles = Directory.GetFiles(game).Order(StringComparer.Ordinal).ToArray();
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        FakeGame.Translate(
            Path.Combine(cli.ProjectDirectory("Some Game"), "translation", "scenario", "ch01.fakescript.json"),
            new() { ["scenario/ch01.fakescript#0001"] = "Good morning!" });
        await cli.RunOkAsync("import");
        await cli.RunOkAsync("repack");
        await cli.RunOkAsync("install");
        Assert.IsTrue(File.Exists(Path.Combine(game, "patch2.fakearc")));

        CliResult result = await cli.RunOkAsync("delete", "--yes");

        AssertMentions(result.Out, "Its folder goes to the Recycle Bin, with its translations (1 of 5 lines translated):");
        AssertMentions(result.Out, "Its patch is uninstalled first, and the game files it replaced are put back.");
        AssertMentions(result.Out, "Removed patch2.fakearc from ");
        AssertMentions(result.Out, "Deleted 'Some Game'.");
        CollectionAssert.AreEqual(gameFiles, Directory.GetFiles(game).Order(StringComparer.Ordinal).ToArray(), "The game is as it was.");
    }

    [TestMethod]
    public async Task Delete_ThatWindowsCantRecycle_AndTheUserKeeps_KeepsTheProject()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        cli.KeepFoldersThatCantBeRecycled = true;

        CliResult result = await cli.RunOkAsync("delete", "--yes");

        AssertMentions(result.Out, "Kept 'Some Game': its folder couldn't go to the Recycle Bin.");
        Assert.IsTrue(Directory.Exists(cli.ProjectDirectory("Some Game")));
        AssertMentions((await cli.RunOkAsync("projects")).Out, "* Some Game");
    }

    [TestMethod]
    public async Task ProjectOption_RunsOnAnotherProjectWithoutSwitching()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp, "First"));
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp, "Second"));

        AssertMentions((await cli.RunOkAsync("unpack", "--project", "First")).Out, "Project: First");
        AssertMentions((await cli.RunOkAsync("projects")).Out, "* Second");
    }

    [TestMethod]
    public async Task PipelineCommand_WithoutAnActiveProject_ExplainsHowToGetOne()
    {
        using var cli = new TestCli();

        CliResult result = await cli.RunAsync("unpack");

        Assert.AreEqual(ExitCodes.Error, result.Code);
        AssertMentions(result.Err, "No active project. Create one with 'vnt init <game_dir>' or choose one with 'vnt use <name>'.");
    }

    [TestMethod]
    public async Task Open_OpensTheProjectFolder()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));

        await cli.RunOkAsync("open");

        CollectionAssert.AreEqual(new[] { cli.ProjectDirectory("Some Game") }, cli.Shell.OpenedFolders);
    }

    [TestMethod]
    public async Task App_OpensTheDesktopAppOnTheActiveProject_WithVntsFolder()
    {
        using var cli = new TestCli();
        string app = CreateApp(cli);
        string tool = Path.TrimEndingDirectorySeparator(cli.Services.Paths.ToolDirectory);
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));

        AssertMentions((await cli.RunOkAsync("app")).Out, "Opened the desktop app on 'Some Game'.");

        Assert.AreEqual(1, cli.Shell.StartedApps.Count);
        Assert.AreEqual(app, cli.Shell.StartedApps[0].Path);
        CollectionAssert.AreEqual(
            new[] { "--tool-dir", tool, "--page", "overview", "--project", "Some Game" }, cli.Shell.StartedApps[0].Arguments);
    }

    [TestMethod]
    public async Task App_WithoutAnActiveProject_OpensOnTheProjects_AndWithProject_OnThatOne()
    {
        using var cli = new TestCli();
        CreateApp(cli);

        AssertMentions((await cli.RunOkAsync("app")).Out, "Opened the desktop app.");
        CollectionAssert.AreEqual(
            new[] { "--tool-dir", Path.TrimEndingDirectorySeparator(cli.Services.Paths.ToolDirectory) }, cli.Shell.StartedApps[0].Arguments);

        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp), "--name", "First");
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp, "Other Game"), "--name", "Second");
        await cli.RunOkAsync("app", "--project", "First");
        CollectionAssert.AreEqual(new[] { "--page", "overview", "--project", "First" }, cli.Shell.StartedApps[1].Arguments[2..]);

        CliResult unknown = await cli.RunAsync("app", "--project", "Nothing");
        Assert.AreEqual(ExitCodes.Error, unknown.Code);
        Assert.AreEqual(2, cli.Shell.StartedApps.Count);
    }

    [TestMethod]
    public async Task App_WithoutTheBinFolder_SaysWhereTheAppComesFrom()
    {
        using var cli = new TestCli();

        CliResult result = await cli.RunAsync("app");

        Assert.AreEqual(ExitCodes.Error, result.Code);
        AssertMentions(result.Err, $"there's no {Path.Combine(cli.Services.Paths.ToolDirectory, "bin", "vnt-app.exe")}");
        AssertMentions(result.Err, "It comes in the release zip, in the bin folder");
        Assert.AreEqual(0, cli.Shell.StartedApps.Count);
    }

    [TestMethod]
    public void CommandLine_QuotesEachArgument_KeepingTrailingBackslashes()
    {
        Assert.AreEqual(
            "\"--tool-dir\" \"C:\\Tools\\vnt with space\" \"--project\" \"Some Game\"",
            CommandLine.Join(["--tool-dir", @"C:\Tools\vnt with space", "--project", "Some Game"]));
        Assert.AreEqual("\"C:\\\\\"", CommandLine.Join([@"C:\"]), "C:\\ is read back as C:\\, not as C: and a quote.");
    }

    private static string CreateApp(TestCli cli)
    {
        string app = Path.Combine(cli.Services.Paths.ToolDirectory, "bin", "vnt-app.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(app)!);
        File.WriteAllBytes(app, []);
        return app;
    }

    [TestMethod]
    public async Task ConfigGame_PointsTheProjectAtTheMovedGame()
    {
        using var cli = new TestCli();
        string game = FakeGame.Create(cli.Temp);
        await cli.RunOkAsync("init", game);
        string moved = cli.Temp.Combine("moved game");
        Directory.Move(game, moved);

        AssertMentions((await cli.RunOkAsync("config", "game", moved)).Out, $"Game folder for 'Some Game' set to {moved}");
        AssertMentions((await cli.RunOkAsync("unpack")).Out, "Extracted 2 files");
    }

    [TestMethod]
    public async Task ConfigWorkspace_ChangesWhereProjectsAreStored()
    {
        using var cli = new TestCli();
        string workspace = cli.Temp.Combine("my projects");

        await cli.RunOkAsync("config", "workspace", workspace);
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));

        Assert.IsTrue(File.Exists(Path.Combine(workspace, "Some Game", "project.json")));
        AssertMentions((await cli.RunOkAsync("projects")).Out, $"Projects folder: {workspace}");
    }

    [TestMethod]
    public async Task Config_UnknownSetting_IsAUsageError()
    {
        using var cli = new TestCli();

        CliResult result = await cli.RunAsync("config", "colour", "blue");

        Assert.AreEqual(ExitCodes.Usage, result.Code);
        AssertMentions(result.Err, "Unknown setting 'colour'. Use 'game', 'workspace', 'wrap', 'wrap-width', 'wrap-min-scale', 'model' or 'api-key'.");
    }

    [TestMethod]
    public async Task Config_ValuesMustFitTheSetting()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));

        CliResult missing = await cli.RunAsync("config", "game");
        CliResult extra = await cli.RunAsync("config", "wrap", "auto", "now");
        CliResult remove = await cli.RunAsync("config", "wrap", "off", "--remove");

        Assert.AreEqual(ExitCodes.Usage, missing.Code);
        AssertMentions(missing.Err, "Missing <value> for 'game'.");
        AssertMentions(extra.Err, "Unexpected argument 'now'.");
        AssertMentions(remove.Err, "--remove only goes with 'vnt config api-key <provider>'.");
    }
}
