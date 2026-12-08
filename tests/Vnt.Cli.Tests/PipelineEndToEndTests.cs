using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;

namespace Vnt.Cli.Tests;

/// <summary>The phase 1 goal: the whole pipeline runs on the fake engine without typing a path after init.</summary>
[TestClass]
public sealed class PipelineEndToEndTests
{
    private const string Ch01 = "scenario/ch01.fakescript";
    private const string Ch02 = "scenario/ch02.fakescript";

    private static void AssertMentions(string text, string expected) =>
        Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), $"Expected '{expected}' in:\n{text}");

    private static string TranslationFile(string project, string script) =>
        Path.Combine(project, "translation", script.Replace('/', Path.DirectorySeparatorChar) + ".json");

    [TestMethod]
    public async Task FullPipeline_RunsWithoutPathsAfterInit()
    {
        using var cli = new TestCli();
        string game = FakeGame.Create(cli.Temp);
        string project = cli.ProjectDirectory("Some Game");

        AssertMentions((await cli.RunOkAsync("init", game)).Out, "Created project 'Some Game' (Fake)");

        CliResult unpack = await cli.RunOkAsync("unpack");
        AssertMentions(unpack.Out, "Project: Some Game");
        AssertMentions(unpack.Out, "Extracted 2 files from 2 archives");
        AssertMentions(unpack.Out, "Found 5 lines in 2 scripts.");
        Assert.AreEqual(FakeGame.Chapter2Patched, File.ReadAllText(Path.Combine(project, "raw", "scenario", "ch02.fakescript")),
            "The official patch's version of chapter 2 should win.");
        Assert.IsFalse(File.Exists(Path.Combine(project, "raw", "images", "bg.png")), "Only scripts are extracted by default.");

        await cli.RunOkAsync("export");
        string ch01Json = File.ReadAllText(TranslationFile(project, Ch01));
        AssertMentions(ch01Json, "おはよう！");
        AssertMentions(ch01Json, "\"status\": \"untranslated\"");

        FakeGame.Translate(TranslationFile(project, Ch01), new()
        {
            [$"{Ch01}#0001"] = "Good morning!",
            [$"{Ch01}#0003"] = "Let's go.",
        });
        FakeGame.Translate(TranslationFile(project, Ch02), new() { [$"{Ch02}#0002"] = "See you." });

        AssertMentions((await cli.RunOkAsync("import")).Out, "3 of 5 lines translated");

        CliResult repack = await cli.RunOkAsync("repack");
        AssertMentions(repack.Out, "Patched 2 scripts with 3 translated lines.");
        Assert.IsTrue(File.Exists(Path.Combine(project, "build", "patch2.fakearc")), "patch.fakearc is taken, so ours is patch2.");

        await cli.RunOkAsync("install");
        string installed = Path.Combine(game, "patch2.fakearc");
        Dictionary<string, string> files = FakeGame.ReadArchive(installed);
        Assert.AreEqual("*start\nハル: Good morning!\n今日はいい天気だ。\n# not a line\nハル: Let's go.\n", files[Ch01]);
        Assert.AreEqual("ナツ: こんにちは！\nSee you.\n", files[Ch02]);

        await cli.RunOkAsync("uninstall");
        Assert.IsFalse(File.Exists(installed));
        Assert.IsTrue(File.Exists(Path.Combine(game, "data.fakearc")));
        Assert.IsTrue(File.Exists(Path.Combine(game, "patch.fakearc")));
    }

    [TestMethod]
    public async Task ReviewedText_IsWhatValidateChecks_AndWhatThePatchShows()
    {
        using var cli = new TestCli();
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, Ch01), new() { [$"{Ch01}#0001"] = "Good morning!", [$"{Ch01}#0003"] = "Let's go." });
        FakeGame.Review(TranslationFile(project, Ch01), new() { [$"{Ch01}#0001"] = "Morning, all!", [$"{Ch01}#0003"] = "#Go" });

        AssertMentions((await cli.RunAsync("validate")).Out, $"{Ch01}#0003: starts with '#'");

        FakeGame.Review(TranslationFile(project, Ch01), new() { [$"{Ch01}#0003"] = "" });
        Assert.IsFalse((await cli.RunAsync("validate")).Out.Contains("starts with '#'", StringComparison.Ordinal), "An empty reviewed text leaves the translation.");
        AssertMentions((await cli.RunOkAsync("import")).Out, "2 of 5 lines translated");
        await cli.RunOkAsync("repack");

        Dictionary<string, string> files = FakeGame.ReadArchive(Path.Combine(project, "build", "patch2.fakearc"));
        Assert.AreEqual("*start\nハル: Morning, all!\n今日はいい天気だ。\n# not a line\nハル: Let's go.\n", files[Ch01]);
    }

    [TestMethod]
    public async Task UnpackAgain_KeepsImportedTranslationsAndIgnoresOurInstalledPatch()
    {
        using var cli = new TestCli();
        string game = FakeGame.Create(cli.Temp);
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, Ch01), new() { [$"{Ch01}#0001"] = "Good morning!" });
        await cli.RunOkAsync("import");
        await cli.RunOkAsync("repack");
        await cli.RunOkAsync("install");

        CliResult again = await cli.RunOkAsync("unpack");

        AssertMentions(again.Out, "Kept 1 imported translation.");
        AssertMentions(again.Out, "from 2 archives");
        Assert.AreEqual(FakeGame.Chapter1, File.ReadAllText(Path.Combine(project, "raw", "scenario", "ch01.fakescript")),
            "raw/ must hold the game's original text, not our installed patch.");
    }

    [TestMethod]
    public async Task ExportAgain_KeepsTranslationsNotYetImported()
    {
        using var cli = new TestCli();
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, Ch01), new() { [$"{Ch01}#0002"] = "What nice weather." });

        CliResult again = await cli.RunOkAsync("export");

        AssertMentions(again.Out, "1 translated");
        AssertMentions(File.ReadAllText(TranslationFile(project, Ch01)), "What nice weather.");
    }

    [TestMethod]
    public async Task ChangedLine_MovesItsTranslationToRemoved()
    {
        using var cli = new TestCli();
        string game = FakeGame.Create(cli.Temp);
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, Ch02), new() { [$"{Ch02}#0002"] = "See you." });

        // A game update changes the line.
        FakeGame.WriteArchive(Path.Combine(game, "patch.fakearc"), new() { [Ch02] = "ナツ: こんにちは！\nじゃあね。\n" });
        await cli.RunOkAsync("unpack");
        CliResult export = await cli.RunOkAsync("export");

        AssertMentions(export.Out, "1 translation no longer matched the game's text");
        string json = File.ReadAllText(TranslationFile(project, Ch02));
        AssertMentions(json, "\"removed\"");
        AssertMentions(json, "See you.");
        AssertMentions(json, "じゃあね。");
    }

    [TestMethod]
    public async Task Install_BacksUpAGameFileWithTheSameNameAndUninstallRestoresIt()
    {
        using var cli = new TestCli();
        string game = FakeGame.Create(cli.Temp);
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, Ch01), new() { [$"{Ch01}#0001"] = "Good morning!" });
        await cli.RunOkAsync("import");
        await cli.RunOkAsync("repack");

        // A file with our patch's name appears in the game folder before installing.
        string target = Path.Combine(game, "patch2.fakearc");
        File.WriteAllText(target, "the game's own file");

        AssertMentions((await cli.RunOkAsync("install")).Out, "Backed up the game's own patch2.fakearc");
        Assert.AreNotEqual("the game's own file", File.ReadAllText(target));

        AssertMentions((await cli.RunOkAsync("uninstall")).Out, "Restored the game's own patch2.fakearc");
        Assert.AreEqual("the game's own file", File.ReadAllText(target));
    }

    [TestMethod]
    public async Task UnpackAll_ExtractsEveryFile()
    {
        using var cli = new TestCli();
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));

        AssertMentions((await cli.RunOkAsync("unpack", "--all")).Out, "Extracted 3 files");
        Assert.IsTrue(File.Exists(Path.Combine(project, "raw", "images", "bg.png")));
    }

    [TestMethod]
    public async Task UnpackFromFolder_UsesFilesExtractedElsewhere()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        cli.Temp.WriteFile("extracted/scenario/ch09.fakescript", "ハル: さようなら\n");
        cli.Temp.WriteFile("extracted/readme.txt", "not a script");

        CliResult unpack = await cli.RunOkAsync("unpack", "--from-folder", cli.Temp.Combine("extracted"));

        AssertMentions(unpack.Out, "Extracted 1 file from");
        AssertMentions(unpack.Out, "Found 1 line in 1 script.");
    }

    [TestMethod]
    public async Task Unpack_WithNoReadableScripts_SaysSo()
    {
        // The third test game looked like this before .ks support: no error, no text, no hint.
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        cli.Temp.WriteFile("extracted/scenario/ch09.ks", "*start\n「こんにちは」[p]\n");

        CliResult unpack = await cli.RunOkAsync("unpack", "--from-folder", cli.Temp.Combine("extracted"));

        AssertMentions(unpack.Out, "Found 0 lines in 0 scripts.");
        AssertMentions(unpack.Err, "warning: None of the game's files is a script vnt can read");
        AssertMentions(unpack.Err, "Run 'vnt inspect'");
    }

    [TestMethod]
    public async Task UnpackFromFolder_UsesOneFilePerName()
    {
        // Folders left by other tools can hold copies of the same script; the game finds files by name.
        using var cli = new TestCli(new FakeEngine { OverrideByFileName = true });
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        cli.Temp.WriteFile("extracted/scenario/ch09.fakescript", "ハル: さようなら\n");
        cli.Temp.WriteFile("extracted/translated/ch09.fakescript", "Haru: Goodbye\n");

        CliResult unpack = await cli.RunOkAsync("unpack", "--from-folder", cli.Temp.Combine("extracted"));

        AssertMentions(unpack.Out, "Extracted 1 file from");
        AssertMentions(unpack.Err, "Skipped 1 file with the same name as a file already used");
        AssertMentions(unpack.Err, "kept 'scenario/ch09.fakescript'");
    }

    [TestMethod]
    public async Task Unpack_SkipsScriptsWithoutText()
    {
        using var cli = new TestCli();
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        cli.Temp.WriteFile("extracted/scenario/ch09.fakescript", "ハル: さようなら\n");
        cli.Temp.WriteFile("extracted/scenario/table.fakescript", "");

        CliResult unpack = await cli.RunOkAsync("unpack", "--from-folder", cli.Temp.Combine("extracted"));

        AssertMentions(unpack.Out, "Found 1 line in 1 script.");
        Assert.IsFalse(File.Exists(Path.Combine(project, "store", "scenario", "table.fakescript.json")));
    }

    [TestMethod]
    public async Task UnpackFromFolder_DetectsWordWrapFromTheExtractedFiles()
    {
        // Encrypted games give no wrap settings at init; the extracted files can.
        var engine = new FakeEngine();
        using var cli = new TestCli(engine);
        string project = cli.ProjectDirectory("Some Game");
        AssertMentions((await cli.RunOkAsync("init", FakeGame.Create(cli.Temp))).Out, "Word wrap: not detected");
        cli.Temp.WriteFile("extracted/scenario/ch09.fakescript", "ハル: さようなら\n");
        engine.SuggestedWrap = new Vnt.Core.Text.WrapSettings { Mode = Vnt.Core.Text.WrapMode.Fixed, Width = 40 };

        CliResult unpack = await cli.RunOkAsync("unpack", "--from-folder", cli.Temp.Combine("extracted"));

        AssertMentions(unpack.Out, "Word wrap: ");
        Assert.AreEqual(cli.Temp.Combine("extracted"), engine.LastWrapFolder);
        AssertMentions(File.ReadAllText(Path.Combine(project, "project.json")), "\"width\": 40");

        // Settings the project already has are left alone.
        engine.SuggestedWrap = new Vnt.Core.Text.WrapSettings { Mode = Vnt.Core.Text.WrapMode.Fixed, Width = 99 };
        Assert.IsFalse((await cli.RunOkAsync("unpack", "--from-folder", cli.Temp.Combine("extracted"))).Out.Contains("Word wrap", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task UnpackFromFolder_LearnsPatchEncryption_AndRepackUsesIt()
    {
        var engine = new FakeEngine { PatchEncryption = new(true, "The archives are encrypted; the patch will be encrypted to match.") };
        using var cli = new TestCli(engine);
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        cli.Temp.WriteFile("extracted/scenario/ch09.fakescript", "ハル: さようなら\n");

        AssertMentions((await cli.RunOkAsync("unpack", "--from-folder", cli.Temp.Combine("extracted"))).Out, "the patch will be encrypted to match");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, "scenario/ch09.fakescript"), new() { ["scenario/ch09.fakescript#0001"] = "Goodbye" });
        await cli.RunOkAsync("import");

        AssertMentions((await cli.RunOkAsync("repack")).Out, "(encrypted with the fake key)");
    }

    [TestMethod]
    public async Task UnpackFromFolder_WarnsWhenThePatchCantBeEncrypted()
    {
        var engine = new FakeEngine { PatchEncryption = new(false, "No extracted file matches the archives.") };
        using var cli = new TestCli(engine);
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        cli.Temp.WriteFile("extracted/scenario/ch09.fakescript", "ハル: さようなら\n");

        CliResult unpack = await cli.RunOkAsync("unpack", "--from-folder", cli.Temp.Combine("extracted"));

        AssertMentions(unpack.Err, "warning: No extracted file matches the archives.");
    }

    private const string Encrypted = "The game's archives are encrypted with fake keys.";

    [TestMethod]
    public async Task Unpack_EncryptedArchives_AsksBeforeWorkingOutTheKeys()
    {
        var engine = new FakeEngine { ArchiveKeysQuestion = Encrypted };
        using var cli = new TestCli(engine);
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        cli.Input.IsInteractive = true;
        cli.Input.Type("");

        CliResult unpack = await cli.RunOkAsync("unpack");

        AssertMentions(unpack.Out, Encrypted);
        AssertMentions(unpack.Out, "Work out the keys now? [Y/n]: ");
        AssertMentions(unpack.Out, "Found the fake keys.");
        AssertMentions(unpack.Out, "Found 5 lines in 2 scripts.");
        Assert.AreEqual(1, engine.KeySearches, "Enter means yes.");
        Assert.IsFalse((await cli.RunOkAsync("unpack")).Out.Contains("Work out", StringComparison.Ordinal), "Asked once: the project keeps the keys.");
    }

    [TestMethod]
    public async Task Unpack_EncryptedArchives_No_StopsAndPointsToFromFolder()
    {
        var engine = new FakeEngine { ArchiveKeysQuestion = Encrypted };
        using var cli = new TestCli(engine);
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        cli.Input.IsInteractive = true;
        cli.Input.Type("n");

        CliResult unpack = await cli.RunOkAsync("unpack");

        AssertMentions(unpack.Out, "Nothing was unpacked");
        AssertMentions(unpack.Out, "--from-folder");
        Assert.AreEqual(0, engine.KeySearches);
        Assert.IsFalse(Directory.Exists(Path.Combine(project, "raw")), "Nothing was extracted.");
    }

    [TestMethod]
    public async Task Unpack_EncryptedArchives_WithoutATerminal_NeedsDecrypt()
    {
        var engine = new FakeEngine { ArchiveKeysQuestion = Encrypted };
        using var cli = new TestCli(engine);
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));

        CliResult refused = await cli.RunAsync("unpack");
        Assert.AreEqual(ExitCodes.Error, refused.Code);
        AssertMentions(refused.Err, "vnt unpack --decrypt");
        Assert.AreEqual(0, engine.KeySearches);

        CliResult unpack = await cli.RunOkAsync("unpack", "--decrypt");
        Assert.IsFalse(unpack.Out.Contains("Work out", StringComparison.Ordinal), "--decrypt answers in advance.");
        AssertMentions(unpack.Out, "Found the fake keys.");
        Assert.AreEqual(1, engine.KeySearches);
    }

    [TestMethod]
    public async Task UnpackFromFolder_DoesNotAskForKeys()
    {
        var engine = new FakeEngine { ArchiveKeysQuestion = Encrypted };
        using var cli = new TestCli(engine);
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        cli.Temp.WriteFile("extracted/scenario/ch09.fakescript", "ハル: さようなら\n");

        CliResult unpack = await cli.RunOkAsync("unpack", "--from-folder", cli.Temp.Combine("extracted"));

        Assert.IsFalse(unpack.Out.Contains(Encrypted, StringComparison.Ordinal), "The archives aren't read.");
        Assert.AreEqual(0, engine.KeySearches);
    }

    /// <summary>An engine that knows the game's keys (KiriKiri's cxdec games) encrypts the patch after a normal unpack too.</summary>
    [TestMethod]
    public async Task Unpack_EngineThatKnowsTheGamesKeys_RepackEncryptsThePatch()
    {
        var engine = new FakeEngine { PatchEncryption = new(true, "The archives are encrypted with keys vnt knows.") };
        using var cli = new TestCli(engine);
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));

        AssertMentions((await cli.RunOkAsync("unpack")).Out, "encrypted with keys vnt knows");
        Assert.IsNull(engine.LastEncryptionFolder, "Read from the archives, not a folder.");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, "scenario/ch01.fakescript"), new() { ["scenario/ch01.fakescript#0001"] = "Hello" });
        await cli.RunOkAsync("import");

        AssertMentions((await cli.RunOkAsync("repack")).Out, "(encrypted with the fake key)");
    }

    [TestMethod]
    public async Task Inspect_PrintsTheEnginesReport()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));

        CliResult inspect = await cli.RunOkAsync("inspect");

        AssertMentions(inspect.Out, "Game: ");
        AssertMentions(inspect.Out, "Engine: Fake (recognized from the game's files; its version isn't shown in them)");
        AssertMentions(inspect.Out, "Archives (load order):");
        AssertMentions(inspect.Out, "  data.fakearc ");
        AssertMentions(inspect.Out, "Findings:");
        AssertMentions(inspect.Out, "  - Our patch will be named patch2.fakearc.");
    }

    [TestMethod]
    public async Task FlatPatches_StoreScriptsByFileName()
    {
        using var cli = new TestCli(new FakeEngine { FlattenPatchPaths = true });
        string game = FakeGame.Create(cli.Temp);
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, Ch01), new() { [$"{Ch01}#0001"] = "Good morning!" });
        await cli.RunOkAsync("import");

        await cli.RunOkAsync("repack");

        CollectionAssert.AreEqual(
            new[] { "ch01.fakescript" },
            FakeGame.ReadArchive(Path.Combine(project, "build", "patch2.fakearc")).Keys.ToList());
    }

    [TestMethod]
    public async Task FlatPatches_RefuseTwoScriptsWithTheSameName()
    {
        using var cli = new TestCli(new FakeEngine { FlattenPatchPaths = true });
        string game = FakeGame.Create(cli.Temp);
        FakeGame.WriteArchive(Path.Combine(game, "patch.fakearc"), new()
        {
            ["a/same.fakescript"] = "ハル: いち\n",
            ["b/same.fakescript"] = "ハル: に\n",
        });
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, "a/same.fakescript"), new() { ["a/same.fakescript#0001"] = "One" });
        FakeGame.Translate(TranslationFile(project, "b/same.fakescript"), new() { ["b/same.fakescript#0001"] = "Two" });
        await cli.RunOkAsync("import");

        CliResult repack = await cli.RunAsync("repack");

        Assert.AreEqual(ExitCodes.Error, repack.Code);
        AssertMentions(repack.Err, "would both be stored as 'same.fakescript' in the patch");
    }

    [TestMethod]
    public async Task Unpack_KeepsFilesThePatchCantReplace()
    {
        using var cli = new TestCli(new FakeEngine { ProtectDataRoot = true });
        string game = FakeGame.Create(cli.Temp);
        FakeGame.WriteArchive(Path.Combine(game, "data.fakearc"), new()
        {
            ["start.fakescript"] = "ハル: 元のまま\n",
            ["scenario/ch01.fakescript"] = FakeGame.Chapter1,
        });
        FakeGame.WriteArchive(Path.Combine(game, "patch.fakearc"), new()
        {
            ["start.fakescript"] = "ハル: パッチ版\n",
            ["scenario/ch01.fakescript"] = "ハル: パッチ版\n",
        });
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);

        await cli.RunOkAsync("unpack");

        Assert.AreEqual("ハル: 元のまま\n", File.ReadAllText(Path.Combine(project, "raw", "start.fakescript")),
            "The game keeps the data archive's root file, so unpack must too.");
        Assert.AreEqual("ハル: パッチ版\n", File.ReadAllText(Path.Combine(project, "raw", "scenario", "ch01.fakescript")));
    }

    [TestMethod]
    public async Task Unpack_WarnsOnlyAboutUnusableScriptPaths()
    {
        using var cli = new TestCli();
        string game = FakeGame.Create(cli.Temp);
        FakeGame.WriteArchive(Path.Combine(game, "patch.fakearc"), new()
        {
            ["../outside.fakescript"] = "ハル: 外\n",
            ["../outside.png"] = "not a script",
        });
        await cli.RunOkAsync("init", game);

        CliResult unpack = await cli.RunOkAsync("unpack");

        AssertMentions(unpack.Err, "warning: Skipped '../outside.fakescript'");
        Assert.IsFalse(unpack.Err.Contains("outside.png", StringComparison.Ordinal), "Non-script files aren't looked at.");
        Assert.IsFalse(File.Exists(Path.Combine(cli.Temp.Root, "tool", "projects", "outside.fakescript")));
    }

    [TestMethod]
    public async Task StepsOutOfOrder_ExplainWhatToRunFirst()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));

        AssertMentions((await cli.RunAsync("export")).Err, "Run 'vnt unpack' first.");
        AssertMentions((await cli.RunAsync("import")).Err, "Run 'vnt export' first.");
        AssertMentions((await cli.RunAsync("install")).Err, "Run 'vnt repack' first.");
        AssertMentions((await cli.RunAsync("uninstall")).Err, "Nothing is installed");

        await cli.RunOkAsync("unpack");
        CliResult repack = await cli.RunAsync("repack");
        Assert.AreEqual(ExitCodes.Error, repack.Code);
        AssertMentions(repack.Err, "Run 'vnt import' first.");
    }
}
