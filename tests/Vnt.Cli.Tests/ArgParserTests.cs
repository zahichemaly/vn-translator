using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Commands;
using Vnt.Cli.Parsing;
using Vnt.Cli.Tests.Fakes;

namespace Vnt.Cli.Tests;

[TestClass]
public sealed class ArgParserTests
{
    private static readonly ArgParser Parser = new(
        TestCatalog.Commands.Select(c => c.Spec).ToList(),
        CommandCatalog.GlobalOptions);

    private static ParseResult Parse(params string[] args) => Parser.Parse(args);

    private static Invocation ParseOk(params string[] args)
    {
        ParseResult result = Parse(args);
        if (result is ParseError error)
        {
            Assert.Fail($"Unexpected error: {error.Message}");
        }

        var invocation = result as Invocation;
        Assert.IsNotNull(invocation, $"Expected a command invocation, got {result}.");
        return invocation;
    }

    private static ParseError ParseFails(params string[] args)
    {
        var error = Parse(args) as ParseError;
        Assert.IsNotNull(error, "Expected a parse error.");
        return error;
    }

    private static void AssertMentions(string text, string expected) =>
        Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), $"Expected '{expected}' in: {text}");

    [TestMethod]
    public void NoArguments_ShowsGeneralHelp()
    {
        var help = Parse() as HelpRequest;
        Assert.IsNotNull(help);
        Assert.IsNull(help.Command);
    }

    [TestMethod]
    [DataRow("--help")]
    [DataRow("-h")]
    [DataRow("help")]
    public void HelpFlagOrCommand_ShowsGeneralHelp(string token)
    {
        var help = Parse(token) as HelpRequest;
        Assert.IsNotNull(help);
        Assert.IsNull(help.Command);
    }

    [TestMethod]
    public void HelpCommand_ShowsCommandHelp()
    {
        var help = Parse("help", "unpack") as HelpRequest;
        Assert.IsNotNull(help);
        Assert.AreEqual("unpack", help.Command?.Name);
    }

    [TestMethod]
    public void CommandWithHelpFlag_ShowsCommandHelp()
    {
        var help = Parse("init", "--help") as HelpRequest;
        Assert.IsNotNull(help);
        Assert.AreEqual("init", help.Command?.Name);
    }

    [TestMethod]
    public void HelpForUnknownCommand_Fails()
    {
        AssertMentions(ParseFails("help", "nope").Message, "Unknown command 'nope'");
    }

    [TestMethod]
    public void VersionFlag_ShowsVersion()
    {
        Assert.IsInstanceOfType<VersionRequest>(Parse("--version"));
    }

    [TestMethod]
    public void PositionalArgument_IsRead()
    {
        Invocation invocation = ParseOk("init", @"D:\Games\Some VN");
        Assert.AreEqual("init", invocation.Command.Name);
        Assert.AreEqual(@"D:\Games\Some VN", invocation.Argument("game_dir"));
    }

    [TestMethod]
    public void OptionValue_AfterSpace()
    {
        Assert.AreEqual("MyGame", ParseOk("init", "D:\\Game", "--name", "MyGame").Option("name"));
    }

    [TestMethod]
    public void OptionValue_AfterEquals()
    {
        Assert.AreEqual("MyGame", ParseOk("init", "D:\\Game", "--name=MyGame").Option("name"));
    }

    [TestMethod]
    public void OptionsMayComeBeforeArguments()
    {
        Invocation invocation = ParseOk("init", "--name", "MyGame", "D:\\Game");
        Assert.AreEqual("D:\\Game", invocation.Argument("game_dir"));
        Assert.AreEqual("MyGame", invocation.Option("name"));
    }

    [TestMethod]
    public void Flag_IsRecorded()
    {
        Invocation invocation = ParseOk("unpack", "--all");
        Assert.IsTrue(invocation.HasOption("all"));
        Assert.IsFalse(invocation.HasOption("from-folder"));
    }

    [TestMethod]
    public void GlobalOption_BeforeCommand()
    {
        Assert.AreEqual("SomeVN", ParseOk("--project", "SomeVN", "unpack").Option("project"));
    }

    [TestMethod]
    public void GlobalOption_AfterCommand()
    {
        Assert.AreEqual("SomeVN", ParseOk("unpack", "--project=SomeVN").Option("project"));
    }

    [TestMethod]
    public void CommandNames_IgnoreCase()
    {
        Assert.AreEqual("unpack", ParseOk("UNPACK").Command.Name);
    }

    [TestMethod]
    public void DoubleDash_TreatsTheRestAsArguments()
    {
        Assert.AreEqual("-odd-folder", ParseOk("init", "--", "-odd-folder").Argument("game_dir"));
    }

    [TestMethod]
    public void UnknownCommand_SuggestsTheClosestOne()
    {
        ParseError error = ParseFails("unpak");
        AssertMentions(error.Message, "Unknown command 'unpak'");
        AssertMentions(error.Message, "Did you mean 'unpack'?");
        Assert.IsNull(error.Command);
    }

    [TestMethod]
    public void UnknownOption_Fails()
    {
        ParseError error = ParseFails("unpack", "--bogus");
        AssertMentions(error.Message, "Unknown option '--bogus'");
        Assert.AreEqual("unpack", error.Command?.Name);
    }

    [TestMethod]
    public void OptionOfAnotherCommand_Fails()
    {
        AssertMentions(ParseFails("export", "--all").Message, "Unknown option '--all'");
    }

    [TestMethod]
    public void MissingArgument_Fails()
    {
        AssertMentions(ParseFails("init").Message, "Missing <game_dir>");
    }

    [TestMethod]
    public void ExtraArgument_Fails()
    {
        AssertMentions(ParseFails("status", "extra").Message, "Unexpected argument 'extra'");
    }

    [TestMethod]
    public void OptionWithoutValue_Fails()
    {
        AssertMentions(ParseFails("init", "D:\\Game", "--name").Message, "needs a value");
    }

    [TestMethod]
    public void FlagWithValue_Fails()
    {
        AssertMentions(ParseFails("unpack", "--all=yes").Message, "doesn't take a value");
    }

    [TestMethod]
    public void RepeatedOption_Fails()
    {
        AssertMentions(ParseFails("init", "D:\\Game", "--name", "a", "--name", "b").Message, "more than once");
    }

    [TestMethod]
    public void VersionAfterCommand_IsAnUnknownOption()
    {
        AssertMentions(ParseFails("unpack", "--version").Message, "Unknown option '--version'");
    }
}
