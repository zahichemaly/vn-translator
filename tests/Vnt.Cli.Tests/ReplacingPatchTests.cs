using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;

namespace Vnt.Cli.Tests;

/// <summary>
/// Patches that replace one of the game's archives, like Shiina Rio's: built from the original, installed with the
/// original renamed to NAME.BAK, which is kept on later installs and read while the patch is installed.
/// </summary>
[TestClass]
public sealed class ReplacingPatchTests
{
    private const string Ch01 = "scenario/ch01.fakescript";

    private static void AssertMentions(string text, string expected) =>
        Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), $"Expected '{expected}' in:\n{text}");

    private static string TranslationFile(string project, string script) =>
        Path.Combine(project, "translation", script.Replace('/', Path.DirectorySeparatorChar) + ".json");

    private static async Task<(TestCli Cli, string Game, string Project)> TranslatedAsync(FakeEngine engine)
    {
        var cli = new TestCli(engine);
        string game = FakeGame.Create(cli.Temp);
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, Ch01), new() { [$"{Ch01}#0001"] = "Good morning!" });
        await cli.RunOkAsync("import");
        return (cli, game, project);
    }

    [TestMethod]
    public async Task Install_RenamesTheOriginalToBak_KeepsItLater_AndUninstallPutsItBack()
    {
        (TestCli cli, string game, string project) = await TranslatedAsync(new FakeEngine { ReplacesArchive = true });
        using TestCli owned = cli;
        string archive = Path.Combine(game, "data.fakearc");
        string bak = archive + ".BAK";
        byte[] original = File.ReadAllBytes(archive);

        await cli.RunOkAsync("repack");
        string built = Path.Combine(project, "build", "data.fakearc");
        Dictionary<string, string> patch = FakeGame.ReadArchive(built);
        Assert.AreEqual("*start\nハル: Good morning!\n今日はいい天気だ。\n# not a line\nハル: 行こう。\n", patch[Ch01]);
        Assert.IsTrue(patch.ContainsKey("images/bg.png"), "The patch keeps the original's other files.");

        CliResult install = await cli.RunOkAsync("install");
        AssertMentions(install.Out, "Renamed the game's own data.fakearc to data.fakearc.BAK");
        CollectionAssert.AreEqual(original, File.ReadAllBytes(bak));
        Assert.AreEqual("ハル: Good morning!", FakeGame.ReadArchive(archive)[Ch01].Split('\n')[1]);
        Assert.IsFalse(File.Exists(built), "The patch is moved into the game folder, not copied.");

        // While installed, unpack reads the original from the .BAK.
        AssertMentions((await cli.RunOkAsync("unpack")).Out, "Kept 1 imported translation.");
        Assert.AreEqual(FakeGame.Chapter1, File.ReadAllText(Path.Combine(project, "raw", "scenario", "ch01.fakescript")));

        // An updated patch replaces ours and keeps the .BAK.
        await cli.RunOkAsync("repack");
        AssertMentions((await cli.RunOkAsync("install")).Out, "Kept data.fakearc.BAK, the original from an earlier install");
        CollectionAssert.AreEqual(original, File.ReadAllBytes(bak));
        AssertMentions((await cli.RunAsync("install")).Err, "Run 'vnt repack' first");

        AssertMentions((await cli.RunOkAsync("uninstall")).Out, "Put the game's own data.fakearc back from data.fakearc.BAK");
        CollectionAssert.AreEqual(original, File.ReadAllBytes(archive));
        Assert.IsFalse(File.Exists(bak));
    }

    [TestMethod]
    public async Task Uninstall_WithoutTheBak_LeavesTheArchiveAlone()
    {
        (TestCli cli, string game, _) = await TranslatedAsync(new FakeEngine { ReplacesArchive = true });
        using TestCli owned = cli;
        await cli.RunOkAsync("repack");
        await cli.RunOkAsync("install");
        File.Delete(Path.Combine(game, "data.fakearc.BAK"));

        CliResult uninstall = await cli.RunOkAsync("uninstall");

        AssertMentions(uninstall.Err, "data.fakearc.BAK isn't in");
        Assert.IsTrue(File.Exists(Path.Combine(game, "data.fakearc")), "It may be the original, so it's never deleted.");
    }

    [TestMethod]
    public async Task Install_RefusesAFolderTheGameDoesntRead_AndInitWarns()
    {
        var engine = new FakeEngine { ReplacesArchive = true, GameFolderProblem = "The game reads its files from D:\\elsewhere." };
        using var cli = new TestCli(engine);
        string game = FakeGame.Create(cli.Temp);

        AssertMentions((await cli.RunOkAsync("init", game)).Err, "warning: The game reads its files from D:\\elsewhere.");
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, Ch01), new() { [$"{Ch01}#0001"] = "Good morning!" });
        await cli.RunOkAsync("import");
        await cli.RunOkAsync("repack");

        AssertMentions((await cli.RunAsync("install")).Err, "The game reads its files from D:\\elsewhere.");
        Assert.IsFalse(File.Exists(Path.Combine(game, "data.fakearc.BAK")), "Nothing in the game folder changes.");
    }
}
