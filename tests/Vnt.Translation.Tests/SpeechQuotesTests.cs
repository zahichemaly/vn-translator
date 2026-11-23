using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Testing;
using static Vnt.Testing.TestProjects;

namespace Vnt.Translation.Tests;

/// <summary>vnt, not the model, puts the quotation marks around lines that are one 「…」 quotation.</summary>
[TestClass]
public sealed class SpeechQuotesTests
{
    private const string Script = "scn/00_01.txt.scn";

    [TestMethod]
    public void OnlyLinesThatAreOneWholeQuotation_Count()
    {
        Assert.AreEqual("確かに", SpeechQuotes.Inside("「確かに」"));
        Assert.AreEqual("確かに", SpeechQuotes.Inside("　「確かに」"), "Indentation outside the brackets is fine.");
        Assert.AreEqual("手紙を読んだ", SpeechQuotes.Inside("『手紙を読んだ』"));
        Assert.AreEqual("彼は『うん』と言った", SpeechQuotes.Inside("「彼は『うん』と言った」"));
        Assert.AreEqual("一行目\n二行目", SpeechQuotes.Inside("「一行目\n二行目」"));

        Assert.IsNull(SpeechQuotes.Inside("「確かに」と言った"), "Narration around a quote.");
        Assert.IsNull(SpeechQuotes.Inside("「行こう」「うん」"), "Two quotations.");
        Assert.IsNull(SpeechQuotes.Inside("確かに"));
        Assert.IsNull(SpeechQuotes.Inside("「」"));
    }

    [TestMethod]
    public void TheProjectChoosesTheQuotationMarks()
    {
        Assert.AreEqual("\"True.\"", SpeechQuotes.For(null)!.Wrap("True."), "Straight quotes by default.");
        Assert.AreEqual("“True.”", SpeechQuotes.For(new TranslationSettings { Quotes = "curly" })!.Wrap("True."));
        Assert.IsNull(SpeechQuotes.For(new TranslationSettings { Quotes = "off" }));
        Assert.ThrowsExactly<VntException>(() => SpeechQuotes.For(new TranslationSettings { Quotes = "fancy" }));
    }

    [TestMethod]
    public void QuotesTheModelAddsAnyway_AreNotDoubled()
    {
        SpeechQuotes quotes = SpeechQuotes.For(null)!;

        Assert.AreEqual("\"True.\"", quotes.Wrap("\"True.\""));
        Assert.AreEqual("\"True.\"", quotes.Wrap("“True.”"), "Replaced by the project's style.");
        Assert.AreEqual("\"She said 'no'.\"", quotes.Wrap("She said 'no'."));
        Assert.AreEqual("True.", quotes.Unwrap("\"True.\""));
    }

    [TestMethod]
    public void QuotedLines_AreSentWithoutBrackets_AndEarlierOnesWithoutQuotes()
    {
        var prompt = new PromptBuilder(new PromptInputs("Brief.", null, null, [], []), [], null, 3, SpeechQuotes.For(null));
        TextUnit earlier = Unit("s#1", "「おはよう」", "誠一", translation: "\"Morning.\"", status: TranslationStatus.Reviewed);
        TextUnit line = Unit("s#2", "「確かに」", "誠一");
        TextUnit narration = Unit("s#3", "彼女は背が伸びていた。");

        string message = prompt.BatchMessage(Script, null, [earlier], [line, narration]);

        StringAssert.Contains(message, "{\"speaker\":\"誠一\",\"quoted\":true,\"source\":\"おはよう\",\"translation\":\"Morning.\"}");
        StringAssert.Contains(message, "{\"n\":1,\"speaker\":\"誠一\",\"quoted\":true,\"source\":\"確かに\"}");
        StringAssert.Contains(message, "{\"n\":2,\"source\":\"彼女は背が伸びていた。\"}");
        StringAssert.Contains(prompt.System, "Lines marked \"quoted\": true are spoken lines");
    }

    [TestMethod]
    public void TheInstructions_ShowAQuoteWrittenInsideText()
    {
        string withQuotes = new PromptBuilder(new PromptInputs("Brief.", null, null, [], []), [], null, 3, SpeechQuotes.For(null)).System;
        string without = new PromptBuilder(new PromptInputs("Brief.", null, null, [], []), [], null, 3).System;

        StringAssert.Contains(without, "\"text\": \"The sign said \\\"Closed\\\", so we went home.\"", "The example is always there.");
        Assert.IsFalse(without.Contains("\"quoted\": true", StringComparison.Ordinal), "With quotes off, the model writes its own.");
        StringAssert.Contains(withQuotes, "\"quoted\": true");
    }

    [TestMethod]
    public async Task TheRun_PutsTheQuotesAroundTheEnglish()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script, Unit("s#1", "「確かに」", "誠一", order: 1), Unit("s#2", "彼女は背が伸びていた。", order: 2));
        var provider = new FakeTranslationProvider
        {
            Answer = (lines, _) => FakeTranslationProvider.Reply(lines.Select(l => (l.N, l.Source == "確かに" ? "True." : "She had grown taller."))),
        };
        var settings = new TranslationSettings { Provider = "fake", Model = "fake-model", Concurrency = 1 };
        var prompt = new PromptBuilder(new PromptInputs("Brief.", null, null, [], []), [], null, 3, SpeechQuotes.For(settings));
        var setup = new TranslateSetup(project, settings, "fake-model", provider, new ProviderConnection(null, "k"), prompt, _ => null, null);

        await new TranslationRunner(setup, useCache: false).RunAsync(new TranslateOptions(), CancellationToken.None);

        TranslationFile file = ReadTranslationFile(project, Script);
        Assert.AreEqual("\"True.\"", file.Units[0].Translation, "The model wrote the words; vnt added the quotes.");
        Assert.AreEqual("She had grown taller.", file.Units[1].Translation, "Narration is left as it is.");
        StringAssert.Contains(provider.Requests[0].User, "\"quoted\":true,\"source\":\"確かに\"");
    }
}
