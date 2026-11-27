using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Commands;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core.Text;
using Vnt.Testing;

namespace Vnt.Cli.Tests;

/// <summary><c>vnt repack --test</c> on the fake engine: the default cases of test-run.json, built into a test patch.</summary>
[TestClass]
public sealed class TestPatchTests
{
    private const string Story = "scenario/story.fakescript";

    /// <summary>
    /// Twelve dialogue lines (narration, three speakers, one line with a code) and a menu of two choices. The menu
    /// script sorts first but has no speakers, so the test goes into the story.
    /// </summary>
    private const string StoryText =
        "*start\n" +
        "ハル: 一行目。\n" +
        "地の文その一。\n" +
        "ナツ: 三行目。\n" +
        "アキ: 四行目。\n" +
        "地の文その二。\n" +
        "ハル: 六行目。\n" +
        "地の文その三。\n" +
        "ナツ: {voice}八行目。\n" +
        "地の文その四。\n" +
        "ハル: 十行目。\n" +
        "地の文その五。\n" +
        "アキ: 十二行目。\n" +
        "> 右へ行く\n" +
        "> 左へ行く\n";

    private static readonly string Ruler = string.Concat(Enumerable.Repeat("1234567890", 10));

    private static void AssertMentions(string text, string expected) =>
        Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), $"Expected '{expected}' in:\n{text}");

    /// <summary>A game with a story script, a short menu script and a table that has room for names of 8 characters.</summary>
    private static async Task<(TestCli Cli, string Game, string Project)> UnpackedAsync()
    {
        var engine = new FakeEngine { SuggestedWrap = new WrapSettings { Mode = WrapMode.Fixed, Width = 40, MaxLines = 3, MinScale = 80 } };
        var cli = new TestCli(engine);
        string game = cli.Temp.CreateDirectory("games", "Test Game");
        File.WriteAllText(Path.Combine(game, FakeEngine.MarkerFile), "fake");
        FakeGame.WriteArchive(Path.Combine(game, "data.fakearc"), new()
        {
            ["scenario/a_menu.fakescript"] = "設定\n音量\n",
            [Story] = StoryText,
            ["system/faces.fakenames"] = "ハル=haru.png\nナツ=natsu.png\nアキ=aki.png",
        });
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");
        return (cli, game, cli.ProjectDirectory("Test Game"));
    }

    private static string[] PatchedStory(string project) =>
        FakeGame.ReadArchive(Path.Combine(project, "build", "patch.fakearc"))[Story].Split('\n');

    [TestMethod]
    public async Task Test_RightAfterUnpack_PutsTheDefaultCasesIntoTheStory()
    {
        (TestCli cli, _, string project) = await UnpackedAsync();
        using (cli)
        {
            CliResult test = await cli.RunOkAsync("repack", "--test");

            AssertMentions(test.Out, "Created test-run.json with the default cases.");
            AssertMentions(test.Out, "Built a test patch: ");
            AssertMentions(test.Out, $"In {Story} (start a new game), from its first line, one after another:");
            Assert.IsTrue(File.Exists(Path.Combine(project, "test-run.json")));

            // The first lines, in the order of test-run.json, each with the case's speaker or none, whatever the line was.
            string[] lines = [.. PatchedStory(project).Select(l => l.Replace(" / ", " ", StringComparison.Ordinal))];
            Assert.AreEqual(Ruler, lines[1], "The ruler, not wrapped, on the first line, which ハル spoke.");
            Assert.AreEqual("T1: Narration. No name plate should show for this line.", lines[2]);
            Assert.AreEqual("Testa: T2: A spoken line. The name plate should read Testa.", lines[3]);
            Assert.AreEqual("Maximilian Testa: T3: The name plate should show the whole name, Maximilian Testa.", lines[4]);
            // Each text exactly as written in test-run.json, only wrapped.
            Assert.AreEqual("T4: Word wrap. Words should never be cut in two, and no row should run past the right edge of the message window.", lines[5]);
            Assert.AreEqual(3, PatchedStory(project)[5].Split(" / ").Length, "Wrapped into 3 rows of 40 columns.");
            StringAssert.StartsWith(lines[6], "T5: Too long for the window. This line is longer than the message window can hold");
            StringAssert.EndsWith(lines[6], "it runs past the bottom of the window, which is what this line checks.", "Not repeated, not shortened.");
            Assert.AreEqual("T6: Symbols: \"quotes\", it's 1,234.5; 50% & more! Really? (yes/no) a-b: end.", lines[7]);
            Assert.AreEqual("T7: Typography: “curly quotes,” ‘single ones,’ an ellipsis… and a dash — here.", lines[8], "The line's code is dropped.");
            Assert.AreEqual("T8: Hm.", lines[9]);
            Assert.AreEqual("ハル: 十行目。", lines[10], "The game's own lines follow.");
            Assert.AreEqual("> T9: First choice", lines[13]);
            Assert.AreEqual("> T10: A longer choice, to see the box's width", lines[14]);

            AssertMentions(test.Out, "T2 speaker       #0003  name plate \"Testa\", 2 rows");
            AssertMentions(test.Out, "T5 overflow      #0006  narration, 9 rows, more than the window's 3: it runs past the window");
            AssertMentions(test.Out, "T11 title        no scene titles");
            AssertMentions(test.Out, "T12 interface    no interface text");
            AssertMentions(test.Out, "The ruler: count the characters on its first row");
            AssertMentions(test.Out, "where n is that count x 1 columns.");
            Assert.IsFalse(
                FakeGame.ReadArchive(Path.Combine(project, "build", "patch.fakearc")).ContainsKey("system/faces.fakenames"),
                "Test names are for their lines only: the name tables stay as they are.");
        }
    }

    [TestMethod]
    public async Task Test_ChangesNothingInTheProjectsFiles()
    {
        (TestCli cli, _, string project) = await UnpackedAsync();
        using (cli)
        {
            await cli.RunOkAsync("export");
            await cli.RunOkAsync("import");
            Dictionary<string, string> before = Hashes(project, "store", "translation");

            await cli.RunOkAsync("repack", "--test");

            CollectionAssert.AreEquivalent(before.ToArray(), Hashes(project, "store", "translation").ToArray());
        }
    }

    [TestMethod]
    public async Task Test_UsesTheProjectsTestRunJson_AsEdited()
    {
        (TestCli cli, _, string project) = await UnpackedAsync();
        using (cli)
        {
            await cli.RunOkAsync("repack", "--test");
            string path = Path.Combine(project, "test-run.json");
            JsonNode root = JsonNode.Parse(File.ReadAllText(path))!;
            root["cases"] = new JsonArray(new JsonObject { ["id"] = "mine", ["speaker"] = "Me", ["text"] = "My own check." });
            File.WriteAllText(path, root.ToJsonString());

            CliResult again = await cli.RunOkAsync("repack", "--test");

            Assert.IsFalse(again.Out.Contains("Created", StringComparison.Ordinal));
            string[] lines = PatchedStory(project);
            Assert.AreEqual("Me: My own check.", lines[1]);
            Assert.AreEqual("地の文その一。", lines[2], "Lines no case took keep their Japanese.");
            Assert.IsFalse(again.Out.Contains("The ruler:", StringComparison.Ordinal), "No ruler, no calibration steps.");
        }
    }

    [TestMethod]
    public async Task Test_TemplateNextToVnt_ReplacesTheBuiltInCases()
    {
        (TestCli cli, _, string project) = await UnpackedAsync();
        using (cli)
        {
            const string template = """{ "cases": [ { "id": "only", "text": "Only this." } ] }""";
            File.WriteAllText(Path.Combine(cli.Services.Paths.ToolDirectory, "test-run-template.json"), template);

            CliResult test = await cli.RunOkAsync("repack", "--test");

            Assert.AreEqual(template, File.ReadAllText(Path.Combine(project, "test-run.json")));
            Assert.AreEqual("Only this.", PatchedStory(project)[1], "The first line, as narration, though ハル spoke it.");
            AssertMentions(test.Out, $"In {Story} (start a new game), from its first line, one after another:");
        }
    }

    [TestMethod]
    public async Task Test_WhereTheScriptCantSetSpeakers_TheLinesKeepTheirOwn()
    {
        (TestCli cli, _, string project) = await UnpackedAsync();
        using (cli)
        {
            ((FakeEngine)cli.Services.Engines.Get("fake")).Format.SetsSpeakers = false;

            CliResult test = await cli.RunOkAsync("repack", "--test");

            Assert.AreEqual($"ハル: {Ruler}", PatchedStory(project)[1]);
            AssertMentions(test.Out, "ruler            #0001  spoken by ハル: this script can't change a line's speaker, so their name plate shows");
            AssertMentions(test.Out, "T2 speaker       #0003  spoken by ナツ: this script can't change a line's speaker, so their name plate shows");
        }
    }

    [TestMethod]
    public async Task Test_ScriptOption_AndWrongUses()
    {
        (TestCli cli, _, _) = await UnpackedAsync();
        using (cli)
        {
            AssertMentions((await cli.RunAsync("repack", "--test", "--script", "a_menu.fakescript")).Err,
                "scenario/a_menu.fakescript has fewer than three dialogue lines, which the test patch needs.");
            AssertMentions((await cli.RunAsync("repack", "--test", "--script", "missing.fakescript")).Err, "No script named 'missing.fakescript'");
            AssertMentions((await cli.RunOkAsync("repack", "--test", "--script", "story.fakescript")).Out, $"In {Story} (start a new game)");

            CliResult both = await cli.RunAsync("repack", "--test", "--wrap-test");
            Assert.AreEqual(ExitCodes.Usage, both.Code);
            AssertMentions(both.Err, "--test and --wrap-test build different test patches");
        }
    }

    [TestMethod]
    public async Task Test_GameWithoutChoices_SaysSo()
    {
        var engine = new FakeEngine { SuggestedWrap = new WrapSettings { Mode = WrapMode.Fixed, Width = 40 } };
        using var cli = new TestCli(engine);
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        await cli.RunOkAsync("unpack");

        CliResult test = await cli.RunOkAsync("repack", "--test");

        AssertMentions(test.Out, "T9 choice        no choices");
        // Chapter 1 has three lines: the ruler, the narrator and a speaker take them; the rest find none.
        AssertMentions(test.Out, "T3 long-name     scenario/ch01.fakescript ends before it; choose a longer script with --script");
    }

    /// <summary>Every file under the project's folders, by path, with its SHA-256.</summary>
    private static Dictionary<string, string> Hashes(string project, params string[] folders) =>
        folders
            .Select(f => Path.Combine(project, f))
            .Where(Directory.Exists)
            .SelectMany(f => Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories))
            .ToDictionary(f => Path.GetRelativePath(project, f), f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));
}
