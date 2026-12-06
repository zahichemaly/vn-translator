using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Vnt.Core;
using Vnt.Translation.Http;

namespace Vnt.Translation.Providers;

/// <summary>
/// The OpenAI Chat Completions API, which OpenAI and local servers (LM Studio, Ollama, llama.cpp, vLLM, koboldcpp)
/// both speak.
/// <list type="bullet">
/// <item>Answers use JSON-schema output (<c>response_format</c>). A server that rejects it is asked again without it,
/// and the prompt's own answer format applies; the answer is read leniently.</item>
/// <item>OpenAI gets <c>max_completion_tokens</c>, which its reasoning models need; local servers get
/// <c>max_tokens</c>.</item>
/// <item>No sampling parameters: OpenAI's reasoning models reject them. Add them in <c>options</c> if wanted.</item>
/// </list>
/// </summary>
public sealed class OpenAICompatibleProvider : ITranslationProvider, IBatchProvider
{
    public const string OpenAIBaseUrl = "https://api.openai.com/v1";
    public const string LmStudioBaseUrl = "http://localhost:1234/v1";

    /// <summary>Parts of OpenAI model IDs that can't translate text.</summary>
    private static readonly string[] NotForText =
        ["embedding", "whisper", "tts", "dall-e", "davinci", "babbage", "moderation", "audio", "realtime", "transcribe", "image", "sora"];

    private readonly HttpClient _http;
    private readonly string? _defaultBaseUrl;
    private volatile bool _schemaRejected;

    private OpenAICompatibleProvider(
        HttpClient http, string id, string displayName, bool isLocal, string? apiKeyVariable, string? defaultBaseUrl, string? suggestedBaseUrl)
    {
        _http = http;
        Id = id;
        DisplayName = displayName;
        IsLocal = isLocal;
        ApiKeyVariable = apiKeyVariable;
        _defaultBaseUrl = defaultBaseUrl;
        SuggestedBaseUrl = suggestedBaseUrl;
    }

    public static OpenAICompatibleProvider OpenAI(HttpClient http) =>
        new(http, "openai", "OpenAI (GPT)", isLocal: false, "OPENAI_API_KEY", OpenAIBaseUrl, null);

    public static OpenAICompatibleProvider Local(HttpClient http) =>
        new(http, "local", "Local model (an OpenAI-compatible server on this machine)", isLocal: true, null, null, LmStudioBaseUrl);

    public string Id { get; }

    public string DisplayName { get; }

    public bool IsLocal { get; }

    public string? ApiKeyVariable { get; }

    public string? SuggestedBaseUrl { get; }

    /// <summary>Local models can take minutes for a long batch on modest hardware.</summary>
    private TimeSpan Timeout => IsLocal ? TimeSpan.FromMinutes(30) : TimeSpan.FromMinutes(10);

