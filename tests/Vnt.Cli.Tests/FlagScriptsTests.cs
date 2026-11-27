using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Commands;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core.Text;
using Vnt.Testing;

namespace Vnt.Cli.Tests;

/// <summary>
/// <c>vnt repack --flag-scripts</c> on the fake engine: the first dialogue line of every script shows the script's name,
/// as the translation folder names it.
/// </summary>
[TestClass]
public sealed class FlagScriptsTests
{
    private const string Story = "scenario/story.fakescript";

    private const string Menu = "scenario/menu.fakescript";

    private const string Choices = "scenario/choices.fakescript";

    private static void AssertMentions(string text, string expected) =>
        Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), $"Expected '{expected}' in:\n{text}");

    /// <summary>A story whose first line is spoken, a script of narration, and one with choices alone.</summary>
    private static async Task<(TestCli Cli, string Project)> UnpackedAsync()
    {
        var engine = new FakeEngine { SuggestedWrap = new WrapSettings { Mode = WrapMode.Fixed, Width = 40, MaxLines = 3 } };
        var cli = new TestCli(engine);
        string game = cli.Temp.CreateDirectory("games", "Test Game");
        File.WriteAllText(Path.Combine(game, FakeEngine.MarkerFile), "fake");
        FakeGame.WriteArchive(Path.Combine(game, "data.fakearc"), new()
        {
            [Story] = "*start\nハル: 一行目。\n地の文。\nナツ: 三行目。\n",
            [Menu] = "設定\n音量\n",
            [Choices] = "> 右へ行く\n> 左へ行く\n",
        });
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");
        return (cli, cli.ProjectDirectory("Test Game"));
    }

    private static string[] Patched(string project, string script) =>
        FakeGame.ReadArchive(Path.Combine(project, "build", "patch.fakearc"))[script].Split('\n');

    [TestMethod]
    public async Task RightAfterUnpack_EachScriptsFirstDialogueLine_ShowsItsName()
    {
        (TestCli cli, string project) = await UnpackedAsync();
        using (cli)
        {
            CliResult flagged = await cli.RunOkAsync("repack", "--flag-scripts");

            CollectionAssert.AreEqual(
                new[] { "*start", $"ハル: {Story}", "地の文。", "ナツ: 三行目。", "" }, Patched(project, Story),
                "The first line shows the name, not wrapped, with its own speaker; the others keep their Japanese.");
            CollectionAssert.AreEqual(new[] { Menu, "音量", "" }, Patched(project, Menu));
            Assert.IsFalse(
                FakeGame.ReadArchive(Path.Combine(project, "build", "patch.fakearc")).ContainsKey(Choices), "A script without dialogue stays out.");

            AssertMentions(flagged.Out, "Flagged 2 scripts: the first dialogue line of each shows the script's name instead, as in the translation folder.");
            AssertMentions(flagged.Out, $"Not flagged, no dialogue line: 1 script ({Choices})");
            AssertMentions(flagged.Out, "Next: run 'vnt install' and start a new game: the first name you see is the script it opens with.");
            AssertMentions(flagged.Out, "When done, run 'vnt repack' and 'vnt install' for the patch without the names");
            Assert.IsFalse(flagged.Out.Contains("Also in the patch", StringComparison.Ordinal), "Nothing was translated.");
            Assert.IsFalse(Directory.Exists(Path.Combine(project, "translation")), "It writes no translation files.");
        }
    }

    [TestMethod]
    public async Task WithTranslations_TheyStayInThePatch_AndTheNextRepackDropsTheNames()
    {
        (TestCli cli, string project) = await UnpackedAsync();
        using (cli)
        {
            await cli.RunOkAsync("export");
            FakeGame.Translate(
                Path.Combine(project, "translation", Story + ".json"),
                new() { [$"{Story}#0001"] = "Line one.", [$"{Story}#0003"] = "Line three." });
            await cli.RunOkAsync("import");
            Dictionary<string, string> before = Hashes(project, "store", "translation");

            CliResult flagged = await cli.RunOkAsync("repack", "--flag-scripts");

            CollectionAssert.AreEqual(new[] { "*start", $"ハル: {Story}", "地の文。", "ナツ: Line three.", "" }, Patched(project, Story));
            AssertMentions(flagged.Out, "Flagged 2 scripts");
            AssertMentions(flagged.Out, "Also in the patch: 1 translated line.");
            CollectionAssert.AreEquivalent(before.ToArray(), Hashes(project, "store", "translation").ToArray(), "Nothing in the project's files changes.");

            CliResult real = await cli.RunOkAsync("repack");

            CollectionAssert.AreEqual(new[] { "*start", "ハル: Line one.", "地の文。", "ナツ: Line three.", "" }, Patched(project, Story));
            AssertMentions(real.Out, "Patched 1 script with 2 translated lines.");
            Assert.IsFalse(
                FakeGame.ReadArchive(Path.Combine(project, "build", "patch.fakearc")).ContainsKey(Menu), "Untranslated scripts are out again.");
        }
    }

    [TestMethod]
    public async Task NotWithATestPatch()
    {
        (TestCli cli, _) = await UnpackedAsync();
        using (cli)
        {
            foreach (string test in new[] { "--test", "--wrap-test" })
            {
                CliResult both = await cli.RunAsync("repack", "--flag-scripts", test);

                Assert.AreEqual(ExitCodes.Usage, both.Code);
                AssertMentions(both.Err, "--flag-scripts builds the real patch, not a test patch. Use it without --test or --wrap-test.");
            }
        }
    }

    [TestMethod]
    public async Task AGameWithoutDialogue_IsRefusedWithWhy()
    {
        var engine = new FakeEngine();
        using var cli = new TestCli(engine);
        string game = cli.Temp.CreateDirectory("games", "Test Game");
        File.WriteAllText(Path.Combine(game, FakeEngine.MarkerFile), "fake");
        FakeGame.WriteArchive(Path.Combine(game, "data.fakearc"), new() { [Choices] = "> 右へ行く\n> 左へ行く\n" });
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");

        CliResult flagged = await cli.RunAsync("repack", "--flag-scripts");

        Assert.AreNotEqual(ExitCodes.Success, flagged.Code);
        AssertMentions(flagged.Err, "No script has a dialogue line that can show its name:");
        AssertMentions(flagged.Err, $"  no dialogue line: {Choices}");
    }

    /// <summary>Every file under the project's folders, by path, with its SHA-256.</summary>
    private static Dictionary<string, string> Hashes(string project, params string[] folders) =>
        folders
            .Select(f => Path.Combine(project, f))
            .Where(Directory.Exists)
            .SelectMany(f => Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories))
            .ToDictionary(f => Path.GetRelativePath(project, f), f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));
}
