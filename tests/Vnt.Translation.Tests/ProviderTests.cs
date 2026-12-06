using System.Net.Http;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Testing;
using Vnt.Translation.Http;
using Vnt.Translation.Providers;

namespace Vnt.Translation.Tests;

/// <summary>
/// The Anthropic and OpenAI-compatible providers against recorded answers in the shapes the APIs document, so an API
/// change shows up as a failing test.
/// </summary>
[TestClass]
public sealed class ProviderTests
{
    private static readonly ProviderConnection Key = new(null, "sk-test");

    private static ProviderRequest Request(JsonObject? options = null, bool schema = true) =>
        new("claude-opus-5-5", "Instructions.", "Translate these lines:\n[\n{\"n\":1,\"source\":\"おはよう\"}\n]\n", 4096, options,
            schema ? PromptBuilder.OutputSchema() : null);

    private const string AnthropicModels = """
        {"data": [
          {"type": "model", "id": "claude-opus-5-5", "display_name": "Claude Opus 5.5", "created_at": "2026-09-01T00:00:00Z",
           "max_input_tokens": 1000000, "max_tokens": 128000, "lifecycle": "active",
           "capabilities": {"structured_outputs": {"supported": true}, "batch": {"supported": true},
             "effort": {"supported": true, "low": {"supported": true}, "medium": {"supported": true}, "high": {"supported": true},
                        "xhigh": {"supported": true}, "max": {"supported": true}}}},
          {"type": "model", "id": "claude-retired", "display_name": "Old", "created_at": "2024-01-01T00:00:00Z", "lifecycle": "retired"}
        ], "has_more": false, "first_id": "claude-opus-5-5", "last_id": "claude-retired"}
        """;

    private const string AnthropicMessage = """
        {"id": "msg_1", "type": "message", "role": "assistant", "model": "claude-opus-5-5",
         "content": [{"type": "thinking", "thinking": "Haru greets."}, {"type": "text", "text": "{\"translations\": [{\"n\": 1, \"text\": \"Morning!\"}]}"}],
         "stop_reason": "end_turn", "stop_details": null,
         "usage": {"input_tokens": 120, "cache_read_input_tokens": 2000, "cache_creation_input_tokens": 0, "output_tokens": 300}}
        """;

    [TestMethod]
    public async Task Anthropic_ListsModelsWithLimitsAndCapabilities()
    {
        var handler = new FakeHttpHandler { Respond = _ => FakeHttpHandler.Json(200, AnthropicModels) };

        IReadOnlyList<ModelChoice> models = await new AnthropicProvider(JsonHttp.Create(handler)).ListModelsAsync(Key, CancellationToken.None);

        RecordedRequest request = handler.Requests.Single();
        Assert.AreEqual("https://api.anthropic.com/v1/models?limit=1000", request.Url);
        Assert.AreEqual("sk-test", request.Header("x-api-key"));
        Assert.AreEqual("2026-10-21", request.Header("anthropic-version"));
        ModelChoice opus = models.Single();
        Assert.AreEqual("Claude Opus 5.5", opus.DisplayName);
        Assert.AreEqual(1_000_000, opus.ContextTokens);
        Assert.AreEqual(128_000, opus.MaxOutputTokens);
        Assert.AreEqual("""{"structuredOutputs":true,"effort":["low","medium","high","xhigh","max"],"batch":true}""", opus.Capabilities!.ToJsonString());
    }