    public async Task<IReadOnlyList<ModelChoice>> ListModelsAsync(ProviderConnection connection, CancellationToken cancellationToken)
    {
        HttpAnswer answer = await SendAsync(connection, new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl(connection)}/models"), cancellationToken);
        ThrowIfFailed(answer, "");
        return (answer.Json?["data"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(model => model["id"]?.GetValue<string>() is { } id
                ? new ModelChoice(
                    id,
                    Created: model["created"] is JsonValue created && created.TryGetValue(out long seconds) && seconds > 0
                        ? DateTimeOffset.FromUnixTimeSeconds(seconds)
                        : null,
                    Translates: IsLocal || !NotForText.Any(part => id.Contains(part, StringComparison.OrdinalIgnoreCase)))
                : null)
            .OfType<ModelChoice>()
            .ToList();
    }

    public async Task<ProviderReply> SendAsync(ProviderConnection connection, ProviderRequest request, CancellationToken cancellationToken)
    {
        bool schema = request.OutputSchema is not null && !_schemaRejected;
        HttpAnswer answer = await PostAsync(connection, Body(request, schema), cancellationToken);
        if (schema && answer.Status == HttpStatusCode.BadRequest
            && (answer.ErrorMessage.Contains("response_format", StringComparison.OrdinalIgnoreCase)
                || answer.ErrorMessage.Contains("schema", StringComparison.OrdinalIgnoreCase)))
        {
            // No structured output on this server: the instructions already ask for the JSON format.
            _schemaRejected = true;
            answer = await PostAsync(connection, Body(request, schema: false), cancellationToken);
        }

        ThrowIfFailed(answer, request.Model);
        return Parse(answer.Json as JsonObject);
    }

    /// <summary>A Chat Completions answer: the content, a refusal or content filter, the usage and the model.</summary>
    internal static ProviderReply Parse(JsonObject? completion)
    {
        JsonObject? choice = (completion?["choices"] as JsonArray)?.FirstOrDefault() as JsonObject;
        JsonObject? message = choice?["message"] as JsonObject;
        JsonObject? usage = completion?["usage"] as JsonObject;
        var tokens = new TokenUsage(
            Number(usage?["prompt_tokens"]),
            Number(usage?["completion_tokens"]),
            Number(usage?["prompt_tokens_details"]?["cached_tokens"]));
        string? model = completion?["model"] is JsonValue m && m.TryGetValue(out string? used) ? used : null;

        if (message?["refusal"] is JsonValue refusal && refusal.TryGetValue(out string? reason) && reason.Length > 0)
        {
            return new ProviderReply(null, $"refused ({reason})", tokens, model);
        }

        if (choice?["finish_reason"]?.GetValue<string>() == "content_filter")
        {
            return new ProviderReply(null, "refused (content filter)", tokens, model);
        }

        string? content = message?["content"] is JsonValue text && text.TryGetValue(out string? value) ? value : null;
        return new ProviderReply(content ?? "", null, tokens, model);
    }

    /// <summary>
    /// Submits an OpenAI batch: the requests are uploaded as a JSONL file, then a batch job runs them. Local servers
    /// have no batch API.
    /// </summary>
    public async Task<string> SubmitBatchAsync(
        ProviderConnection connection, IReadOnlyList<(string Id, ProviderRequest Request)> requests, CancellationToken cancellationToken)
    {
        if (IsLocal)
        {
            throw new ProviderException("Local servers have no batch mode. Run 'vnt translate' without --batch.");
        }

        var lines = new System.Text.StringBuilder();
        foreach ((string id, ProviderRequest request) in requests)
        {
            var line = new JsonObject
            {
                ["custom_id"] = id,
                ["method"] = "POST",
                ["url"] = "/v1/chat/completions",
                ["body"] = Body(request, request.OutputSchema is not null && !_schemaRejected),
            };
            lines.Append(line.ToJsonString()).Append('\n');
        }

        // Form-field names are quoted explicitly: some servers reject the unquoted form.
        var purpose = new StringContent("batch");
        purpose.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = "\"purpose\"" };
        var jsonl = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(lines.ToString()));
        jsonl.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = "\"file\"", FileName = "\"vnt-batch.jsonl\"" };
        jsonl.Headers.ContentType = new MediaTypeHeaderValue("application/jsonl");
        var form = new MultipartFormDataContent { purpose, jsonl };
        HttpAnswer file = await SendAsync(connection, new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl(connection)}/files") { Content = form }, cancellationToken);
        ThrowIfFailed(file, "");
        string fileId = file.Json?["id"]?.GetValue<string>() ?? throw new ProviderException("The batch file was uploaded without an ID.");

