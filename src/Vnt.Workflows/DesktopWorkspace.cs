using System.Text;
using System.Text.Json;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;
using Vnt.KiriKiri;
using Vnt.Translation;
using Vnt.Translation.Context;
using Vnt.Translation.Http;

namespace Vnt.Workflows;

/// <summary>Typed desktop operations using exactly the CLI's storage and pipeline.</summary>
public sealed class DesktopWorkspace
{
    public VntPaths Paths { get; }
    public EngineRegistry Engines { get; }
    public ProviderRegistry Providers { get; }
    public VndbClient Vndb { get; }
    public ApiKeyStore Keys => new(Paths.KeysDirectory);

    public DesktopWorkspace(VntPaths paths, EngineRegistry engines, ProviderRegistry providers, VndbClient vndb)
    { Paths = paths; Engines = engines; Providers = providers; Vndb = vndb; }

    public static DesktopWorkspace CreateDefault() => new(new VntPaths(AppContext.BaseDirectory,
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),
        new EngineRegistry([new KiriKiriEngine()]), ProviderRegistry.CreateDefault(JsonHttp.Shared), new(JsonHttp.Shared));

    public Task<Workspace> LoadAsync(CancellationToken ct = default) => Workspace.LoadAsync(Paths, ct);

    public async Task<T> WithProjectAsync<T>(string root, Func<Project, CancellationToken, Task<T>> operation, CancellationToken ct)
    {
        using var lease = OperationLock.Acquire(root);
        var project = await Project.LoadAsync(root, ct);
        return await operation(project, ct);
    }

    public async Task<Project> InitializeAsync(string folder, string? name, Action<string> log, CancellationToken ct)
    {
        var result = await ProjectWorkflow.InitializeAsync(await LoadAsync(ct), Engines, folder, name, log, ct);
        return result.Project;
    }

    public Task<InspectionReport> InspectAsync(Project project, CancellationToken ct) =>
        Engines.Get(project.Config.Engine).InspectAsync(project.Config.GameDirectory, project.Config.PatchFileName, ct);

    public async Task<UnpackResult> UnpackAsync(Project project, string? folder, bool all, Action<string> log, CancellationToken ct)
    {
        var result = await new Unpacker(Engines).RunAsync(project, new UnpackOptions(folder, all), ct);
        if (folder is not null && project.Config.Wrap is null)
            await ProjectWorkflow.DetectWrapAsync(Engines.Get(project.Config.Engine), project, log, ct, folder);
        return result;
    }

    public async Task<ExportResult> ExportAsync(Project project, CancellationToken ct)
    {
        var result = await Exporter.RunAsync(project, ct);
        await GoldenPrompt.EnsureAsync(project.Root, Paths.ToolDirectory, ct);
        return result;
    }

    public async Task<RepackResult> BuildAsync(Project project, CancellationToken ct)
    {
        await Importer.RunAsync(project, ct);
        var validation = await new Validator(Engines).RunAsync(project, ct);
        if (validation.Errors > 0) throw new VntException("Validation failed. Open the issues list before building.");
        return await new Repacker(Engines).RunAsync(project, ct);
    }

    public ProviderConnection Connection(string providerId, TranslationSettings? settings = null)
    {
        var provider = Providers.Get(providerId);
        return new(settings?.BaseUrl, Keys.Find(provider.Id, settings?.ApiKeyEnv ?? provider.ApiKeyVariable)?.Value);
    }

