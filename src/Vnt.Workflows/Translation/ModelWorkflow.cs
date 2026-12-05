using System.Globalization;
using Vnt.Core;
using Vnt.Core.Projects;
using Vnt.Translation;

namespace Vnt.Workflows.Translation;

/// <summary>A provider's models, as offered for choosing.</summary>
/// <param name="Translating">The models that can translate, newest first; every model when none says it can.</param>
/// <param name="All">Every model, newest first, embedding models and the like included.</param>
public sealed record ModelMenu(IReadOnlyList<ModelChoice> Translating, IReadOnlyList<ModelChoice> All)
{
    /// <summary>Some models are left out of <see cref="Translating"/>.</summary>
    public bool HasHidden => Translating.Count < All.Count;
}

/// <summary>A model typed by the user, checked against the provider's list.</summary>
/// <param name="Choice">The listed model, or the ID as typed when the list doesn't have it or couldn't be read.</param>
/// <param name="Warning">Why the model couldn't be confirmed, when it couldn't.</param>
public sealed record ModelCheck(ModelChoice Choice, string? Warning);

/// <summary><c>vnt config model</c>: the provider, its server for local models, and a model from its list.</summary>
public static class ModelWorkflow
{
    /// <summary>The context size offered for a local model whose server doesn't say.</summary>
    public const int DefaultLocalContextTokens = 8192;

    /// <summary>The server address offered for a local provider.</summary>
    public static string SuggestedBaseUrl(Project project, ITranslationProvider provider) =>
        project.Config.Translation?.BaseUrl ?? provider.SuggestedBaseUrl ?? "http://localhost:1234/v1";

    /// <summary>The provider's models. Local servers need their address; online providers need a key.</summary>
    public static Task<IReadOnlyList<ModelChoice>> ListModelsAsync(
        ITranslationProvider provider, string? baseUrl, ApiKey? key, CancellationToken cancellationToken) =>
        provider.ListModelsAsync(new ProviderConnection(baseUrl, key?.Value), cancellationToken);

    /// <summary>Sorts models newest first, and sets aside the ones that can't translate.</summary>
    public static ModelMenu Menu(IReadOnlyList<ModelChoice> models)
    {
        List<ModelChoice> sorted = models
            .OrderByDescending(m => m.Created ?? DateTimeOffset.MinValue)
            .ThenBy(m => m.Id, StringComparer.Ordinal)
            .ToList();
        List<ModelChoice> translating = sorted.Where(m => m.Translates).ToList();
        return new ModelMenu(translating.Count > 0 ? translating : sorted, sorted);
    }

    /// <summary>
    /// Checks a typed model against the provider's list, when the list can be read: local servers always, online
    /// providers with a key.
    /// </summary>
    public static async Task<ModelCheck> CheckAsync(
        VntServices services, Project project, ITranslationProvider provider, string? baseUrl, string modelId,
        CancellationToken cancellationToken)
    {
        ApiKey? key = ApiKeyWorkflow.Find(services, provider, project.Config.Translation);
        var typed = new ModelChoice(modelId);
        if (provider.ApiKeyVariable is not null && key is null)
        {
            return new ModelCheck(typed, null);
        }

        try
        {
            IReadOnlyList<ModelChoice> models = await ListModelsAsync(provider, baseUrl, key, cancellationToken);
            ModelChoice? listed = models.FirstOrDefault(m => string.Equals(m.Id, modelId, StringComparison.OrdinalIgnoreCase));
            return listed is not null
                ? new ModelCheck(listed, null)
                : new ModelCheck(typed, $"'{modelId}' isn't in {ShortName(provider)}'s list of models; it was saved as typed.");
        }
        catch (Exception ex) when (ex is VntException or ProviderException)
        {
            return new ModelCheck(typed, $"Couldn't check the model: {ex.Message}");
        }
    }

    /// <summary>Saves a newly chosen model in project.json. Tuning that doesn't depend on the model is kept.</summary>
    /// <param name="contextTokens">The context size for a local model; null to take the model's own.</param>
    public static async Task<TranslationSettings> SaveAsync(
        Project project, ITranslationProvider provider, string? baseUrl, ModelChoice choice, int? contextTokens,
        CancellationToken cancellationToken)
    {
        TranslationSettings settings = Settings(project.Config.Translation, provider, baseUrl, choice, contextTokens);
        await project.UpdateAsync(c => c with { Translation = settings }, cancellationToken);
        return settings;
    }

    /// <summary>The settings for a newly chosen model, keeping the tuning that doesn't depend on it.</summary>
    public static TranslationSettings Settings(
        TranslationSettings? previous, ITranslationProvider provider, string? baseUrl, ModelChoice choice, int? contextTokens)
    {
        bool sameProvider = string.Equals(previous?.Provider, provider.Id, StringComparison.OrdinalIgnoreCase);
        bool sameModel = sameProvider && string.Equals(previous?.Model, choice.Id, StringComparison.OrdinalIgnoreCase);
        return new TranslationSettings
        {
            Provider = provider.Id,
            BaseUrl = baseUrl,
            Model = choice.Id,
            ModelInfo = new ModelInfo
            {
                DisplayName = choice.DisplayName,
                ContextTokens = contextTokens ?? choice.ContextTokens ?? (sameModel ? previous?.ModelInfo?.ContextTokens : null),
                MaxOutputTokens = choice.MaxOutputTokens,
                Capabilities = choice.Capabilities,
                Checked = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            },
            Prices = provider.IsLocal ? null : PriceTable.Find(choice.Id) ?? (sameModel ? previous?.Prices : null),
            Options = sameProvider ? previous?.Options : null,
            StructuredOutput = sameProvider ? previous?.StructuredOutput : null,
            ApiKeyEnv = sameProvider ? previous?.ApiKeyEnv : null,
            BatchLines = previous?.BatchLines,
            ContextLines = previous?.ContextLines,
            Concurrency = sameProvider ? previous?.Concurrency : null,
            MaxCost = previous?.MaxCost,
        };
    }

    /// <summary>The chosen model; an error with the fix when the project has none.</summary>
    public static TranslationSettings Require(Project project) =>
        project.Config.Translation is { Provider: not null, Model: not null } settings
            ? settings
            : throw new VntException(
                "No AI model has been chosen for this project.",
                new VntFix(
                    VntFixAction.ChooseModel,
                    "Choose one with 'vnt config model', or in a script with 'vnt config model anthropic <id>'."));

    /// <summary>"Anthropic" for "Anthropic (Claude)".</summary>
    public static string ShortName(ITranslationProvider provider)
    {
        int bracket = provider.DisplayName.IndexOf(" (", StringComparison.Ordinal);
        return bracket > 0 ? provider.DisplayName[..bracket] : provider.DisplayName;
    }

    /// <summary>A context size such as 200K or 1M.</summary>
    public static string FormatTokens(int tokens) =>
        tokens >= 1_000_000 ? $"{tokens / 1_000_000.0:0.#}M"
        : tokens >= 1000 ? $"{tokens / 1000.0:0.#}K"
        : tokens.ToString(CultureInfo.InvariantCulture);
}