        HttpAnswer batch = await SendAsync(connection, JsonHttp.Post($"{BaseUrl(connection)}/batches", new JsonObject
        {
            ["input_file_id"] = fileId,
            ["endpoint"] = "/v1/chat/completions",
            ["completion_window"] = "24h",
        }), cancellationToken);
        ThrowIfFailed(batch, "");
        return batch.Json?["id"]?.GetValue<string>() ?? throw new ProviderException("The batch was created without an ID.");
    }

    /// <summary>An OpenAI batch's progress and, once it has ended, its results (output and error files).</summary>
    public async Task<BatchStatus> GetBatchAsync(ProviderConnection connection, string batchId, CancellationToken cancellationToken)
    {
        HttpAnswer answer = await SendAsync(
            connection, new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl(connection)}/batches/{Uri.EscapeDataString(batchId)}"), cancellationToken);
        ThrowIfFailed(answer, "");
        JsonNode? batch = answer.Json;
        string status = batch?["status"]?.GetValue<string>() ?? "";
        int total = (int)Number(batch?["request_counts"]?["total"]);
        int done = (int)(Number(batch?["request_counts"]?["completed"]) + Number(batch?["request_counts"]?["failed"]));
        if (status is not ("completed" or "failed" or "expired" or "cancelled"))
        {
            return new BatchStatus(false, done, total, null, new Dictionary<string, string>());
        }

        var replies = new Dictionary<string, ProviderReply>(StringComparer.Ordinal);
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string fileField in new[] { "output_file_id", "error_file_id" })
        {
            if (batch?[fileField] is not JsonValue fileValue || !fileValue.TryGetValue(out string? fileId) || fileId.Length == 0)
            {
                continue;
            }

            HttpAnswer content = await SendAsync(
                connection, new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl(connection)}/files/{Uri.EscapeDataString(fileId)}/content"), cancellationToken);
            ThrowIfFailed(content, "");
            foreach (string line in content.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (JsonNode.Parse(line) is not JsonObject item || item["custom_id"]?.GetValue<string>() is not { } id)
                {
                    continue;
                }

                if (item["response"]?["status_code"]?.GetValue<int>() == 200 && item["response"]?["body"] is JsonObject body)
                {
                    replies[id] = Parse(body);
                }
                else
                {
                    errors[id] = item["error"]?["message"]?.GetValue<string>()
                        ?? item["response"]?["body"]?["error"]?["message"]?.GetValue<string>()
                        ?? $"failed ({status})";
                }
            }
        }

        return new BatchStatus(true, done, total, replies, errors);
    }

    /// <summary>The Chat Completions request body.</summary>
    internal JsonObject Body(ProviderRequest request, bool schema)
    {
        var body = new JsonObject
        {
            ["model"] = request.Model,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = request.System },
                new JsonObject { ["role"] = "user", ["content"] = request.User }),
            [IsLocal ? "max_tokens" : "max_completion_tokens"] = request.MaxOutputTokens,
        };

        if (schema && request.OutputSchema is not null)
        {
            body["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject
                {
                    ["name"] = "translations",
                    ["strict"] = true,
                    ["schema"] = request.OutputSchema.DeepClone(),
                },
            };
        }

        foreach ((string name, JsonNode? value) in request.Options ?? [])
        {
            body[name] = value?.DeepClone(); // Passed as they are.
        }

        return body;
    }

    private async Task<HttpAnswer> PostAsync(ProviderConnection connection, JsonObject body, CancellationToken cancellationToken) =>
        await SendAsync(connection, JsonHttp.Post($"{BaseUrl(connection)}/chat/completions", body), cancellationToken);

    private async Task<HttpAnswer> SendAsync(ProviderConnection connection, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(connection.ApiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", connection.ApiKey);
        }

        try
        {
            return await JsonHttp.SendAsync(_http, request, Timeout, cancellationToken);
        }
        catch (HttpFailure ex)
        {
            string where = BaseUrl(connection);
            throw IsLocal && !ex.Message.StartsWith("no answer", StringComparison.Ordinal)
                ? new ProviderException($"The server at {where} couldn't be reached ({ex.Message}). Is it running, with a model loaded?", innerException: ex)
                : new ProviderException($"{where} couldn't be reached ({ex.Message}).", ex.Retryable, innerException: ex);
        }
    }

    private string BaseUrl(ProviderConnection connection) =>
        (connection.BaseUrl ?? _defaultBaseUrl ?? throw new ProviderException(
            "The local server's address isn't set. Choose the model again with 'vnt config model'.")).TrimEnd('/');

    private void ThrowIfFailed(HttpAnswer answer, string model)
    {
        if (answer.Ok)
        {
            return;
        }

        int status = (int)answer.Status;
        throw status switch
        {
            401 when IsLocal => new ProviderException(
                $"The server wants an API key ({answer.ErrorMessage}). Name the environment variable that holds it as \"apiKeyEnv\" in the \"translation\" section of project.json."),
            401 => new ProviderException(
                $"The API key was rejected ({answer.ErrorMessage}).",
                new VntFix(VntFixAction.SetApiKey, $"Save a valid one with 'vnt config api-key {Id}'.") { Value = Id }),
            404 when model.Length > 0 => new ProviderException(
                $"The model {model} isn't available ({answer.ErrorMessage}).",
                new VntFix(VntFixAction.ChooseModel, "Choose another with 'vnt config model'.")),
            429 or 500 or 502 or 503 or 504 => new ProviderException(answer.ErrorMessage, retryable: true, answer.RetryAfter),
            _ => new ProviderException(answer.ErrorMessage),
        };
    }

    private static long Number(JsonNode? node) => node is JsonValue value && value.TryGetValue(out long number) ? number : 0;
}
