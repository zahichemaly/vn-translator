using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Commands;
using Vnt.Cli.Parsing;
using Vnt.Cli.Tests.Fakes;

namespace Vnt.Cli.Tests;

[TestClass]
public sealed class CliAppTests
{
    private static async Task<(int Code, string Out, string Err)> RunAsync(
        CliApp app, CancellationToken cancellationToken, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        int code = await app.RunAsync(args, output, error, cancellationToken);
        return (code, output.ToString(), error.ToString());
    }

    private static Task<(int Code, string Out, string Err)> RunAsync(params string[] args) =>
        RunAsync(CliApp.CreateDefault(), CancellationToken.None, args);

    private static void AssertMentions(string text, string expected) =>
        Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), $"Expected '{expected}' in:\n{text}");

    [TestMethod]
    public async Task Help_ListsEveryCommandAndGroup()
    {
        (int code, string output, string error) = await RunAsync("--help");

        Assert.AreEqual(ExitCodes.Success, code);
        Assert.AreEqual("", error);
        AssertMentions(output, CommandCatalog.ProjectGroup + ":");
        AssertMentions(output, CommandCatalog.PipelineGroup + ":");
        foreach (CommandDefinition command in TestCatalog.Commands)
        {
            AssertMentions(output, $"  {command.Spec.Signature} ");
        }
    }

    [TestMethod]
    public async Task NoArguments_ShowsHelp()
    {
        (int code, string output, _) = await RunAsync();

        Assert.AreEqual(ExitCodes.Success, code);
        AssertMentions(output, "Usage: vnt <command> [options]");
    }

    [TestMethod]
    public async Task Version_PrintsSemanticVersion()
    {
        (int code, string output, _) = await RunAsync("--version");

        Assert.AreEqual(ExitCodes.Success, code);
        Assert.IsTrue(Regex.IsMatch(output.Trim(), @"^\d+\.\d+\.\d+$"), $"Unexpected version: {output}");
    }

    [TestMethod]
    public async Task CommandHelp_ShowsArgumentsAndOptions()
    {
        (int code, string output, _) = await RunAsync("help", "init");

        Assert.AreEqual(ExitCodes.Success, code);
        AssertMentions(output, "Usage: vnt init <game_dir> [options]");
        AssertMentions(output, "<game_dir>");
        AssertMentions(output, "--name <name>");
        AssertMentions(output, "--project <name>");
    }

    [TestMethod]
    public async Task UnknownCommand_IsAUsageError()
    {
        (int code, string output, string error) = await RunAsync("unpak");

        Assert.AreEqual(ExitCodes.Usage, code);
        Assert.AreEqual("", output);
        AssertMentions(error, "error: Unknown command 'unpak'. Did you mean 'unpack'?");
        AssertMentions(error, "vnt --help");
    }

    [TestMethod]
    public async Task InvalidOption_PointsToCommandHelp()
    {
        (int code, _, string error) = await RunAsync("unpack", "--bogus");

        Assert.AreEqual(ExitCodes.Usage, code);
        AssertMentions(error, "vnt help unpack");
    }

    [TestMethod]
    public void ARepeatingArgument_CollectsTheRest_AndShowsAsOptional()
    {
        var spec = new CommandSpec("set", "Set", "Test", [new("key", "Key"), new("values", "Values", Repeats: true)], []);
        var parser = new ArgParser([spec], []);

        var none = (Invocation)parser.Parse(["set", "model"]);
        var three = (Invocation)parser.Parse(["set", "model", "local", "http://localhost:1234/v1", "my-model"]);

        Assert.AreEqual("model", none.Argument("key"));
        Assert.AreEqual(0, none.RepeatedArguments.Count);
        CollectionAssert.AreEqual(new[] { "local", "http://localhost:1234/v1", "my-model" }, three.RepeatedArguments.ToArray());
        Assert.AreEqual("set <key> [<values>...]", spec.Signature);
        Assert.IsInstanceOfType<ParseError>(parser.Parse(["set"]), "The argument before it is still required.");
    }

    [TestMethod]
    public async Task Command_ReceivesItsInvocation()
    {
        Invocation? received = null;
        var spec = new CommandSpec("echo", "Echo", "Test", [new("text", "Text")], []);
        var app = new CliApp(
            [new CommandDefinition(spec, (invocation, context, _) =>
            {
                received = invocation;
                context.Out.WriteLine(invocation.Argument("text"));
                return Task.FromResult(ExitCodes.Success);
            })],
            []);

        (int code, string output, _) = await RunAsync(app, CancellationToken.None, "echo", "hello");

        Assert.AreEqual(ExitCodes.Success, code);
        Assert.AreEqual("hello", output.Trim());
        Assert.AreEqual("echo", received?.Command.Name);
    }

    [TestMethod]
    public async Task CancelledCommand_ReturnsCancelledExitCode()
    {
        var spec = new CommandSpec("slow", "Slow", "Test", [], []);
        var app = new CliApp(
            [new CommandDefinition(spec, async (_, _, cancellationToken) =>
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return ExitCodes.Success;
            })],
            []);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        (int code, _, string error) = await RunAsync(app, cancellation.Token, "slow");

        Assert.AreEqual(ExitCodes.Cancelled, code);
        AssertMentions(error, "Cancelled.");
    }
}