    [TestMethod]
    public async Task Anthropic_SendsCachedInstructionsSchemaAndEffort_AndReadsTheAnswer()
    {
        var handler = new FakeHttpHandler { Respond = _ => FakeHttpHandler.Json(200, AnthropicMessage) };

        ProviderReply reply = await new AnthropicProvider(JsonHttp.Create(handler))
            .SendAsync(Key, Request(new JsonObject { ["effort"] = "high" }), CancellationToken.None);

        RecordedRequest request = handler.Requests.Single();
        JsonObject body = request.Json;
        Assert.AreEqual("https://api.anthropic.com/v1/messages", request.Url);
        Assert.AreEqual(AnthropicProvider.FallbackBeta, request.Header("anthropic-beta"));
        Assert.AreEqual("default", body["fallbacks"]!.GetValue<string>());
        Assert.AreEqual("ephemeral", body["system"]![0]!["cache_control"]!["type"]!.GetValue<string>());
        Assert.AreEqual("json_schema", body["output_config"]!["format"]!["type"]!.GetValue<string>());
        Assert.AreEqual("high", body["output_config"]!["effort"]!.GetValue<string>());
        Assert.IsFalse(body.ContainsKey("temperature"), "Current Claude models reject sampling parameters.");
        Assert.IsFalse(body.ContainsKey("effort"));

        Assert.AreEqual("{\"translations\": [{\"n\": 1, \"text\": \"Morning!\"}]}", reply.Text, "Only text blocks, not thinking.");
        Assert.AreEqual(new TokenUsage(2120, 300, 2000, 0), reply.Usage, "Input tokens include those read from the cache.");
        Assert.AreEqual("claude-opus-5-5", reply.ModelUsed);
    }

    [TestMethod]
    public async Task Anthropic_Refusals_AreReported()
    {
        var handler = new FakeHttpHandler
        {
            Respond = _ => FakeHttpHandler.Json(200, """
                {"id": "msg_2", "type": "message", "model": "claude-opus-5-5", "content": [], "stop_reason": "refusal",
                 "stop_details": {"type": "refusal", "category": "cyber"}, "usage": {"input_tokens": 50, "output_tokens": 0}}
                """),
        };

        ProviderReply reply = await new AnthropicProvider(JsonHttp.Create(handler)).SendAsync(Key, Request(), CancellationToken.None);

        Assert.AreEqual("refused (cyber)", reply.Refusal);
        Assert.IsNull(reply.Text);
    }

    [TestMethod]
    public async Task Anthropic_ModelsWithoutFallbacks_AreAskedAgainWithout()
    {
        var handler = new FakeHttpHandler();
        handler.Respond = request => request.Json.ContainsKey("fallbacks")
            ? FakeHttpHandler.Json(400, """{"type": "error", "error": {"type": "invalid_request_error", "message": "fallbacks: no fallback model for this model"}}""")
            : FakeHttpHandler.Json(200, AnthropicMessage);
        var provider = new AnthropicProvider(JsonHttp.Create(handler));

        await provider.SendAsync(Key, Request(), CancellationToken.None);
        await provider.SendAsync(Key, Request(), CancellationToken.None);

        Assert.AreEqual(3, handler.Requests.Count, "Once with fallbacks, then without from then on.");
        Assert.IsNull(handler.Requests[2].Header("anthropic-beta"));
        await provider.SendAsync(Key, Request(new JsonObject { ["fallbacks"] = false }), CancellationToken.None);
        Assert.IsFalse(handler.Requests[^1].Json.ContainsKey("fallbacks"));
    }

