using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Models;
using Vnt.Core.Storage;
using Vnt.Core.Text;
using Vnt.Testing;

namespace Vnt.Translation.Tests;

[TestClass]
public sealed class PromptTests
{
    private static PromptInputs Inputs(string golden = "<!-- A note for the user. -->\n# Brief\n\nBe faithful.\n") => new(
        golden,
        "A story about a summer.",
        "- 春香 (Haruka): the heroine.",
        [new NameEntry("春香", "Haruka", 812), new NameEntry("謎の男", "", 3)],
        [new GlossaryTerm("魔導書", "grimoire", "Never \"magic book\".")]);

    [TestMethod]
    public void Instructions_HaveTheGoldenPromptFirstAndVntsRulesLast()
    {
        var prompt = new PromptBuilder(Inputs(), ["Don't use '['."], lengthBudget: 150, maxLines: 3);
        string system = prompt.System;

        string[] order = ["# Brief", "# The game", "## Story", "## Characters", "# Names", "# Glossary", "# Rules", "# Answer format"];
        int[] positions = order.Select(part => system.IndexOf(part, StringComparison.Ordinal)).ToArray();
        CollectionAssert.AreEqual(positions.Order().ToArray(), positions, string.Join(", ", order.Zip(positions)));
        Assert.IsFalse(positions.Contains(-1), "Every part is there.");

        Assert.IsFalse(system.Contains("A note for the user", StringComparison.Ordinal), "Comments in prompt.md are notes for the user.");
        StringAssert.Contains(system, "- 春香: Haruka");
        Assert.IsFalse(system.Contains("謎の男", StringComparison.Ordinal), "Names without a translation aren't listed.");
        StringAssert.Contains(system, "- 魔導書: grimoire (Never \"magic book\".)");
        StringAssert.Contains(system, "within about 150 characters: the message window shows 3 rows");
        StringAssert.Contains(system, "- Don't use '['.");
        StringAssert.Contains(system, "{\"translations\": [{\"n\": 1, \"jp\": \"...\", \"text\": \"...\"}");
    }

    [TestMethod]
    public void Instructions_AreTheSameEveryTime_AndTheHashFollowsThem()
    {
        var first = new PromptBuilder(Inputs(), [], 150, 3);
        var second = new PromptBuilder(Inputs(), [], 150, 3);
        var edited = new PromptBuilder(Inputs("# Brief\n\nBe playful.\n"), [], 150, 3);

        Assert.AreEqual(first.System, second.System);
        Assert.AreEqual(first.Hash, second.Hash);
        Assert.AreEqual(8, first.Hash.Length);
        Assert.AreNotEqual(first.Hash, edited.Hash, "Editing prompt.md changes the hash recorded with each line.");
    }

    [TestMethod]
    public void WithoutWordWrapOrContext_ThoseRulesAndSectionsAreLeftOut()
    {
        string system = new PromptBuilder(new PromptInputs("Brief.", null, null, [], []), [], null, 3).System;

        Assert.IsFalse(system.Contains("# The game", StringComparison.Ordinal));
        Assert.IsFalse(system.Contains("# Names", StringComparison.Ordinal));
        Assert.IsFalse(system.Contains("characters: the message window", StringComparison.Ordinal));
    }

    [TestMethod]
    public void BatchMessage_NumbersTheLinesAndGivesEarlierOnesForContext()
    {
        var prompt = new PromptBuilder(Inputs(), [], 150, 3);
        TextUnit earlier = TestProjects.Unit("s#1", "おはよう。", "春香", translation: "Morning.", status: TranslationStatus.Reviewed);
        TextUnit line = TestProjects.Unit("s#2", "行こう{[l]}！", "春香");
        TextUnit choice = TestProjects.Unit("s#3", "はい", kind: TextKind.Choice);

        string message = prompt.BatchMessage("scenario/ch01.ks", "*start", [earlier], [line, choice], ["Line 1: it was empty."]);

        StringAssert.Contains(message, "Script: scenario/ch01.ks\nScene: *start\n");
        StringAssert.Contains(message, "{\"speaker\":\"春香\",\"source\":\"おはよう。\",\"translation\":\"Morning.\"}");
        StringAssert.Contains(message, "- Line 1: it was empty.");
        StringAssert.Contains(message, "{\"n\":2,\"kind\":\"choice\",\"source\":\"はい\"}");
        IReadOnlyList<FakeLine> lines = FakeTranslationProvider.ReadLines(message);
        Assert.AreEqual(2, lines.Count);
        Assert.AreEqual("行こう{[l]}！", lines[0].Source, "Japanese and placeholders are written as they are.");
    }

