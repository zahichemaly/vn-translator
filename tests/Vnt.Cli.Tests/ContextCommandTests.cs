using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;

namespace Vnt.Cli.Tests;

/// <summary>
/// <c>vnt context</c>, <c>vnt translate --check</c> and <c>--estimate</c>, and the guided VNDB step. VNDB answers
/// come from <see cref="Testing.VndbFixtures"/>: "Summer Days" (v17), whose Satou Haruka is also called ハル.
/// </summary>
[TestClass]
public sealed class ContextCommandTests
{
    private const string Key = "sk-fake-key-1234";

    private static void AssertMentions(string text, string expected) =>
        Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), $"Expected '{expected}' in:\n{text}");

    private static async Task<TestCli> ExportedAsync()
    {
        var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        return cli;
    }

    private static string ContextFile(TestCli cli, string name) => Path.Combine(cli.ProjectDirectory("Some Game"), "context", name);

    [TestMethod]
    public async Task Fetch_WritesTheContextFiles_FillsNames_AndRemembersTheGame()
    {
        using TestCli cli = await ExportedAsync();

        CliResult result = await cli.RunOkAsync("context", "fetch", "v17");

        AssertMentions(result.Out, "Fetching v17 from VNDB. Only the ID is sent.");
        AssertMentions(result.Out, "Wrote context/story.md and context/characters.md (3 characters) for Summer Days.");
        AssertMentions(result.Out, "Filled 1 speaker name in names.json:");
        AssertMentions(result.Out, "ハル → Haruka (alias ハル of Satou Haruka)");
        AssertMentions(result.Out, "1 name is still empty. Translate them with 'vnt translate --names'");
        StringAssert.Contains(File.ReadAllText(ContextFile(cli, "story.md")), "# Summer Days");
        StringAssert.Contains(File.ReadAllText(ContextFile(cli, "characters.md")), "## Satou Haruka (佐藤 春香)");
        StringAssert.Contains(File.ReadAllText(ContextFile(cli, "vndb.json")), "\"original\": \"佐藤 春香\"", "Japanese is kept readable.");
        string projectJson = File.ReadAllText(Path.Combine(cli.ProjectDirectory("Some Game"), "project.json"));
        Assert.AreEqual("v17", JsonNode.Parse(projectJson)!["vndbId"]!.GetValue<string>());
        StringAssert.Contains(File.ReadAllText(Path.Combine(cli.ProjectDirectory("Some Game"), "translation", "names.json")), "\"translation\": \"Haruka\"");
    }

    [TestMethod]
    public async Task Search_ListsMatches_AndInATerminalFetchesTheOneChosen()
    {
        using TestCli cli = await ExportedAsync();

        CliResult listed = await cli.RunOkAsync("context", "search");
        AssertMentions(listed.Out, "Searching VNDB for \"Some Game\". Only the title is sent.");
        AssertMentions(listed.Out, "1. v17  Summer Days (夏の日) - 2002, KID");
        AssertMentions(listed.Out, "Fetch one with: vnt context fetch <id>");
        Assert.IsFalse(File.Exists(ContextFile(cli, "story.md")));

        cli.Input.IsInteractive = true;
        cli.Input.Type("1");
        AssertMentions((await cli.RunOkAsync("context", "search", "Summer", "Days")).Out, "Fetching v17 from VNDB.");
        Assert.AreEqual("Summer Days", cli.VndbHttp.Requests[1].Json["filters"]![2]!.GetValue<string>(), "The words form one title.");
        Assert.IsTrue(File.Exists(ContextFile(cli, "story.md")));
    }

    [TestMethod]
    public async Task ContextFilesYouHave_AreKeptUnlessYouAgree()
    {
        using TestCli cli = await ExportedAsync();
        Directory.CreateDirectory(Path.GetDirectoryName(ContextFile(cli, "story.md"))!);
        File.WriteAllText(ContextFile(cli, "story.md"), "My own notes.");

        AssertMentions((await cli.RunOkAsync("context", "fetch", "v17")).Out, "Kept your context files. Add --replace");
        Assert.AreEqual("My own notes.", File.ReadAllText(ContextFile(cli, "story.md")));

        await cli.RunOkAsync("context", "fetch", "v17", "--replace");
        StringAssert.Contains(File.ReadAllText(ContextFile(cli, "story.md")), "# Summer Days");
    }

    [TestMethod]
    public async Task Fetch_BeforeExport_SaysToFetchAgainLater_AndBadIdsAreUsageErrors()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));

        AssertMentions((await cli.RunOkAsync("context", "fetch", "17")).Out, "Run 'vnt export', then 'vnt context fetch v17' again");
        Assert.AreEqual(ExitCodes.Usage, (await cli.RunAsync("context", "fetch", "summer")).Code);
        Assert.AreEqual(ExitCodes.Usage, (await cli.RunAsync("context", "find")).Code);
    }

    [TestMethod]
    public async Task Translate_InATerminal_OffersToLookTheGameUp()
    {
        using TestCli cli = await ExportedAsync();
        cli.EnvironmentVariables["FAKE_API_KEY"] = Key;
        await cli.RunOkAsync("config", "model", "fake", "fake-small");
        cli.Input.IsInteractive = true;
        cli.Input.Type("", "1");

        CliResult result = await cli.RunOkAsync("translate");

        AssertMentions(result.Out, "No game context yet (the story and characters). Look the game up on VNDB now? [Y/n]: ");
        AssertMentions(result.Out, "Translated 5 of 5 lines");
        StringAssert.Contains(cli.Provider.Requests[0].System, "## Story", "The new context is in the instructions.");
        StringAssert.Contains(cli.Provider.Requests[0].System, "- ハル: Haruka", "So is the name VNDB filled in.");
    }

    [TestMethod]
    public async Task Check_SendsOneShortRequest()
    {
        using TestCli cli = await ExportedAsync();
        cli.EnvironmentVariables["FAKE_API_KEY"] = Key;
        await cli.RunOkAsync("config", "model", "fake", "fake-small");

        CliResult result = await cli.RunOkAsync("translate", "--check");

        AssertMentions(result.Out, "Checking fake-small with a request of 2 lines…");
        AssertMentions(result.Out, "It followed the answer format:");
        Assert.AreEqual(1, cli.Provider.RequestCount);
        StringAssert.Contains(File.ReadAllText(Path.Combine(cli.ProjectDirectory("Some Game"), "translation", "scenario", "ch01.fakescript.json")),
            "\"status\": \"untranslated\"", "Nothing is saved.");
    }

    [TestMethod]
    public async Task Estimate_ShowsTokensAndCost_AndSendsNothing()
    {
        using TestCli cli = await ExportedAsync();
        cli.EnvironmentVariables["FAKE_API_KEY"] = Key;
        await cli.RunOkAsync("config", "model", "fake", "claude-opus-5-5");

        CliResult result = await cli.RunOkAsync("translate", "--estimate");

        AssertMentions(result.Out, "Estimate for 5 lines in 2 requests with claude-opus-5-5:");
        AssertMentions(result.Out, "(estimated from the text)");
        AssertMentions(result.Out, "  Cost:   about $");
        AssertMentions(result.Out, "Nothing was sent.");
        Assert.AreEqual(0, cli.Provider.RequestCount);
    }
}
