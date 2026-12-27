using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Vnt.Core.Text;
using Vnt.Translation;

namespace Vnt.Testing;

/// <summary>A line of a request, as the fake provider read it from the user message.</summary>
internal sealed record FakeLine(int N, string Source, string? Speaker);

/// <summary>
/// An AI provider for tests, with no network. By default it answers every line with "EN …" plus the line's
/// placeholders, in the requested JSON format. Tests can change answers, add errors, and read every request.
/// Also compiled into Vnt.Cli.Tests.
/// </summary>
internal sealed class FakeTranslationProvider : ITranslationProvider, IBatchProvider
{
    private readonly object _gate = new();
    private readonly Dictionary<string, List<(string Id, ProviderRequest Request)>> _batches = new(StringComparer.Ordinal);

    /// <summary>Whether submitted batches have finished.</summary>
    public bool BatchesEnded { get; set; }

    /// <summary>The requests of every batch submitted, by batch ID.</summary>
    public IReadOnlyDictionary<string, List<(string Id, ProviderRequest Request)>> Batches => _batches;

    public Task<string> SubmitBatchAsync(
        ProviderConnection connection, IReadOnlyList<(string Id, ProviderRequest Request)> requests, CancellationToken cancellationToken)
    {
        string id = $"batch_{_batches.Count + 1}";
        _batches[id] = requests.ToList();
        return Task.FromResult(id);
    }

    /// <summary>Batch requests that end without an answer, and why, by request ID ("r1", "r2", …).</summary>
    public Dictionary<string, string> BatchErrors { get; } = new(StringComparer.Ordinal);

    public Task<BatchStatus> GetBatchAsync(ProviderConnection connection, string batchId, CancellationToken cancellationToken)
    {
        List<(string Id, ProviderRequest Request)> requests = _batches[batchId];
        Dictionary<string, ProviderReply>? replies = BatchesEnded
            ? requests.Where(r => !BatchErrors.ContainsKey(r.Id)).ToDictionary(r => r.Id, r => Reply(ReadLines(r.Request.User).Select(l => (l.N, English(l)))))
            : null;
        return Task.FromResult(new BatchStatus(
            BatchesEnded, BatchesEnded ? requests.Count : 0, requests.Count, replies, BatchesEnded ? BatchErrors : new Dictionary<string, string>()));
    }

    public string Id { get; init; } = "fake";

    public string DisplayName { get; init; } = "Fake AI (tests)";

    public bool IsLocal { get; init; }

    public string? ApiKeyVariable { get; init; } = "FAKE_API_KEY";

    public string? SuggestedBaseUrl { get; init; }

    /// <summary>The provider's model list.</summary>
    public List<ModelChoice> Models { get; init; } =
    [
        new("fake-small", "Fake Small", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), 4000, 2000),
        new("claude-opus-5-5", "Claude Opus 5.5", new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero), 1_000_000, 128_000),
        new("text-embedding", Translates: false),
    ];

    /// <summary>Every request sent, in order.</summary>
    public List<ProviderRequest> Requests { get; } = [];

    /// <summary>The API keys requests came with.</summary>
    public List<string?> Keys { get; } = [];

    /// <summary>Errors thrown by the next requests, one per request.</summary>
    public Queue<Exception> Errors { get; } = new();

    /// <summary>Replaces the answer for a request; return null for the default answer.</summary>
    public Func<IReadOnlyList<FakeLine>, ProviderRequest, ProviderReply?>? Answer { get; set; }

    public int RequestCount
    {
        get
        {
            lock (_gate)
            {
                return Requests.Count;
            }
        }
    }

    public Task<IReadOnlyList<ModelChoice>> ListModelsAsync(ProviderConnection connection, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ModelChoice>>(Models);

    public Task<ProviderReply> SendAsync(ProviderConnection connection, ProviderRequest request, CancellationToken cancellationToken)
    {
        Exception? error;
        lock (_gate)
        {
            Requests.Add(request);
            Keys.Add(connection.ApiKey);
            Errors.TryDequeue(out error);
        }

        if (error is not null)
        {
            throw error;
        }

        IReadOnlyList<FakeLine> lines = ReadLines(request.User);
        ProviderReply reply = Answer?.Invoke(lines, request) ?? Reply(lines.Select(l => (l.N, English(l))));
        return Task.FromResult(reply);
    }

    /// <summary>The default English: "EN", the source's length, and its placeholders, so the checks pass.</summary>
    public static string English(FakeLine line) =>
        line.Speaker is "names" ? $"Name{line.N}" : $"EN{line.Source.Length} " + string.Concat(Placeholders.Find(line.Source));

    /// <summary>An answer in vnt's JSON format.</summary>
    public static ProviderReply Reply(IEnumerable<(int N, string Text)> translations)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("translations");
            foreach ((int n, string text) in translations)
            {
                writer.WriteStartObject();
                writer.WriteNumber("n", n);
                writer.WriteString("text", text);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return new ProviderReply(Encoding.UTF8.GetString(buffer.ToArray()), null, new TokenUsage(1000, 200));
    }

    /// <summary>The numbered lines (or names, with speaker "names") in a user message.</summary>
    public static IReadOnlyList<FakeLine> ReadLines(string user)
    {
        bool names = user.Contains("Translate these names:", StringComparison.Ordinal);
        string marker = names ? "Translate these names:\n" : "Translate these lines:\n";
        int start = user.LastIndexOf(marker, StringComparison.Ordinal);
        if (start < 0)
        {
            return [];
        }

        using JsonDocument document = JsonDocument.Parse(user[(start + marker.Length)..]);
        return document.RootElement.EnumerateArray()
            .Select(item => new FakeLine(
                item.GetProperty("n").GetInt32(),
                item.GetProperty(names ? "name" : "source").GetString()!,
                names ? "names" : item.TryGetProperty("speaker", out JsonElement speaker) ? speaker.GetString() : null))
            .ToList();
    }
}
