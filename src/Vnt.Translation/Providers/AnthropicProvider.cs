using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Vnt.Core;
using Vnt.Translation.Http;

namespace Vnt.Translation.Providers;

/// <summary>
/// Claude models through Anthropic's Messages API (<c>anthropic-version: 2026-10-21</c>).
/// <list type="bullet">
/// <item>The instructions are sent as a system block with a cache breakpoint, so every request after the first
/// reads them from Anthropic's prompt cache.</item>
/// <item>Answers use JSON-schema structured output (<c>output_config.format</c>) when the model supports it, and
/// <c>output_config.effort</c> when the project sets an effort.</item>
/// <item>A refused request is retried on another model by Anthropic (<c>fallbacks: "default"</c>), unless the
/// project turns it off or the model rejects it.</item>
/// <item>No <c>temperature</c> or other sampling parameters: current models reject them.</item>
/// </list>
/// </summary>
public sealed class AnthropicProvider : ITranslationProvider, IBatchProvider
{
    public const string DefaultBaseUrl = "https://api.anthropic.com";
    public const string ApiVersion = "2026-10-21";
    public const string FallbackBeta = "server-side-fallback-2026-07-01";

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private volatile bool _fallbacksRejected;

    public AnthropicProvider(HttpClient http, string baseUrl = DefaultBaseUrl)
    {
        _http = http;
        _baseUrl = baseUrl.TrimEnd('/');
    }

    public string Id => "anthropic";

    public string DisplayName => "Anthropic (Claude)";

    public bool IsLocal => false;

    public string? ApiKeyVariable => "ANTHROPIC_API_KEY";

    public string? SuggestedBaseUrl => null;

