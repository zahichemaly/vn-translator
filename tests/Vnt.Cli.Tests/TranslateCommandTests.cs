using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core.Text;

namespace Vnt.Cli.Tests;

/// <summary>
/// <c>vnt config model</c>, <c>vnt config api-key</c> and <c>vnt translate</c>, with the fake AI provider. The fake
/// game has 5 lines in 2 scripts and 2 speakers (see <see cref="FakeGame"/>).
/// </summary>
[TestClass]
public sealed class TranslateCommandTests
{
    private const string Key = "sk-fake-key-1234";

    private static void AssertMentions(string text, string expected) =>
        Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), $"Expected '{expected}' in:\n{text}");

    /// <summary>A project for the fake game, unpacked and exported.</summary>
    private static async Task<TestCli> ExportedAsync(FakeEngine? engine = null)
    {
        var cli = new TestCli(engine);
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        return cli;
    }

    private static JsonNode ProjectJson(TestCli cli) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(cli.ProjectDirectory("Some Game"), "project.json")))!;

    [TestMethod]
    public async Task Export_CreatesTheGoldenPromptOnce()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        await cli.RunOkAsync("unpack");

        AssertMentions((await cli.RunOkAsync("export")).Out, "Created prompt.md, the translation brief for 'vnt translate'.");
        Assert.IsFalse((await cli.RunOkAsync("export")).Out.Contains("prompt.md", StringComparison.Ordinal));
        StringAssert.Contains(File.ReadAllText(Path.Combine(cli.ProjectDirectory("Some Game"), "prompt.md")), "# Translation brief");
    }

    [TestMethod]
    public async Task ConfigModel_AsksForTheProviderKeyAndModel_AndSavesTheChoice()
    {
        using TestCli cli = await ExportedAsync();
        cli.Input.IsInteractive = true;
        cli.Input.Type("1", Key, "a", "1");

        CliResult result = await cli.RunOkAsync("config", "model");

        AssertMentions(result.Out, "Choose the provider:");
        AssertMentions(result.Out, "  1. Fake AI (tests)");
        AssertMentions(result.Out, "No Fake AI API key yet. Paste it: Saved, encrypted for your Windows account.");
        AssertMentions(result.Out, "Models on your account (newest first):");
        AssertMentions(result.Out, "  1. Claude Opus 5.5");
        AssertMentions(result.Out, "a. Show all 3 models");
        AssertMentions(result.Out, "$4 / $20 per million tokens (input / output)");
        AssertMentions(result.Out, "Saved: Claude Opus 5.5 (claude-opus-5-5).");

        JsonNode translation = ProjectJson(cli)["translation"]!;
        Assert.AreEqual("fake", translation["provider"]!.GetValue<string>());
        Assert.AreEqual("claude-opus-5-5", translation["model"]!.GetValue<string>());
        Assert.AreEqual(1_000_000, translation["modelInfo"]!["contextTokens"]!.GetValue<int>());
        Assert.AreEqual(4m, translation["prices"]!["input"]!.GetValue<decimal>());

        Assert.IsFalse(File.ReadAllText(Path.Combine(cli.ProjectDirectory("Some Game"), "project.json")).Contains(Key, StringComparison.Ordinal));
        Assert.IsTrue(File.Exists(Path.Combine(cli.Temp.Combine("localappdata"), "vnt", "keys.json")), "Keys live in %LOCALAPPDATA%\\vnt.");
    }

    [TestMethod]
    public async Task ConfigModel_CanBeSetDirectly_ForScripts()
    {
        using TestCli cli = await ExportedAsync();
        cli.EnvironmentVariables["FAKE_API_KEY"] = Key;

        AssertMentions((await cli.RunOkAsync("config", "model", "fake", "fake-small")).Out, "Saved: Fake Small (fake-small).");
        Assert.AreEqual(4000, ProjectJson(cli)["translation"]!["modelInfo"]!["contextTokens"]!.GetValue<int>());
        AssertMentions((await cli.RunOkAsync("config", "model", "fake", "fake-new")).Err, "'fake-new' isn't in Fake AI's list of models; it was saved as typed.");
        AssertMentions((await cli.RunOkAsync("config", "model", "fake", "fake-new")).Out, "Price: unknown.");
        Assert.AreEqual(ExitCodes.Usage, (await cli.RunAsync("config", "model", "fake")).Code);
    }

    [TestMethod]
    public async Task ConfigModel_WithoutAKeyboard_SaysHowToSetItDirectly()
    {
        using TestCli cli = await ExportedAsync();

        CliResult result = await cli.RunAsync("config", "model");

        Assert.AreEqual(ExitCodes.Error, result.Code);
        AssertMentions(result.Err, "'vnt config model anthropic <id>'");
    }

    [TestMethod]
    public async Task ApiKeys_AreSavedListedAndRemoved_NeverTakenFromTheCommandLine()
    {
        using TestCli cli = await ExportedAsync();
        cli.Input.Type("sk-piped-key-7777");

        AssertMentions((await cli.RunOkAsync("config", "api-key", "fake")).Out, "Saved, encrypted for your Windows account.");
        AssertMentions((await cli.RunOkAsync("config", "api-key")).Out, "fake       saved (…7777)");

        cli.EnvironmentVariables["FAKE_API_KEY"] = "sk-env-key-8888";
        AssertMentions((await cli.RunOkAsync("config", "api-key")).Out, "fake       from FAKE_API_KEY (…8888)");
        cli.EnvironmentVariables.Clear();

        AssertMentions((await cli.RunOkAsync("config", "api-key", "fake", "--remove")).Out, "Removed the saved Fake AI API key.");
        AssertMentions((await cli.RunOkAsync("config", "api-key", "fake", "--remove")).Out, "No Fake AI API key was saved.");

        CliResult typed = await cli.RunAsync("config", "api-key", "fake", "sk-on-the-command-line");
        Assert.AreEqual(ExitCodes.Usage, typed.Code);
        AssertMentions(typed.Err, "never typed on the command line");
    }

    [TestMethod]
    public async Task Translate_FillsTheTranslationFiles_ForImportAndRepack()
    {
        using TestCli cli = await ExportedAsync();
        cli.EnvironmentVariables["FAKE_API_KEY"] = Key;
        await cli.RunOkAsync("config", "model", "fake", "claude-opus-5-5");

        CliResult translate = await cli.RunOkAsync("translate");

        AssertMentions(translate.Out, "The script's text is sent to Fake AI.");
        AssertMentions(translate.Out, "2 speaker names have no translation yet. Run 'vnt translate --names' first");
        AssertMentions(translate.Out, "Translated 5 of 5 lines in 2 requests.");
        AssertMentions(translate.Out, "Cost: about $");
        CollectionAssert.AreEqual(new[] { Key, Key }, cli.Provider.Keys.ToArray());
        StringAssert.Contains(cli.Provider.Requests[0].System, "# Translation brief", "prompt.md is the start of the instructions.");

        string ch01 = File.ReadAllText(Path.Combine(cli.ProjectDirectory("Some Game"), "translation", "scenario", "ch01.fakescript.json"));
        AssertMentions(ch01, "\"status\": \"machine\"");
        AssertMentions(ch01, "\"provider\": \"fake\"");

        AssertMentions((await cli.RunOkAsync("import")).Out, "5 of 5 lines translated");
        AssertMentions((await cli.RunOkAsync("repack")).Out, "Patched 2 scripts with 5 translated lines.");
        AssertMentions((await cli.RunOkAsync("translate")).Out, "No lines need a translation.");
    }

    [TestMethod]
    public async Task Translate_WithoutAModel_AsksForOneInATerminal_AndStopsInAScript()
    {
        using TestCli cli = await ExportedAsync();
        cli.EnvironmentVariables["FAKE_API_KEY"] = Key;

        CliResult scripted = await cli.RunAsync("translate");
        Assert.AreEqual(ExitCodes.Error, scripted.Code);
        AssertMentions(scripted.Err, "No AI model has been chosen for this project. Choose one with 'vnt config model'");

        cli.Input.IsInteractive = true;
        cli.Input.Type("1", "2");
        CliResult guided = await cli.RunOkAsync("translate");
        AssertMentions(guided.Out, "No AI model has been chosen for this project yet.");
        AssertMentions(guided.Out, "Choose the provider:");
        AssertMentions(guided.Out, "Saved: Fake Small (fake-small).");
        AssertMentions(guided.Out, "Translated 5 of 5 lines");
    }

    [TestMethod]
    public async Task Translate_WithoutAKey_InAScript_SaysWhereToPutIt()
    {
        using TestCli cli = await ExportedAsync();
        await cli.RunOkAsync("config", "model", "fake", "fake-small");

        CliResult result = await cli.RunAsync("translate");

        Assert.AreEqual(ExitCodes.Error, result.Code);
        AssertMentions(result.Err, "No Fake AI API key. Save one with 'vnt config api-key fake', or set FAKE_API_KEY.");
        Assert.AreEqual(0, cli.Provider.RequestCount);
    }

    [TestMethod]
    public async Task ShowPrompt_PrintsWhatWouldBeSent_AndSendsNothing()
    {
        using TestCli cli = await ExportedAsync();

        CliResult result = await cli.RunOkAsync("translate", "--show-prompt");

        AssertMentions(result.Out, "===== Instructions (the system prompt, the same for every request) =====");
        AssertMentions(result.Out, "# Translation brief");
        AssertMentions(result.Out, "# Answer format");
        AssertMentions(result.Out, "===== First request (of 2) =====");
        AssertMentions(result.Out, "Script: scenario/ch01.fakescript\nScene: *start");
        AssertMentions(result.Out, "{\"n\":1,\"speaker\":\"ハル\",\"source\":\"おはよう！\"}");
        AssertMentions(result.Out, "Nothing was sent.");
        Assert.AreEqual(0, cli.Provider.RequestCount, "No model is needed, and nothing is sent.");
    }

    [TestMethod]
    public async Task Names_AreTranslatedIntoNamesJson()
    {
        using TestCli cli = await ExportedAsync();
        cli.EnvironmentVariables["FAKE_API_KEY"] = Key;
        await cli.RunOkAsync("config", "model", "fake", "fake-small");

        CliResult result = await cli.RunOkAsync("translate", "--names");

        AssertMentions(result.Out, "Translated 2 of 2 speaker names in names.json.");
        string names = File.ReadAllText(Path.Combine(cli.ProjectDirectory("Some Game"), "translation", "names.json"));
        AssertMentions(names, "\"translation\": \"Name1\"");
        AssertMentions(names, "\"translation\": \"Name2\"");
        Assert.IsFalse((await cli.RunOkAsync("translate", "--limit", "1")).Out.Contains("speaker names have no translation", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task UncheckedWordWrap_IsWarnedAbout_UntilTheWidthIsSetByHand()
    {
        var engine = new FakeEngine { SuggestedWrap = new WrapSettings { Mode = WrapMode.Fixed, Width = 40, MaxLines = 3 } };
        using TestCli cli = await ExportedAsync(engine);
        cli.EnvironmentVariables["FAKE_API_KEY"] = Key;
        await cli.RunOkAsync("config", "model", "fake", "fake-small");

        AssertMentions((await cli.RunOkAsync("translate", "--limit", "1")).Err, "The word-wrap width was detected but hasn't been checked in the game");
        StringAssert.Contains(cli.Provider.Requests[0].System, "Keep each line within about 108 characters: the message window shows 3 rows.");

        await cli.RunOkAsync("config", "wrap-width", "40");
        Assert.IsTrue(ProjectJson(cli)["wrap"]!["calibrated"]!.GetValue<bool>());
        Assert.AreEqual("", (await cli.RunOkAsync("translate", "--limit", "1")).Err);
    }

    [TestMethod]
    public async Task Batch_IsSubmitted_ThenCollectedOnceItHasEnded()
    {
        using TestCli cli = await ExportedAsync();
        cli.EnvironmentVariables["FAKE_API_KEY"] = Key;
        await cli.RunOkAsync("config", "model", "fake", "claude-opus-5-5");

        AssertMentions((await cli.RunOkAsync("translate", "--batch")).Out, "Submitted 5 lines in 2 requests as batch batch_1 with claude-opus-5-5.");
        AssertMentions((await cli.RunOkAsync("translate", "--batch")).Out, "0 of 2 requests done.");
        cli.Provider.BatchesEnded = true;
        AssertMentions((await cli.RunOkAsync("translate", "--batch-status")).Out, "finished.");

        CliResult collected = await cli.RunOkAsync("translate", "--batch");
        AssertMentions(collected.Out, "Translated 5 of 5 lines in 0 requests.");
        AssertMentions((await cli.RunOkAsync("translate", "--batch-status")).Out, "No batch is waiting.");
        Assert.AreEqual(0, cli.Provider.RequestCount, "Every answer came from the batch.");
    }

    [TestMethod]
    public async Task IncludeReviewed_OnlyGoesWithRetranslate()
    {
        using TestCli cli = await ExportedAsync();

        CliResult result = await cli.RunAsync("translate", "--include-reviewed");

        Assert.AreEqual(ExitCodes.Usage, result.Code);
        AssertMentions(result.Err, "--include-reviewed only goes with --retranslate.");
    }
}
