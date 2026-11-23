using System.Text.Json.Nodes;

namespace Vnt.Core.Projects;

/// <summary>
/// The <c>translation</c> section of project.json: which AI model fills empty translations and how. Written by
/// <c>vnt config model</c> and editable by hand. API keys are never stored here.
/// </summary>
public sealed record TranslationSettings
{
    /// <summary>The provider ID: <c>anthropic</c>, <c>openai</c> or <c>local</c> (an OpenAI-compatible server).</summary>
    public string? Provider { get; init; }

    /// <summary>The server's address, for local servers, e.g. <c>http://localhost:1234/v1</c>.</summary>
    public string? BaseUrl { get; init; }

    /// <summary>The model ID from the provider's list.</summary>
    public string? Model { get; init; }

    /// <summary>What the provider's model list reported when the model was chosen.</summary>
    public ModelInfo? ModelInfo { get; init; }

    /// <summary>Per million tokens, copied from vnt's price table or added by hand. Null when unknown.</summary>
    public ModelPrices? Prices { get; init; }

    /// <summary>Extra request parameters, passed to the provider as they are (for example <c>effort</c>).</summary>
    public JsonObject? Options { get; init; }

    /// <summary>
    /// How answers are requested: <c>auto</c> (the default) uses the provider's JSON-schema mode when it has one,
    /// <c>schema</c> or <c>json</c> force one of them.
    /// </summary>
    public string? StructuredOutput { get; init; }

    /// <summary>
    /// The quotation marks vnt puts around lines that are one 「…」 or 『…』 quotation, so the model never writes them:
    /// <c>straight</c> ("…", the default), <c>curly</c> (“…”, for fonts that have them) or <c>off</c> (the model writes
    /// its own).
    /// </summary>
    public string? Quotes { get; init; }

    /// <summary>For local servers that want a key: the environment variable that holds it.</summary>
    public string? ApiKeyEnv { get; init; }

    /// <summary>Lines per request. Default 60; smaller for models with small context windows.</summary>
    public int? BatchLines { get; init; }

    /// <summary>Earlier lines sent with each request for continuity. Default 8.</summary>
    public int? ContextLines { get; init; }

    /// <summary>Requests sent at once. Default 4 for cloud providers and 1 for local servers.</summary>
    public int? Concurrency { get; init; }

    /// <summary>Stop a run before its cost goes over this many dollars.</summary>
    public decimal? MaxCost { get; init; }
}

/// <summary>A model's limits and capabilities as its provider reported them.</summary>
public sealed record ModelInfo
{
    public string? DisplayName { get; init; }

    /// <summary>The context window in tokens. For a local model, the size entered when it was chosen.</summary>
    public int? ContextTokens { get; init; }

    public int? MaxOutputTokens { get; init; }

    /// <summary>Provider-specific capabilities, such as structured output or effort levels.</summary>
    public JsonObject? Capabilities { get; init; }

    /// <summary>When the information was fetched, as <c>yyyy-MM-dd</c>.</summary>
    public string? Checked { get; init; }
}

/// <summary>Prices in dollars per million tokens.</summary>
/// <param name="CacheRead">Input tokens read from the provider's prompt cache, when it charges them differently.</param>
/// <param name="Source">Where the prices come from, e.g. "vnt price table, 2026-11-23".</param>
public sealed record ModelPrices(decimal Input, decimal Output, decimal? CacheRead = null, string? Source = null);