    public async Task<IReadOnlyList<ModelChoice>> ListModelsAsync(ProviderConnection connection, CancellationToken cancellationToken)
    {
        var models = new List<ModelChoice>();
        string? after = null;
        for (int page = 0; page < 10; page++)
        {
            string url = $"{BaseUrl(connection)}/v1/models?limit=1000" + (after is null ? "" : "&after_id=" + Uri.EscapeDataString(after));
            HttpAnswer answer = await SendAsync(connection, new HttpRequestMessage(HttpMethod.Get, url), cancellationToken);
            foreach (JsonObject model in (answer.Json?["data"] as JsonArray ?? []).OfType<JsonObject>())
            {
                if (Text(model, "lifecycle") == "retired" || Text(model, "id") is not { } id)
                {
                    continue;
                }

                models.Add(new ModelChoice(
                    id,
                    Text(model, "display_name"),
                    DateTimeOffset.TryParse(Text(model, "created_at"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset created) ? created : null,
                    Number(model["max_input_tokens"]),
                    Number(model["max_tokens"]),
                    Capabilities(model["capabilities"] as JsonObject)));
            }

            if (answer.Json?["has_more"]?.GetValue<bool>() != true || Text(answer.Json as JsonObject, "last_id") is not { } last)
            {
                break;
            }

            after = last;
        }

        return models;
    }

    public async Task<ProviderReply> SendAsync(ProviderConnection connection, ProviderRequest request, CancellationToken cancellationToken)
    {
        bool fallbacks = !_fallbacksRejected && request.Options?["fallbacks"]?.GetValueKind() is not System.Text.Json.JsonValueKind.False;
        HttpAnswer answer = await PostAsync(connection, "/v1/messages", Body(request, fallbacks), fallbacks, cancellationToken);
        if (fallbacks && answer.Status == HttpStatusCode.BadRequest && answer.ErrorMessage.Contains("fallback", StringComparison.OrdinalIgnoreCase))
        {
            // This model (or account) doesn't take server-side fallbacks: ask without them from now on.
            _fallbacksRejected = true;
            answer = await PostAsync(connection, "/v1/messages", Body(request, fallbacks: false), false, cancellationToken);
        }

        ThrowIfFailed(answer, request.Model);
        return Parse(answer.Json as JsonObject ?? throw new ProviderException("The answer wasn't a message."));
    }

    /// <summary>A Messages API answer: its text blocks (not thinking), a refusal, the usage and the model.</summary>
    internal static ProviderReply Parse(JsonObject message)
    {
        var text = new StringBuilder();
        foreach (JsonObject block in (message["content"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (Text(block, "type") == "text")
            {
                text.Append(Text(block, "text"));
            }
        }

        JsonObject? usage = message["usage"] as JsonObject;
        long cacheRead = Number(usage?["cache_read_input_tokens"]) ?? 0;
        long cacheWrite = Number(usage?["cache_creation_input_tokens"]) ?? 0;
        var tokens = new TokenUsage(
            (Number(usage?["input_tokens"]) ?? 0) + cacheRead + cacheWrite,
            Number(usage?["output_tokens"]) ?? 0,
            cacheRead,
            cacheWrite);

        string? refusal = Text(message, "stop_reason") == "refusal"
            ? $"refused ({Text(message["stop_details"] as JsonObject, "category") ?? "policy"})"
            : null;
        return new ProviderReply(refusal is null ? text.ToString() : null, refusal, tokens, Text(message, "model"));
    }

    /// <summary>Submits a Message Batch. Server-side fallbacks aren't available for batches.</summary>
    public async Task<string> SubmitBatchAsync(
        ProviderConnection connection, IReadOnlyList<(string Id, ProviderRequest Request)> requests, CancellationToken cancellationToken)
    {
        var list = new JsonArray(requests
            .Select(r => (JsonNode)new JsonObject { ["custom_id"] = r.Id, ["params"] = Body(r.Request, fallbacks: false) })
            .ToArray());
        HttpAnswer answer = await PostAsync(connection, "/v1/messages/batches", new JsonObject { ["requests"] = list }, false, cancellationToken);
        ThrowIfFailed(answer, requests.Count > 0 ? requests[0].Request.Model : "");
        return Text(answer.Json as JsonObject, "id") ?? throw new ProviderException("The batch was created without an ID.");
    }

    /// <summary>A Message Batch's progress and, once it has ended, its results (a JSONL file).</summary>
    public async Task<BatchStatus> GetBatchAsync(ProviderConnection connection, string batchId, CancellationToken cancellationToken)
    {
        HttpAnswer answer = await SendAsync(
            connection, new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl(connection)}/v1/messages/batches/{Uri.EscapeDataString(batchId)}"), cancellationToken);
        ThrowIfFailed(answer, "");
        JsonObject batch = answer.Json as JsonObject ?? throw new ProviderException("The batch's status wasn't readable.");
        JsonObject? counts = batch["request_counts"] as JsonObject;
        int processing = Number(counts?["processing"]) ?? 0;
        int finished = new[] { "succeeded", "errored", "canceled", "expired" }.Sum(c => Number(counts?[c]) ?? 0);
        if (Text(batch, "processing_status") != "ended" || Text(batch, "results_url") is not { } resultsUrl)
        {
            return new BatchStatus(false, finished, finished + processing, null, new Dictionary<string, string>());
        }

        HttpAnswer results = await SendAsync(connection, new HttpRequestMessage(HttpMethod.Get, resultsUrl), cancellationToken);
        ThrowIfFailed(results, "");
        var replies = new Dictionary<string, ProviderReply>(StringComparer.Ordinal);
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in results.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (JsonNode.Parse(line) is not JsonObject item || Text(item, "custom_id") is not { } id)
            {
                continue;
            }

            JsonObject? result = item["result"] as JsonObject;
            if (Text(result, "type") == "succeeded" && result?["message"] is JsonObject message)
            {
                replies[id] = Parse(message);
            }
            else
            {
                errors[id] = Text(result?["error"]?["error"] as JsonObject, "message") ?? Text(result, "type") ?? "no result";
            }
        }

        return new BatchStatus(true, finished, finished + processing, replies, errors);
    }

    /// <summary>The input tokens of a request, from Anthropic's free token-counting endpoint.</summary>
    public async Task<long?> CountTokensAsync(ProviderConnection connection, ProviderRequest request, CancellationToken cancellationToken)
    {
        JsonObject body = Body(request, fallbacks: false);
        body.Remove("max_tokens");
        HttpAnswer answer = await PostAsync(connection, "/v1/messages/count_tokens", body, false, cancellationToken);
        ThrowIfFailed(answer, request.Model);
        return Number(answer.Json?["input_tokens"]);
    }

    /// <summary>The Messages API request body.</summary>
    internal static JsonObject Body(ProviderRequest request, bool fallbacks)
    {
        var body = new JsonObject
        {
            ["model"] = request.Model,
            ["max_tokens"] = request.MaxOutputTokens,
            ["system"] = new JsonArray(new JsonObject
            {
                ["type"] = "text",
                ["text"] = request.System,
                ["cache_control"] = new JsonObject { ["type"] = "ephemeral" },
            }),
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = request.User }),
        };

        var outputConfig = new JsonObject();
        if (request.OutputSchema is not null)
        {
            outputConfig["format"] = new JsonObject { ["type"] = "json_schema", ["schema"] = request.OutputSchema.DeepClone() };
        }

        foreach ((string name, JsonNode? value) in request.Options ?? [])
        {
            switch (name)
            {
                case "fallbacks":
                    break; // vnt's own switch, handled below.
                case "effort":
                    outputConfig["effort"] = value?.DeepClone();
                    break;
                default:
                    body[name] = value?.DeepClone(); // Passed as they are; new parameters need no vnt update.
                    break;
            }
        }

        if (outputConfig.Count > 0)
        {
            body["output_config"] = outputConfig;
        }

        if (fallbacks)
        {
            body["fallbacks"] = "default";
        }

        return body;
    }