    [TestMethod]
    public void BatchMessage_SaysWhereInterfaceLinesAreShown()
    {
        var prompt = new PromptBuilder(Inputs(), [], 150, 3);
        TextUnit menu = TestProjects.Unit("system/Menus.tjs#8.0", "システム(&S)", kind: TextKind.System) with
        {
            Context = new TextContext(1, Line: 8, Note: "menu item"),
        };

        string message = prompt.BatchMessage("system/Menus.tjs", null, [], [menu]);

        StringAssert.Contains(message, "{\"n\":1,\"kind\":\"system\",\"note\":\"menu item\",\"source\":\"システム(&S)\"}");
    }

    [TestMethod]
    public void NamesMessage_ListsTheNamesWithHowOftenTheyAppear()
    {
        string message = new PromptBuilder(Inputs(), [], null, 3).NamesMessage([new NameEntry("謎の男", "", 3)]);

        StringAssert.Contains(message, "{\"n\":1,\"name\":\"謎の男\",\"lines\":3}");
        Assert.AreEqual("謎の男", FakeTranslationProvider.ReadLines(message).Single().Source);
    }

    [TestMethod]
    public void LengthBudget_ComesFromTheWindowAndTheAverageLetterWidth()
    {
        var wrap = new WrapSettings { Mode = WrapMode.Fixed, Width = 60, MaxLines = 3 };

        Assert.AreEqual(162, LengthBudget.Characters(wrap, new FixedWidthMeasurer()), "60 columns × 3 rows, less 10%.");
        Assert.IsNull(LengthBudget.Characters(wrap with { Mode = WrapMode.Off }, new FixedWidthMeasurer()));
        Assert.IsNull(LengthBudget.Characters(null, null));
    }

    [TestMethod]
    public void TheBuiltInTemplate_KeepsHonorificsAndHasNoBracesToConfuseTheRules()
    {
        string template = GoldenPrompt.BuiltInTemplate;

        StringAssert.Contains(template, "Keep honorifics as in the Japanese");
        Assert.IsFalse(template.Contains('{', StringComparison.Ordinal));
        Assert.IsFalse(GoldenPrompt.ForModel(template).Contains("<!--", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task PromptFile_IsCreatedFromTheTemplateOnce()
    {
        using var temp = new TempDirectory();
        string project = temp.CreateDirectory("project");
        string tool = temp.CreateDirectory("tool");

        Assert.IsTrue(await GoldenPrompt.EnsureAsync(project, tool, CancellationToken.None));
        StringAssert.Contains(File.ReadAllText(GoldenPrompt.PathFor(project)), "# Translation brief");

        File.WriteAllText(GoldenPrompt.PathFor(project), "My own brief.");
        Assert.IsFalse(await GoldenPrompt.EnsureAsync(project, tool, CancellationToken.None));
        Assert.AreEqual("My own brief.", File.ReadAllText(GoldenPrompt.PathFor(project)), "An edited prompt.md is never replaced.");

        string other = temp.CreateDirectory("other");
        File.WriteAllText(Path.Combine(tool, GoldenPrompt.TemplateFileName), "House style.");
        await GoldenPrompt.EnsureAsync(other, tool, CancellationToken.None);
        Assert.AreEqual("House style.", File.ReadAllText(GoldenPrompt.PathFor(other)), "A personal template replaces the built-in one.");
    }
}
