using Vnt.Core;
using Vnt.Core.Projects;
using Vnt.Translation;

namespace Vnt.Workflows.Translation;

/// <summary>A provider that needs an API key, and the key it would use.</summary>
/// <param name="Key">The key: from its environment variable, saved, or null when there's none.</param>
public sealed record ApiKeyState(ITranslationProvider Provider, ApiKey? Key);

/// <summary><c>vnt config api-key</c>: the providers' keys, saved encrypted for the Windows account.</summary>
public static class ApiKeyWorkflow
{
    /// <summary>Where saved keys are kept.</summary>
    public static string KeysFile(VntServices services) => Path.Combine(services.Paths.KeysDirectory, ApiKeyStore.FileName);

    /// <summary>The key a provider would use: the project's or the provider's environment variable, then the saved key.</summary>
    public static ApiKey? Find(VntServices services, ITranslationProvider provider, TranslationSettings? settings) =>
        services.Keys.Find(provider.Id, settings?.ApiKeyEnv ?? provider.ApiKeyVariable);

    /// <summary>Every provider that needs a key, and its key.</summary>
    public static IReadOnlyList<ApiKeyState> List(VntServices services)
    {
        ApiKeyStore keys = services.Keys;
        return services.Providers.Providers
            .Where(p => p.ApiKeyVariable is not null)
            .Select(p => new ApiKeyState(p, keys.Find(p.Id, p.ApiKeyVariable)))
            .ToList();
    }

    /// <summary>The provider with that ID; an error when it needs no key.</summary>
    public static ITranslationProvider ProviderWithKey(VntServices services, string providerId)
    {
        ITranslationProvider provider = services.Providers.Get(providerId);
        return provider.ApiKeyVariable is not null
            ? provider
            : throw new VntException($"{provider.DisplayName} doesn't need an API key.");
    }

    /// <summary>Saves a key, encrypted for the Windows account.</summary>
    public static ApiKey Save(VntServices services, ITranslationProvider provider, string? key)
    {
        key = key?.Trim() ?? "";
        if (key.Length == 0)
        {
            throw new VntException("No key was given.");
        }

        services.Keys.Save(provider.Id, key);
        return new ApiKey(key, ApiKeySource.Saved, null);
    }

    /// <summary>Removes a saved key. False when none was saved.</summary>
    public static bool Remove(VntServices services, ITranslationProvider provider) => services.Keys.Remove(provider.Id);

    /// <summary>The environment variable used instead of the saved key, when it's set.</summary>
    public static string? OverridingVariable(VntServices services, ITranslationProvider provider) =>
        provider.ApiKeyVariable is { } variable && services.Environment(variable) is { Length: > 0 } ? variable : null;

    /// <summary>The error for a provider that has no key yet.</summary>
    public static VntException Missing(ITranslationProvider provider) => new(
        $"No {ModelWorkflow.ShortName(provider)} API key.",
        new VntFix(VntFixAction.SetApiKey, $"Save one with 'vnt config api-key {provider.Id}', or set {provider.ApiKeyVariable}.")
        {
            Value = provider.Id,
        });
}
