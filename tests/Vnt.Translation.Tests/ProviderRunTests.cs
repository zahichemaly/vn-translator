using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Testing;
using Vnt.Translation.Http;
using Vnt.Translation.Providers;
using static Vnt.Testing.TestProjects;

namespace Vnt.Translation.Tests;

/// <summary>Runs, estimates and checks through the real provider code, with recorded HTTP answers.</summary>
[TestClass]
public sealed class ProviderRunTests
{
    private const string Script = "scenario/ch01.ks";

    private static TranslateSetup Setup(Project project, ITranslationProvider provider, TranslationSettings? settings = null)
    {
        settings ??= new TranslationSettings
        {
            Provider = provider.Id, Model = "claude-opus-5-5", Concurrency = 1, Prices = PriceTable.Find("claude-opus-5-5"),
        };
        var prompt = new PromptBuilder(new PromptInputs("Translate well.", null, null, [], []), [], 100, 3);
        return new TranslateSetup(project, settings, settings.Model!, provider, new ProviderConnection(null, "sk-test"), prompt, _ => null, null);
    }

    /// <summary>A Messages API answer translating every line of the request, from the given model.</summary>
    private static HttpResponseMessage Translate(RecordedRequest request, string model)
    {
        string user = request.Json["messages"]![0]!["content"]!.GetValue<string>();
        var translations = new JsonArray(FakeTranslationProvider.ReadLines(user)
            .Select(l => (JsonNode)new JsonObject { ["n"] = l.N, ["text"] = FakeTranslationProvider.English(l) }).ToArray());
        var message = new JsonObject
        {
            ["type"] = "message",
            ["model"] = model,
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = new JsonObject { ["translations"] = translations }.ToJsonString() }),
            ["stop_reason"] = "end_turn",
            ["usage"] = new JsonObject { ["input_tokens"] = 100, ["cache_read_input_tokens"] = 900, ["output_tokens"] = 50 },
        };
        return FakeHttpHandler.Json(200, message.ToJsonString());
    }

    [TestMethod]
    public async Task ARun_ThroughTheAnthropicProvider_FillsTheFile_AndCountsFallbacks()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script, Unit("ch01#0", "おはよう。", order: 1), Unit("ch01#1", "行こう。", order: 2));
        var handler = new FakeHttpHandler { Respond = request => Translate(request, "claude-opus-5") };

        TranslateResult result = await new TranslationRunner(Setup(project, new AnthropicProvider(JsonHttp.Create(handler))), useCache: true)
            .RunAsync(new TranslateOptions(), CancellationToken.None);

        Assert.AreEqual(2, result.Translated);
        Assert.AreEqual(2, result.FallbackLines, "The answer came from claude-opus-5, not the chosen claude-opus-5-5.");
        Assert.AreEqual(new TokenUsage(1000, 50, 900), result.Usage);
        Assert.AreEqual("claude-opus-5", ReadTranslationFile(project, Script).Units[0].Origin?.Model);
        Assert.IsNotNull(UsageStats.Read(project.Root, "anthropic/claude-opus-5-5"), "The run's usage is recorded for estimates.");
    }

    [TestMethod]
    public async Task Estimate_CountsTokensWithAnthropic_AndPricesThem()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script, Enumerable.Range(0, 120).Select(i => Unit($"ch01#{i}", "今日もいい天気だね。", order: i + 1)).ToArray());
        var handler = new FakeHttpHandler();
        handler.Respond = request =>
        {
            string user = request.Json["messages"]![0]!["content"]!.GetValue<string>();
            return FakeHttpHandler.Json(200, $$"""{"input_tokens": {{(user == "-" ? 1000 : 1000 + user.Length / 2)}}}""");
        };

        CostEstimate estimate = await CostEstimator.EstimateAsync(
            Setup(project, new AnthropicProvider(JsonHttp.Create(handler))), new TranslateOptions(), CancellationToken.None);

        Assert.IsTrue(estimate.CountedByProvider);
        Assert.AreEqual(2, estimate.Requests, "120 lines in batches of 60.");
        Assert.AreEqual(120, estimate.Lines);
        Assert.AreEqual(1000, estimate.CachedTokens, "The instructions are read from the cache after the first request.");
        Assert.IsTrue(estimate.InputTokens > 2000);
        Assert.IsTrue(estimate.Cost > 0m);
        Assert.IsTrue(handler.Requests.All(r => r.Url.EndsWith("/v1/messages/count_tokens", StringComparison.Ordinal)), "Nothing is translated.");
    }

    [TestMethod]
    public async Task Estimate_UsesTheOutputMeasuredByEarlierRuns()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script, Enumerable.Range(0, 40).Select(i => Unit($"ch01#{i}", "行こう。", order: i + 1)).ToArray());
        var provider = new FakeTranslationProvider();
        TranslateSetup setup = Setup(project, provider);
        await new TranslationRunner(setup, useCache: true).RunAsync(new TranslateOptions(), CancellationToken.None);

        CostEstimate estimate = await CostEstimator.EstimateAsync(setup, new TranslateOptions(Retranslate: true), CancellationToken.None);

        Assert.IsTrue(estimate.MeasuredOutput);
        Assert.AreEqual(200, estimate.OutputTokens, "The fake answered 200 output tokens for the 40 lines.");
        Assert.IsFalse(estimate.CountedByProvider, "The fake can't count tokens, so the characters are used.");
    }

    [TestMethod]
    public async Task Check_SendsTwoLines_AndReportsWhetherTheFormatWasFollowed()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        var good = new FakeTranslationProvider();
        var broken = new FakeTranslationProvider { Answer = (_, _) => new ProviderReply("Sure, here you go!", null, TokenUsage.None, "local-model") };

        CheckResult fine = await TranslationRunner.CheckAsync(Setup(project, good), CancellationToken.None);
        CheckResult wrong = await TranslationRunner.CheckAsync(Setup(project, broken), CancellationToken.None);

        Assert.IsNull(fine.Problem);
        Assert.AreEqual(2, fine.Texts.Count);
        StringAssert.Contains(fine.Texts[1], "{[l]}", "The placeholder survived.");
        Assert.AreEqual("the answer wasn't JSON", wrong.Problem);
        Assert.AreEqual("local-model", wrong.Model);
    }
}