    [TestMethod]
    public async Task Anthropic_Errors_SayWhetherToRetry()
    {
        async Task<ProviderException> Fail(HttpResponseMessage answer)
        {
            var handler = new FakeHttpHandler { Respond = _ => answer };
            return await Assert.ThrowsExactlyAsync<ProviderException>(() =>
                new AnthropicProvider(JsonHttp.Create(handler)).SendAsync(Key, Request(), CancellationToken.None));
        }

        const string Limited = """{"type": "error", "error": {"type": "rate_limit_error", "message": "Too many requests"}}""";
        ProviderException limited = await Fail(FakeHttpHandler.Json(429, Limited, TimeSpan.FromSeconds(7)));
        ProviderException capped = await Fail(FakeHttpHandler.Json(429, Limited));
        ProviderException overloaded = await Fail(FakeHttpHandler.Json(529, """{"type": "error", "error": {"type": "overloaded_error", "message": "Overloaded"}}"""));
        ProviderException badKey = await Fail(FakeHttpHandler.Json(401, """{"type": "error", "error": {"type": "authentication_error", "message": "invalid x-api-key"}}"""));
        ProviderException retired = await Fail(FakeHttpHandler.Json(404, """{"type": "error", "error": {"type": "not_found_error", "message": "model: claude-old"}}"""));

        Assert.IsTrue(limited.Retryable);
        Assert.AreEqual(TimeSpan.FromSeconds(7), limited.RetryAfter);
        Assert.IsFalse(capped.Retryable, "A 429 without retry-after is a spend limit; retrying won't help.");
        StringAssert.Contains(capped.Message, "spend limit");
        Assert.IsNull(capped.Fix);
        Assert.IsTrue(overloaded.Retryable);
        StringAssert.Contains(badKey.Message, "vnt config api-key anthropic");
        Assert.AreEqual(VntFixAction.SetApiKey, badKey.Fix?.Action);
        Assert.AreEqual("anthropic", badKey.Fix?.Value);
        Assert.IsFalse(badKey.Problem.Contains("vnt ", StringComparison.Ordinal), badKey.Problem);
        Assert.AreEqual(VntFixAction.ChooseModel, retired.Fix?.Action);
        StringAssert.Contains(retired.Message, "vnt config model");
    }

    [TestMethod]
    public async Task Anthropic_CountsTokensForFree()
    {
        var handler = new FakeHttpHandler { Respond = _ => FakeHttpHandler.Json(200, """{"input_tokens": 1234}""") };

        long? tokens = await new AnthropicProvider(JsonHttp.Create(handler)).CountTokensAsync(Key, Request(), CancellationToken.None);

        Assert.AreEqual(1234, tokens);
        Assert.AreEqual("https://api.anthropic.com/v1/messages/count_tokens", handler.Requests.Single().Url);
        Assert.IsFalse(handler.Requests.Single().Json.ContainsKey("max_tokens"));
    }

    private const string OpenAIModels = """
        {"object": "list", "data": [
          {"id": "gpt-5.1", "object": "model", "created": 1760000000, "owned_by": "system"},
          {"id": "text-embedding-3-large", "object": "model", "created": 1700000000, "owned_by": "system"}
        ]}
        """;

    private const string ChatAnswer = """
        {"id": "chatcmpl-1", "object": "chat.completion", "created": 1, "model": "gpt-5.1-2026-01-01",
         "choices": [{"index": 0, "message": {"role": "assistant", "content": "{\"translations\": [{\"n\": 1, \"text\": \"Morning!\"}]}", "refusal": null}, "finish_reason": "stop"}],
         "usage": {"prompt_tokens": 1500, "completion_tokens": 200, "prompt_tokens_details": {"cached_tokens": 1024}}}
        """;

    [TestMethod]
    public async Task OpenAI_HidesModelsThatCantTranslate()
    {
        var handler = new FakeHttpHandler { Respond = _ => FakeHttpHandler.Json(200, OpenAIModels) };

        IReadOnlyList<ModelChoice> models = await OpenAICompatibleProvider.OpenAI(JsonHttp.Create(handler)).ListModelsAsync(Key, CancellationToken.None);

        Assert.AreEqual("https://api.openai.com/v1/models", handler.Requests.Single().Url);
        Assert.AreEqual("Bearer sk-test", handler.Requests.Single().Header("Authorization"));
        CollectionAssert.AreEqual(new[] { true, false }, models.Select(m => m.Translates).ToArray());
        Assert.AreEqual(DateTimeOffset.FromUnixTimeSeconds(1760000000), models[0].Created);
    }

