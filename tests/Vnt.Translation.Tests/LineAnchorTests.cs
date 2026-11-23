using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Testing;
using static Vnt.Testing.TestProjects;

namespace Vnt.Translation.Tests;

/// <summary>
/// The model copies the start of each line's Japanese ("jp") before its English, so it stays on the right line,
/// and vnt sees when an answer slipped onto the next line after splitting a long one.
/// </summary>
[TestClass]
public sealed class LineAnchorTests
{
    private const string Script = "scn/00_01.txt.scn";

    [TestMethod]
    public void TheCopiedStart_MustFitTheLine()
    {
        Assert.IsTrue(LineAnchor.Matches("ゼンマイ仕掛けの古い時計だが、前に見た時と全く同じだ。", "ゼンマイ"));
        Assert.IsFalse(LineAnchor.Matches("……ほんと変わってないな", "今でも"), "The second half of the line before.");
        Assert.IsFalse(LineAnchor.Matches("まあな", "そもそも"));
    }

    [TestMethod]
    public void Punctuation_Readings_Placeholders_AndWidths_DontCount()
    {
        Assert.IsTrue(LineAnchor.Matches("「……久しぶりだな」", "久しぶり"));
        Assert.IsTrue(LineAnchor.Matches("……久しぶりだな", "……久し"));
        Assert.IsTrue(LineAnchor.Matches("[か　ず　は,1]一葉。姿が見えない", "一葉。姿"), "The reading left out.");
        Assert.IsTrue(LineAnchor.Matches("[か　ず　は,1]一葉。姿が見えない", "[か　ず　は,1]一葉"), "The reading copied.");
        Assert.IsTrue(LineAnchor.Matches("[か　ず　は,1]一葉。姿が見えない", "かずは"), "Only the reading's letters.");
        Assert.IsTrue(LineAnchor.Matches("{[l]}じゃあ、行こうか。", "じゃあ"));
        Assert.IsTrue(LineAnchor.Matches("ＩＴ産業では", "IT産業"));
    }

    [TestMethod]
    public void NothingToCompare_Passes()
    {
        Assert.IsTrue(LineAnchor.Matches("「………………」", "………"), "Lines of only punctuation.");
        Assert.IsTrue(LineAnchor.Matches("まあな", null), "Models that leave \"jp\" out aren't failed for it.");
        Assert.IsTrue(LineAnchor.Matches("まあな", ""));
    }

    [TestMethod]
    public void TheAnswerReader_KeepsTheCopiedStarts()
    {
        ParsedAnswer answer = AnswerReader.Read("""{"translations": [{"n": 1, "jp": "またか", "text": "Not again."}, {"n": 2, "text": "Fine."}]}""");

        Assert.AreEqual("またか", answer.Anchors[1]);
        Assert.IsFalse(answer.Anchors.ContainsKey(2));
        Assert.AreEqual("Fine.", answer.Texts[2]);
    }

    [TestMethod]
    public void TheInstructions_AskForOneEntryPerLine_WithItsStart()
    {
        string system = new PromptBuilder(new PromptInputs("Brief.", null, null, [], []), [], null, 3).System;

        StringAssert.Contains(system, "Never split a line into two entries or join two lines into one.");
        StringAssert.Contains(system, "\"jp\": the first few characters (3 to 5) of that line's \"source\", copied exactly.");
        StringAssert.Contains(system, "{\"n\": 2, \"jp\": \"看板には\", \"text\": \"The sign said");
        JsonArray required = PromptBuilder.OutputSchema()["properties"]!["translations"]!["items"]!["required"]!.AsArray();
        CollectionAssert.AreEqual(new[] { "n", "jp", "text" }, required.Select(r => r!.GetValue<string>()).ToArray());
    }

    [TestMethod]
    public async Task AnAnswerThatSlipsOntoTheNextLine_IsAskedAgain_WithTheSplitLine()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script,
            Unit("s#1", "ゼンマイ仕掛けの古い時計だ。今でも動いているようだった。", order: 1),
            Unit("s#2", "「……ほんと変わってないな」", "誠一", order: 2),
            Unit("s#3", "「まあな」", "誠一", order: 3));
        var provider = new FakeTranslationProvider { Answer = SlipsOnce };
        var settings = new TranslationSettings { Provider = "fake", Model = "fake-model", Concurrency = 1 };
        var prompt = new PromptBuilder(new PromptInputs("Brief.", null, null, [], []), [], null, 3, SpeechQuotes.For(settings));
        var setup = new TranslateSetup(project, settings, "fake-model", provider, new ProviderConnection(null, "k"), prompt, _ => null, null);

        await new TranslationRunner(setup, useCache: false).RunAsync(new TranslateOptions(), CancellationToken.None);

        Assert.AreEqual(2, provider.RequestCount, "One retry, for all three lines.");
        string retry = provider.Requests[1].User;
        StringAssert.Contains(retry, "Line 1: the entries after it were for other lines, so its own entry may hold only part of it.");
        StringAssert.Contains(retry, "Line 2: the entry for it translated another line (its \"jp\" was \"今でも\", but the line starts \"……ほんと変わっ\").");
        TranslationFile file = ReadTranslationFile(project, Script);
        Assert.AreEqual("It's an old clockwork clock. It still seems to run.", file.Units[0].Translation);
        Assert.AreEqual("\"...You really haven't changed.\"", file.Units[1].Translation);
        Assert.AreEqual("\"Well, yeah.\"", file.Units[2].Translation);

        // The first answer splits line 1 in two, as a small model did, and every entry after it slips by one.
        // The retry answers properly.
        static ProviderReply SlipsOnce(IReadOnlyList<FakeLine> lines, ProviderRequest request) =>
            request.User.Contains("had problems", StringComparison.Ordinal)
                ? Reply(
                    (1, "ゼンマイ", "It's an old clockwork clock. It still seems to run."),
                    (2, "……ほんと", "...You really haven't changed."),
                    (3, "まあな", "Well, yeah."))
                : Reply(
                    (1, "ゼンマイ", "It's an old clockwork clock."),
                    (2, "今でも", "It still seems to run."),
                    (3, "……ほんと", "...You really haven't changed."));
    }

    private static ProviderReply Reply(params (int N, string Jp, string Text)[] entries)
    {
        var list = new JsonArray();
        foreach ((int n, string jp, string text) in entries)
        {
            list.Add(new JsonObject { ["n"] = n, ["jp"] = jp, ["text"] = text });
        }

        return new ProviderReply(new JsonObject { ["translations"] = list }.ToJsonString(), null, new TokenUsage(1000, 200));
    }
}
