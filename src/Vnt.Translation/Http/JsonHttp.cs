using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnt.Translation.Http;

/// <summary>The HTTP client vnt uses for AI providers and VNDB, and small helpers for JSON requests.</summary>
public static class JsonHttp
{
    /// <summary>Sent with every request; names the program only, never the user.</summary>
    public const string UserAgent = "vnt (visual novel translator)";

    private static readonly Lazy<HttpClient> SharedClient = new(() => Create(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        AutomaticDecompression = DecompressionMethods.All,
    }));

    /// <summary>One client for the whole run. Timeouts are set per request.</summary>
    public static HttpClient Shared => SharedClient.Value;

    /// <summary>A client over a handler, for tests that answer requests themselves.</summary>
    public static HttpClient Create(HttpMessageHandler handler)
    {
        var client = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        return client;
    }

    /// <summary>A request with a JSON body.</summary>
    public static HttpRequestMessage Post(string url, JsonNode body) =>
        new(HttpMethod.Post, url) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

    /// <summary>
    /// Sends a request and returns the status and the body read as JSON (null when the body isn't JSON). Network
    /// failures and timeouts become <see cref="HttpFailure"/>.
    /// </summary>
    public static async Task<HttpAnswer> SendAsync(
        HttpClient client, HttpRequestMessage request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timer.CancelAfter(timeout);
        try
        {
            using HttpResponseMessage response = await client.SendAsync(request, timer.Token);
            string text = await response.Content.ReadAsStringAsync(timer.Token);
            JsonNode? json = null;
            try
            {
                json = text.Length > 0 ? JsonNode.Parse(text) : null;
            }
            catch (JsonException)
            {
                // Not JSON: an HTML error page, or JSONL results. The text is still returned.
            }

            return new HttpAnswer(response.StatusCode, json, text, RetryAfter(response.Headers));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpFailure($"no answer within {timeout.TotalSeconds:0} seconds", retryable: true);
        }
        catch (HttpRequestException ex)
        {
            throw new HttpFailure(ex.Message, retryable: ex.StatusCode is null, ex);
        }
    }

    private static TimeSpan? RetryAfter(HttpResponseHeaders headers)
    {
        if (headers.RetryAfter?.Delta is { } delta)
        {
            return delta;
        }

        return headers.RetryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : null;
    }
}

/// <summary>A response: its status, its body as JSON when it was JSON, and the raw text.</summary>
public sealed record HttpAnswer(HttpStatusCode Status, JsonNode? Json, string Text, TimeSpan? RetryAfter)
{
    public bool Ok => (int)Status is >= 200 and < 300;

    /// <summary>The error message in the body, in the shapes Anthropic, OpenAI and VNDB use, or the start of the text.</summary>
    public string ErrorMessage
    {
        get
        {
            string? message = Json?["error"] switch
            {
                JsonObject error => error["message"]?.GetValue<string>(),
                JsonValue value when value.TryGetValue(out string? text) => text,
                _ => null,
            };
            message ??= Json is null && Text.Length > 0 ? Text.Trim() : null;
            if (message is { Length: > 300 })
            {
                message = message[..300] + "…";
            }

            return $"HTTP {(int)Status}" + (string.IsNullOrWhiteSpace(message) ? "" : $": {message}");
        }
    }
}

/// <summary>The request didn't get an answer: no connection, a timeout.</summary>
public sealed class HttpFailure : Exception
{
    public HttpFailure(string message, bool retryable, Exception? innerException = null)
        : base(message, innerException)
    {
        Retryable = retryable;
    }

    public HttpFailure()
    {
    }

    public HttpFailure(string message)
        : base(message)
    {
    }

    public HttpFailure(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public bool Retryable { get; }
}
