using System.Text.Json.Nodes;
using Vnt.Core;

namespace Vnt.Translation;

/// <summary>An AI provider: Anthropic, OpenAI, or a local OpenAI-compatible server.</summary>
public interface ITranslationProvider
{
    /// <summary>Stored in project.json: <c>anthropic</c>, <c>openai</c> or <c>local</c>.</summary>
    string Id { get; }

    /// <summary>Shown when choosing, e.g. "Anthropic (Claude)".</summary>
    string DisplayName { get; }

    /// <summary>A server on this machine: no key needed, nothing leaves the machine, one request at a time.</summary>
    bool IsLocal { get; }

    /// <summary>The environment variable that holds the API key, e.g. <c>ANTHROPIC_API_KEY</c>; null when none is needed.</summary>
    string? ApiKeyVariable { get; }

    /// <summary>The server address to suggest, for local servers.</summary>
    string? SuggestedBaseUrl { get; }

    /// <summary>The provider's own list of models.</summary>
    Task<IReadOnlyList<ModelChoice>> ListModelsAsync(ProviderConnection connection, CancellationToken cancellationToken);

    /// <summary>Sends one request. Throws <see cref="ProviderException"/> for errors that may be retried.</summary>
    Task<ProviderReply> SendAsync(ProviderConnection connection, ProviderRequest request, CancellationToken cancellationToken);
}

/// <summary>Where and how to reach the provider.</summary>
public sealed record ProviderConnection(string? BaseUrl, string? ApiKey);

/// <summary>A model from the provider's list.</summary>
/// <param name="Translates">False for models that can't translate (embeddings, speech, images); hidden unless asked for.</param>
public sealed record ModelChoice(
    string Id,
    string? DisplayName = null,
    DateTimeOffset? Created = null,
    int? ContextTokens = null,
    int? MaxOutputTokens = null,
    JsonObject? Capabilities = null,
    bool Translates = true);

/// <summary>One request: fixed instructions as the system prompt, one batch as the user message.</summary>
/// <param name="OutputSchema">The JSON schema the answer must follow, for providers with structured output.</param>
public sealed record ProviderRequest(
    string Model, string System, string User, int MaxOutputTokens, JsonObject? Options, JsonObject? OutputSchema);

/// <summary>The provider's answer: text, or a refusal.</summary>
/// <param name="Refusal">Why the model declined, when it did; then <paramref name="Text"/> is null.</param>
/// <param name="ModelUsed">The model that answered, when the provider says (it may differ after a fallback).</param>
public sealed record ProviderReply(string? Text, string? Refusal, TokenUsage Usage, string? ModelUsed = null);

/// <summary>Tokens a request used, as the provider reported them.</summary>
public sealed record TokenUsage(long InputTokens = 0, long OutputTokens = 0, long CacheReadTokens = 0, long CacheWriteTokens = 0)
{
    public static TokenUsage None { get; } = new();

    public TokenUsage Add(TokenUsage other) => new(
        InputTokens + other.InputTokens,
        OutputTokens + other.OutputTokens,
        CacheReadTokens + other.CacheReadTokens,
        CacheWriteTokens + other.CacheWriteTokens);
}

/// <summary>A provider error. <see cref="Retryable"/> errors (rate limits, overload) are retried after a delay.</summary>
public sealed class ProviderException : Exception
{
    public ProviderException(string message, bool retryable = false, TimeSpan? retryAfter = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Retryable = retryable;
        RetryAfter = retryAfter;
    }

    public ProviderException()
    {
    }

    public ProviderException(string message)
        : base(message)
    {
    }

    public ProviderException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public bool Retryable { get; }

    /// <summary>How long the provider asked to wait, when it said.</summary>
    public TimeSpan? RetryAfter { get; }
}

/// <summary>The providers this build of vnt offers.</summary>
public sealed class ProviderRegistry
{
    public ProviderRegistry(IReadOnlyList<ITranslationProvider> providers)
    {
        Providers = providers;
    }

    public IReadOnlyList<ITranslationProvider> Providers { get; }

    /// <summary>
    /// Anthropic, OpenAI and local servers. Their request code isn't built yet, so they're listed but report that
    /// they aren't supported.
    /// </summary>
    public static ProviderRegistry CreateDefault() => new(
    [
        new UnsupportedProvider("anthropic", "Anthropic (Claude)", isLocal: false, "ANTHROPIC_API_KEY", null),
        new UnsupportedProvider("openai", "OpenAI (GPT)", isLocal: false, "OPENAI_API_KEY", null),
        new UnsupportedProvider("local", "Local model (an OpenAI-compatible server on this machine)", isLocal: true, null, "http://localhost:1234/v1"),
    ]);

    public ITranslationProvider? Find(string id) =>
        Providers.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    public ITranslationProvider Get(string id) => Find(id) ?? throw new VntException(
        $"Unknown AI provider '{id}'. Choose one of: {string.Join(", ", Providers.Select(p => p.Id))}.");
}

/// <summary>A provider whose request code isn't part of this build yet.</summary>
internal sealed class UnsupportedProvider(string id, string displayName, bool isLocal, string? apiKeyVariable, string? suggestedBaseUrl)
    : ITranslationProvider
{
    public string Id => id;

    public string DisplayName => displayName;

    public bool IsLocal => isLocal;

    public string? ApiKeyVariable => apiKeyVariable;

    public string? SuggestedBaseUrl => suggestedBaseUrl;

    public Task<IReadOnlyList<ModelChoice>> ListModelsAsync(ProviderConnection connection, CancellationToken cancellationToken) =>
        throw NotSupported();

    public Task<ProviderReply> SendAsync(ProviderConnection connection, ProviderRequest request, CancellationToken cancellationToken) =>
        throw NotSupported();

    private VntException NotSupported() =>
        new($"Translating with {DisplayName} isn't supported by this version of vnt yet.");
}
