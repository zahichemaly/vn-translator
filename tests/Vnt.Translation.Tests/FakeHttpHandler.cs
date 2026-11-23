using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Vnt.Testing;

/// <summary>A request the fake handler received.</summary>
internal sealed record RecordedRequest(HttpMethod Method, string Url, string? Body, IReadOnlyDictionary<string, string> Headers)
{
    public JsonObject Json => JsonNode.Parse(Body ?? "{}")!.AsObject();

    public string? Header(string name) => Headers.GetValueOrDefault(name.ToLowerInvariant());
}

/// <summary>
/// Answers HTTP requests in tests, with no network: every request is recorded, and <see cref="Respond"/> decides
/// the answer. Also compiled into Vnt.Cli.Tests.
/// </summary>
internal sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly List<RecordedRequest> _requests = [];

    public Func<RecordedRequest, HttpResponseMessage> Respond { get; set; } = _ => Json(404, "{\"error\": \"not found\"}");

    public IReadOnlyList<RecordedRequest> Requests
    {
        get
        {
            lock (_requests)
            {
                return _requests.ToList();
            }
        }
    }

    public static HttpResponseMessage Json(int status, string json, TimeSpan? retryAfter = null)
    {
        var response = new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        if (retryAfter is { } wait)
        {
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(wait);
        }

        return response;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var headers = request.Headers.ToDictionary(h => h.Key.ToLowerInvariant(), h => string.Join(",", h.Value));
        var recorded = new RecordedRequest(request.Method, request.RequestUri!.ToString(), body, headers);
        lock (_requests)
        {
            _requests.Add(recorded);
        }

        return Respond(recorded);
    }
}
