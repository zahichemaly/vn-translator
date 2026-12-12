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

    /// <summary>
    /// Chapter 1 is read from data.fakearc and chapter 2 from patch.fakearc (it wins over data.fakearc's copy), so a
    /// patch for both replaces both archives, each with its own .BAK. A later patch for chapter 1 alone puts
    /// patch.fakearc back.
    /// </summary>
    [TestMethod]
    public async Task APatch_ReplacesEveryArchiveItsScriptsComeFrom()
    {
        (TestCli cli, string game, string project) = await TranslatedAsync(new FakeEngine { ReplacesArchive = true });
        using TestCli owned = cli;
        const string ch02 = "scenario/ch02.fakescript";
        FakeGame.Translate(TranslationFile(project, ch02), new() { [$"{ch02}#0001"] = "Hello!" });
        await cli.RunOkAsync("import");
        byte[] data = File.ReadAllBytes(Path.Combine(game, "data.fakearc"));
        byte[] officialPatch = File.ReadAllBytes(Path.Combine(game, "patch.fakearc"));

        CliResult repack = await cli.RunOkAsync("repack");
        AssertMentions(repack.Out, $"Built {Path.Combine(project, "build", "data.fakearc")}");
        AssertMentions(repack.Out, $"Built {Path.Combine(project, "build", "patch.fakearc")}");
        Assert.IsFalse(FakeGame.ReadArchive(Path.Combine(project, "build", "data.fakearc"))["scenario/ch02.fakescript"].Contains("Hello", StringComparison.Ordinal),
            "Chapter 2 goes where the game reads it from, not into data.fakearc.");

        CliResult install = await cli.RunOkAsync("install");
        AssertMentions(install.Out, "Renamed the game's own data.fakearc to data.fakearc.BAK");
        AssertMentions(install.Out, "Renamed the game's own patch.fakearc to patch.fakearc.BAK");
        AssertMentions(install.Out, "Installed data.fakearc, patch.fakearc into");
        Assert.AreEqual("ナツ: Hello!", FakeGame.ReadArchive(Path.Combine(game, "patch.fakearc"))[ch02].Split('\n')[0]);

        // A patch that no longer touches chapter 2 puts patch.fakearc back.
        FakeGame.Translate(TranslationFile(project, ch02), new() { [$"{ch02}#0001"] = "" });
        await cli.RunOkAsync("import");
        await cli.RunOkAsync("repack");
        Assert.IsFalse(File.Exists(Path.Combine(project, "build", "patch.fakearc")), "The stale build is gone.");
        await cli.RunOkAsync("install");
        CollectionAssert.AreEqual(officialPatch, File.ReadAllBytes(Path.Combine(game, "patch.fakearc")));
        Assert.IsFalse(File.Exists(Path.Combine(game, "patch.fakearc.BAK")));

        CliResult uninstall = await cli.RunOkAsync("uninstall");
        AssertMentions(uninstall.Out, "Put the game's own data.fakearc back from data.fakearc.BAK");
        CollectionAssert.AreEqual(data, File.ReadAllBytes(Path.Combine(game, "data.fakearc")));
        CollectionAssert.AreEqual(officialPatch, File.ReadAllBytes(Path.Combine(game, "patch.fakearc")));
    }

    /// <summary>
    /// A file that changes with an archive, like the index of a SystemNNN picture pack, is part of the patch: built beside
    /// it, installed with its original renamed to NAME.BAK, and put back by uninstall.
    /// </summary>
    [TestMethod]
    public async Task AFileThatChangesWithTheArchive_IsReplacedWithIt()
    {
        (TestCli cli, string game, string project) = await TranslatedAsync(new FakeEngine { ReplacesArchive = true, ArchiveCompanion = "data.fakeidx" });
        using TestCli owned = cli;
        string index = Path.Combine(game, "data.fakeidx");
        File.WriteAllText(index, "the game's index");

        CliResult repack = await cli.RunOkAsync("repack");
        AssertMentions(repack.Out, $"Built {Path.Combine(project, "build", "data.fakearc")}");
        AssertMentions(repack.Out, $"Built {Path.Combine(project, "build", "data.fakeidx")}");
        StringAssert.Contains(File.ReadAllText(Path.Combine(project, "project.json")), "\"data.fakeidx\"");

        CliResult install = await cli.RunOkAsync("install");
        AssertMentions(install.Out, "Renamed the game's own data.fakeidx to data.fakeidx.BAK");
        Assert.AreEqual("the index of data.fakearc", File.ReadAllText(index));

        CliResult uninstall = await cli.RunOkAsync("uninstall");
        AssertMentions(uninstall.Out, "Put the game's own data.fakeidx back from data.fakeidx.BAK");
        Assert.AreEqual("the game's index", File.ReadAllText(index));
        Assert.IsFalse(File.Exists(index + ".BAK"));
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