    public async Task<TranslateSetup> PrepareAsync(Project project, string? modelOverride, Action<string> log,
        CancellationToken ct, bool requireKey = true)
    {
        var settings = project.Config.Translation;
        if (settings?.Provider is null || settings.Model is null)
            throw new VntException("Choose a provider and model in Settings first.");
        var provider = Providers.Get(settings.Provider);
        var connection = Connection(provider.Id, settings);
        if (requireKey && provider.ApiKeyVariable is not null && connection.ApiKey is null)
            throw new VntException("Save an API key in Settings or set the provider's environment variable.");
        await GoldenPrompt.EnsureAsync(project.Root, Paths.ToolDirectory, ct);
        var engine = Engines.Get(project.Config.Engine);
        var prepared = await TranslationPreparation.PreparePromptAsync(Paths.ToolDirectory, project, engine, log, ct);
        return new(project, settings, modelOverride ?? settings.Model, provider, connection, prepared.Prompt,
            script => engine.ScriptFormats.FirstOrDefault(f => f.CanHandle(script)), prepared.Fits);
    }

    public async Task<string> PreviewAsync(Project project, TranslateOptions options, bool names, Action<string> log, CancellationToken ct)
    {
        await GoldenPrompt.EnsureAsync(project.Root, Paths.ToolDirectory, ct);
        var p = await TranslationPreparation.PreparePromptAsync(Paths.ToolDirectory, project, Engines.Get(project.Config.Engine), log, ct);
        string request;
        if (names) request = p.Prompt.NamesMessage(p.Inputs.Names.Where(n => string.IsNullOrWhiteSpace(n.Translation)).Take(100).ToList());
        else
        {
            var batches = await TranslationRunner.PlanAsync(project, project.Config.Translation, p.Prompt, options, ct);
            request = batches.Count == 0 ? "No lines need translation." : p.Prompt.BatchMessage(
                batches[0].Script, batches[0].Label, batches[0].Context, batches[0].Lines);
        }
        return p.Prompt.System + "\n\n--- First request ---\n" + request + "\n\nNothing was sent.";
    }

    public async Task<ContextFetchResult> FetchContextAsync(Project project, string id, bool replace, CancellationToken ct)
    {
        id = VndbClient.NormalizeId(id) ?? throw new VntException("Enter a VNDB ID such as v17.");
        return await ContextWorkflow.FetchAsync(Vndb, project, id, () => replace, ct);
    }

    public async Task<BatchOperationResult> BatchAsync(TranslateSetup setup, TranslateOptions options, bool statusOnly,
        Action<string> log, CancellationToken ct)
    {
        if (setup.Provider is not IBatchProvider || setup.Provider.IsLocal)
            throw new VntException("This provider does not support batch translation.");
        var runner = new TranslationRunner(setup, options.UseCache, log);
        var job = BatchJobs.Load(setup.Project.Root);
        if (job is null)
        {
            if (statusOnly) return new(null, null, null);
            return new(await runner.SubmitBatchAsync(options, ct), null, null);
        }
        if (job.Provider != setup.Provider.Id || job.Model != setup.Model)
            throw new VntException($"Select {job.Provider} / {job.Model} to collect the pending batch first.");
        var status = await runner.GetBatchStatusAsync(job, ct);
        return new(job, status, status.Ended && !statusOnly ? await runner.CollectBatchAsync(job, status, ct) : null);
    }

    public static void ValidateSettings(TranslationSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Provider) || string.IsNullOrWhiteSpace(settings.Model))
            throw new VntException("Provider and model are required.");
        if (settings.BatchLines is <= 0 || settings.ContextLines is < 0 || settings.Concurrency is <= 0 || settings.MaxCost is < 0)
            throw new VntException("Batch size and concurrency must be positive; context lines and cost cannot be negative.");
        if (settings.StructuredOutput is not (null or "auto" or "schema" or "json"))
            throw new VntException("Structured output must be auto, schema, or json.");
        if (settings.Quotes is not (null or "straight" or "curly" or "off"))
            throw new VntException("Quotation style must be straight, curly, or off.");
        if (settings.Provider == "local" && (!Uri.TryCreate(settings.BaseUrl, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https")))
            throw new VntException("Enter an absolute HTTP or HTTPS server URL.");
    }
}

public sealed record ContextFetchResult(string Title, bool Written, NameFill? Names, int Characters);
public sealed record BatchOperationResult(BatchJob? Job, BatchStatus? Status, TranslateResult? Result);