    private async Task<HttpAnswer> PostAsync(
        ProviderConnection connection, string path, JsonObject body, bool fallbacks, CancellationToken cancellationToken)
    {
        HttpRequestMessage request = JsonHttp.Post(BaseUrl(connection) + path, body);
        if (fallbacks)
        {
            request.Headers.Add("anthropic-beta", FallbackBeta);
        }

        return await SendAsync(connection, request, cancellationToken);
    }

    private async Task<HttpAnswer> SendAsync(ProviderConnection connection, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Add("x-api-key", connection.ApiKey ?? "");
        request.Headers.Add("anthropic-version", ApiVersion);
        try
        {
            return await JsonHttp.SendAsync(_http, request, Timeout, cancellationToken);
        }
        catch (HttpFailure ex)
        {
            throw new ProviderException($"Anthropic couldn't be reached ({ex.Message}).", ex.Retryable, innerException: ex);
        }
    }

    private string BaseUrl(ProviderConnection connection) => (connection.BaseUrl ?? _baseUrl).TrimEnd('/');

    /// <summary>Turns an error answer into a <see cref="ProviderException"/> that says what to do.</summary>
    internal static void ThrowIfFailed(HttpAnswer answer, string model)
    {
        if (answer.Ok)
        {
            return;
        }

        int status = (int)answer.Status;
        throw status switch
        {
            401 => new ProviderException(
                $"The API key was rejected ({answer.ErrorMessage}).",
                new VntFix(VntFixAction.SetApiKey, "Save a valid one with 'vnt config api-key anthropic'.") { Value = "anthropic" }),
            404 => new ProviderException(
                $"The model {model} isn't available ({answer.ErrorMessage}). It may have been retired.",
                new VntFix(VntFixAction.ChooseModel, "Choose another with 'vnt config model'.")),
            429 when answer.RetryAfter is null => new ProviderException(
                $"Anthropic refused more requests without saying when to retry ({answer.ErrorMessage}). A monthly spend limit may have been reached."),
            429 or 500 or 502 or 503 or 504 or 529 => new ProviderException(answer.ErrorMessage, retryable: true, answer.RetryAfter),
            _ => new ProviderException(answer.ErrorMessage),
        };
    }

    /// <summary>What vnt keeps of a model's capabilities: structured output, effort levels and batches.</summary>
    private static JsonObject? Capabilities(JsonObject? capabilities)
    {
        if (capabilities is null)
        {
            return null;
        }

        var summary = new JsonObject();
        if (capabilities["structured_outputs"]?["supported"] is JsonValue structured)
        {
            summary["structuredOutputs"] = structured.GetValue<bool>();
        }

        if (capabilities["effort"] is JsonObject effort && effort["supported"]?.GetValue<bool>() == true)
        {
            summary["effort"] = new JsonArray(
                new[] { "low", "medium", "high", "xhigh", "max" }
                    .Where(level => effort[level]?["supported"]?.GetValue<bool>() == true)
                    .Select(level => (JsonNode)JsonValue.Create(level))
                    .ToArray());
        }

        if (capabilities["batch"]?["supported"] is JsonValue batch)
        {
            summary["batch"] = batch.GetValue<bool>();
        }

        return summary;
    }

    private static string? Text(JsonObject? item, string name) =>
        item?[name] is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private static int? Number(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue(out long number) ? (int)Math.Min(number, int.MaxValue) : null;
}