    [TestMethod]
    public async Task OpenAI_SendsASchemaAndReadsTheAnswer()
    {
        var handler = new FakeHttpHandler { Respond = _ => FakeHttpHandler.Json(200, ChatAnswer) };

        ProviderReply reply = await OpenAICompatibleProvider.OpenAI(JsonHttp.Create(handler)).SendAsync(Key, Request(), CancellationToken.None);

        JsonObject body = handler.Requests.Single().Json;
        Assert.AreEqual("https://api.openai.com/v1/chat/completions", handler.Requests.Single().Url);
        Assert.AreEqual("system", body["messages"]![0]!["role"]!.GetValue<string>());
        Assert.AreEqual(4096, body["max_completion_tokens"]!.GetValue<int>(), "What OpenAI's reasoning models need.");
        Assert.IsTrue(body["response_format"]!["json_schema"]!["strict"]!.GetValue<bool>());
        Assert.AreEqual(new TokenUsage(1500, 200, 1024), reply.Usage);
        Assert.AreEqual("gpt-5.1-2026-01-01", reply.ModelUsed);
        StringAssert.Contains(reply.Text, "Morning!");
    }

    [TestMethod]
    public async Task OpenAI_RefusalsAndContentFilters_AreRefusals()
    {
        string Answer(string message, string finish) =>
            $$$"""{"model": "gpt-5.1", "choices": [{"message": {{{message}}}, "finish_reason": "{{{finish}}}"}], "usage": {}}""";
        var refusal = new FakeHttpHandler { Respond = _ => FakeHttpHandler.Json(200, Answer("""{"content": null, "refusal": "I can't help with that."}""", "stop")) };
        var filtered = new FakeHttpHandler { Respond = _ => FakeHttpHandler.Json(200, Answer("""{"content": ""}""", "content_filter")) };

        Assert.AreEqual("refused (I can't help with that.)",
            (await OpenAICompatibleProvider.OpenAI(JsonHttp.Create(refusal)).SendAsync(Key, Request(), CancellationToken.None)).Refusal);
        Assert.AreEqual("refused (content filter)",
            (await OpenAICompatibleProvider.OpenAI(JsonHttp.Create(filtered)).SendAsync(Key, Request(), CancellationToken.None)).Refusal);
    }

    [TestMethod]
    public async Task LocalServers_WithoutSchemaSupport_AreAskedAgainWithout()
    {
        var handler = new FakeHttpHandler();
        handler.Respond = request => request.Json.ContainsKey("response_format")
            ? FakeHttpHandler.Json(400, """{"error": "response_format is not supported by this server"}""")
            : FakeHttpHandler.Json(200, """
                {"model": "local-model", "choices": [{"message": {"content": "<think>Easy.</think>{\"translations\": [{\"n\": 1, \"text\": \"Hi\"}]}"}, "finish_reason": "stop"}],
                 "usage": {"prompt_tokens": 10, "completion_tokens": 5}}
                """);
        OpenAICompatibleProvider local = OpenAICompatibleProvider.Local(JsonHttp.Create(handler));
        var connection = new ProviderConnection("http://localhost:1234/v1", null);

        ProviderReply first = await local.SendAsync(connection, Request(), CancellationToken.None);
        await local.SendAsync(connection, Request(), CancellationToken.None);

        Assert.AreEqual(3, handler.Requests.Count, "Once with the schema, then without from then on.");
        Assert.AreEqual("http://localhost:1234/v1/chat/completions", handler.Requests[0].Url);
        Assert.AreEqual(4096, handler.Requests[1].Json["max_tokens"]!.GetValue<int>(), "Local servers take max_tokens.");
        Assert.IsNull(handler.Requests[1].Header("Authorization"), "No key for a local server.");
        Assert.AreEqual("Hi", AnswerReader.Read(first.Text).Texts[1], "Thinking text is skipped when reading.");
    }

    [TestMethod]
    public async Task ALocalServerThatIsntRunning_SaysSo()
    {
        var handler = new FakeHttpHandler { Respond = _ => throw new HttpRequestException("No connection could be made") };

        ProviderException error = await Assert.ThrowsExactlyAsync<ProviderException>(() =>
            OpenAICompatibleProvider.Local(JsonHttp.Create(handler))
                .SendAsync(new ProviderConnection("http://localhost:1234/v1", null), Request(), CancellationToken.None));

        StringAssert.Contains(error.Message, "Is it running, with a model loaded?");
        Assert.IsFalse(error.Retryable);
    }
}
