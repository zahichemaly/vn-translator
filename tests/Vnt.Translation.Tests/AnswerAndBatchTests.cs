using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Models;
using Vnt.Testing;
using static Vnt.Testing.TestProjects;

namespace Vnt.Translation.Tests;

[TestClass]
public sealed class AnswerAndBatchTests
{
    [TestMethod]
    public void Answer_IsReadFromPlainJson()
    {
        ParsedAnswer answer = AnswerReader.Read("{\"translations\": [{\"n\": 1, \"text\": \"Hello.\"}, {\"n\": \"2\", \"text\": \"Bye.\"}]}");

        Assert.IsNull(answer.Error);
        Assert.AreEqual("Hello.", answer.Texts[1]);
        Assert.AreEqual("Bye.", answer.Texts[2], "A number written as a string is accepted.");
    }

    [TestMethod]
    public void Answer_IsFoundInsideThinkingTextAndCodeFences()
    {
        const string reply = "<think>The speaker is Haru, so {casual}.</think>\nHere you go:\n```json\n" +
            "{\"translations\": [{\"n\": 1, \"text\": \"Hi!\"},]}\n```";

        ParsedAnswer answer = AnswerReader.Read(reply);

        Assert.IsNull(answer.Error);
        Assert.AreEqual("Hi!", answer.Texts[1]);
    }

    [TestMethod]
    public void BrokenAnswers_SayWhatWasWrong()
    {
        Assert.AreEqual("the answer was empty", AnswerReader.Read("  ").Error);
        Assert.AreEqual("the answer wasn't JSON", AnswerReader.Read("Sorry, I can't.").Error);
        Assert.AreEqual("the answer wasn't valid JSON", AnswerReader.Read("{\"translations\": [}").Error);
        Assert.AreEqual("the answer had no \"translations\" list", AnswerReader.Read("{\"lines\": []}").Error);

        ParsedAnswer twice = AnswerReader.Read("{\"translations\": [{\"n\": 1, \"text\": \"A\"}, {\"n\": 1, \"text\": \"B\"}]}");
        Assert.IsTrue(twice.Duplicates.Contains(1));
    }

    [TestMethod]
    public void Batches_FollowScenesAndSizes_WithEarlierLinesAsContext()
    {
        TextUnit[] units =
        [
            Unit("s#a.0", "一", label: "*a"), Unit("s#a.1", "二", label: "*a", translation: "Two", status: TranslationStatus.Reviewed),
            Unit("s#a.2", "三", label: "*a"), Unit("s#a.3", "四", label: "*a"), Unit("s#b.0", "五", label: "*b"),
        ];

        List<TranslationBatch> batches = BatchPlanner.Plan(
            [("s", units)], u => string.IsNullOrEmpty(u.Translation), batchLines: 2, contextLines: 2);

        CollectionAssert.AreEqual(new[] { "s#a.0,s#a.2", "s#a.3", "s#b.0" }, batches.Select(b => string.Join(',', b.Lines.Select(l => l.Id))).ToArray());
        CollectionAssert.AreEqual(new[] { "s#a.1", "s#a.2" }, batches[1].Context.Select(c => c.Id).ToArray(), "The two lines before, translated or not.");
        Assert.AreEqual("*b", batches[2].Label);
        Assert.AreEqual(0, batches[0].Context.Count);

        List<TranslationBatch> limited = BatchPlanner.Plan([("s", units)], u => string.IsNullOrEmpty(u.Translation), 60, 8, limit: 2);
        Assert.AreEqual(2, limited.Sum(b => b.Lines.Count), "--limit counts lines across batches.");
    }

    [TestMethod]
    public void ScriptsThatLabelEveryMessage_StillGetFullBatches()
    {
        TextUnit[] units = Enumerable.Range(0, 100).Select(i => Unit($"s#{i}", "行こう。", label: $"*label{i:000}", order: i + 1)).ToArray();

        List<TranslationBatch> batches = BatchPlanner.Plan([("s", units)], _ => true, batchLines: 60, contextLines: 8);

        CollectionAssert.AreEqual(new[] { 30, 30, 30, 10 }, batches.Select(b => b.Lines.Count).ToArray(), "A label starts a new request once one is half full.");
    }

    [TestMethod]
    public void SmallContextWindows_ShrinkBatches_AndTooSmallOnesAreRefused()
    {
        TextUnit[] sample = Enumerable.Range(0, 10).Select(i => Unit($"s#{i}", new string('あ', 40))).ToArray();

        (int lines, int context) = BatchPlanner.FitToContext(4096, systemTokens: 1500, batchLines: 60, contextLines: 8, sample);
        Assert.IsTrue(lines is >= 1 and < 60, $"{lines} lines");
        Assert.IsTrue(context < 8, $"{context} context lines");
        Assert.AreEqual((60, 8), BatchPlanner.FitToContext(null, 1500, 60, 8, sample), "Unknown windows (cloud models) aren't limited.");

        VntException tooSmall = Assert.ThrowsExactly<VntException>(() => BatchPlanner.FitToContext(2000, 1800, 60, 8, sample));
        StringAssert.Contains(tooSmall.Message, "too small");
    }

    [TestMethod]
    public void AnswerRoom_StaysWithinALocalModelsWindow()
    {
        var cloud = new Vnt.Core.Projects.TranslationSettings { ModelInfo = new Vnt.Core.Projects.ModelInfo { MaxOutputTokens = 128_000 } };
        var local = new Vnt.Core.Projects.TranslationSettings { ModelInfo = new Vnt.Core.Projects.ModelInfo { ContextTokens = 8192 } };
        string system = new string('a', 4000);   // about 1,000 tokens
        string message = new string('あ', 2000); // about 2,000 tokens

        Assert.AreEqual(8000, TranslationRunner.MaxOutputTokens(cloud, system, message, 20), "400 tokens a line.");
        Assert.AreEqual(8192 - 1000 - 2000 - 256, TranslationRunner.MaxOutputTokens(local, system, message, 20), "What the window leaves.");
        Assert.AreEqual(512, TranslationRunner.MaxOutputTokens(local, system, new string('あ', 9000), 20), "Never less than 512.");
    }

    [TestMethod]
    public void TokenEstimate_CountsJapaneseAsAboutOneTokenACharacter()
    {
        Assert.AreEqual(5, TokenEstimate.Of("おはよう！"));
        Assert.AreEqual(3, TokenEstimate.Of("Hello world"));
    }
}
