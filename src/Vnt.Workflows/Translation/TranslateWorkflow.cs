using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;
using Vnt.Translation;

namespace Vnt.Workflows.Translation;

/// <summary>The instructions for the model, and a check of whether a translation fits the message window.</summary>
/// <param name="Inputs">What the instructions are made from: prompt.md, the context files, names and glossary.</param>
/// <param name="Fits">Whether a translation fits the message window; null without word wrap.</param>
/// <param name="LengthProblem">Why line lengths can't be checked, such as a font that can't be read.</param>
public sealed record PreparedPrompt(
    PromptBuilder Prompt, PromptInputs Inputs, Func<string, TextUnit, string, bool>? Fits, string? LengthProblem);

/// <summary>What's worth fixing before translating; none of it stops a run.</summary>
/// <param name="WrapUnchecked">The word-wrap width was detected but not checked in the game, and the model's length
/// limit depends on it.</param>
/// <param name="NoContext">There's no story or characters for the model.</param>
/// <param name="UntranslatedNames">Speaker names with no translation yet, which lines should use.</param>
public sealed record TranslateAdvice(bool WrapUnchecked, bool NoContext, int UntranslatedNames);

/// <summary>Everything to settle before translating, for a checklist.</summary>
/// <param name="Settings">The chosen model; null when none is chosen yet.</param>
/// <param name="Provider">The model's provider; null when no model is chosen.</param>
/// <param name="Key">The provider's API key, when it has one.</param>
/// <param name="NeedsKey">The provider needs a key, and has none.</param>
public sealed record TranslatePreflight(
    TranslationSettings? Settings, ITranslationProvider? Provider, ApiKey? Key, bool NeedsKey, TranslateAdvice Advice)
{
    /// <summary>No model is chosen yet.</summary>
    public bool NeedsModel => Settings is null;

    /// <summary>A run can start: the model is chosen and the key is there.</summary>
    public bool Ready => !NeedsModel && !NeedsKey;
}

/// <summary>Everything a run, an estimate or a check needs, set up from the project.</summary>
/// <param name="CreatedPrompt">prompt.md was missing and was created from the template.</param>
public sealed record TranslateStart(TranslateSetup Setup, PreparedPrompt Prepared, bool CreatedPrompt);

/// <summary>What <c>vnt translate --show-prompt</c> shows: the instructions and the first request.</summary>
/// <param name="Requests">The requests the run would send; null for speaker names, which go in one request per 100.</param>
/// <param name="FirstRequest">The first request; null when nothing needs a translation.</param>
public sealed record PromptPreview(string System, int? Requests, string? FirstRequest);

/// <summary>
/// <c>vnt translate</c>, up to the run itself: the checks, the instructions, the model and key, and what's worth
/// fixing first. The run is <see cref="TranslationRunner"/>'s, and batches are <see cref="BatchWorkflow"/>'s.
/// </summary>
public static class TranslateWorkflow
{
    /// <summary>An error with the fix when there's nothing to translate yet.</summary>
    public static void RequireTranslationFiles(Project project)
    {
        if (ScriptFiles.Enumerate(project.TranslationDirectory).Count == 0)
        {
            throw new VntException("No translation files found.", new VntFix(VntFixAction.Export, "Run 'vnt export' first."));
        }
    }

    /// <summary>Creates prompt.md from the template, when the project has none. True when it was created.</summary>
    public static Task<bool> EnsurePromptAsync(VntServices services, Project project, CancellationToken cancellationToken) =>
        GoldenPrompt.EnsureAsync(project.Root, services.Paths.ToolDirectory, cancellationToken);

    /// <summary>What the model, the key and the instructions still need.</summary>
    public static async Task<TranslatePreflight> PreflightAsync(VntServices services, Project project, CancellationToken cancellationToken)
    {
        PromptInputs inputs = await PromptInputs.LoadAsync(project, services.Paths.ToolDirectory, cancellationToken);
        TranslateAdvice advice = Advise(project, inputs);
        if (project.Config.Translation is not { Provider: not null, Model: not null } settings)
        {
            return new TranslatePreflight(null, null, null, false, advice);
        }

        ITranslationProvider provider = services.Providers.Get(settings.Provider);
        ApiKey? key = ApiKeyWorkflow.Find(services, provider, settings);
        return new TranslatePreflight(settings, provider, key, key is null && provider.ApiKeyVariable is not null, advice);
    }

    /// <summary>What's worth fixing before a run.</summary>
    public static TranslateAdvice Advise(Project project, PromptInputs inputs) => new(
        project.Config.Wrap is { Mode: not WrapMode.Off, Calibrated: not true },
        inputs.Story is null && inputs.Characters is null,
        inputs.Names.Count(n => string.IsNullOrWhiteSpace(n.Translation)));

    /// <summary>The instructions, and a check of whether a translation fits the message window.</summary>
    public static async Task<PreparedPrompt> PreparePromptAsync(VntServices services, Project project, CancellationToken cancellationToken)
    {
        IEngine engine = services.Engines.Get(project.Config.Engine);
        PromptInputs inputs = await PromptInputs.LoadAsync(project, services.Paths.ToolDirectory, cancellationToken);

        WrapSettings? wrap = project.Config.Wrap;
        TextFitter? fitter = null;
        string? lengthProblem = null;
        if (wrap is { Mode: not WrapMode.Off })
        {
            try
            {
                fitter = new TextFitter(wrap, project.Root, engine.LoadFont);
            }
            catch (VntException ex)
            {
                lengthProblem = ex.Message;
            }
        }

        // Only the rules of the formats this project uses, so the instructions stay the same for every request.
        List<IScriptFormat> formats = ScriptFiles.Enumerate(project.TranslationDirectory)
            .Select(path => FormatFor(engine, ScriptPath(project, path)))
            .OfType<IScriptFormat>()
            .Distinct()
            .ToList();
        List<string> rules = formats.SelectMany(f => f.TranslationRules).Distinct(StringComparer.Ordinal).ToList();

        var prompt = new PromptBuilder(
            inputs, rules, LengthBudget.Characters(wrap, fitter?.Measurer), wrap?.MaxLines ?? 3, SpeechQuotes.For(project.Config.Translation));
        Func<string, TextUnit, string, bool>? fits = fitter is null || wrap is null
            ? null
            : (script, unit, text) => !wrap.Applies(unit.Kind)
                || fitter.Fit(text, Repacker.CanShrink(fitter, FormatFor(engine, script))).Lines <= wrap.MaxLines;
        return new PreparedPrompt(prompt, inputs, fits, lengthProblem);
    }

    /// <summary>The instructions and the first request a run would send, without sending anything.</summary>
    /// <param name="namesOnly">Show the first request for speaker names instead of lines.</param>
    public static async Task<PromptPreview> PreviewAsync(
        Project project, PreparedPrompt prepared, TranslateOptions options, bool namesOnly, CancellationToken cancellationToken)
    {
        PromptBuilder prompt = prepared.Prompt;
        if (namesOnly)
        {
            List<NameEntry> empty = prepared.Inputs.Names.Where(n => string.IsNullOrWhiteSpace(n.Translation)).Take(100).ToList();
            return new PromptPreview(prompt.System, null, empty.Count == 0 ? null : prompt.NamesMessage(empty));
        }

        IReadOnlyList<TranslationBatch> batches = await TranslationRunner.PlanAsync(
            project, project.Config.Translation, prompt, options, cancellationToken);
        string? first = batches.Count == 0
            ? null
            : prompt.BatchMessage(batches[0].Script, batches[0].Label, batches[0].Context, batches[0].Lines);
        return new PromptPreview(prompt.System, batches.Count, first);
    }

    /// <summary>Everything a run needs.</summary>
    /// <param name="model">Another model of the same provider for this run; null for the chosen one.</param>
    public static TranslateSetup CreateSetup(
        VntServices services, Project project, TranslationSettings settings, ApiKey? key, string? model, PreparedPrompt prepared)
    {
        IEngine engine = services.Engines.Get(project.Config.Engine);
        ITranslationProvider provider = services.Providers.Get(settings.Provider!);
        return new TranslateSetup(
            project,
            settings,
            model ?? settings.Model!,
            provider,
            new ProviderConnection(settings.BaseUrl, key?.Value),
            prepared.Prompt,
            script => FormatFor(engine, script),
            prepared.Fits);
    }

    /// <summary>
    /// Sets up a run from the project's model and key, with prompt.md created when it's missing. For the app, which
    /// has no questions to ask: the model must be chosen, and the key saved when <paramref name="requireKey"/>.
    /// </summary>
    /// <param name="model">Another model of the same provider for this run; null for the chosen one.</param>
    /// <param name="requireKey">An error when the provider needs a key and has none; an estimate works without.</param>
    public static async Task<TranslateStart> StartAsync(
        VntServices services, Project project, string? model, bool requireKey, CancellationToken cancellationToken)
    {
        RequireTranslationFiles(project);
        TranslationSettings settings = ModelWorkflow.Require(project);
        ITranslationProvider provider = services.Providers.Get(settings.Provider!);
        ApiKey? key = ApiKeyWorkflow.Find(services, provider, settings);
        if (requireKey && key is null && provider.ApiKeyVariable is not null)
        {
            throw ApiKeyWorkflow.Missing(provider);
        }

        bool created = await EnsurePromptAsync(services, project, cancellationToken);
        PreparedPrompt prepared = await PreparePromptAsync(services, project, cancellationToken);
        return new TranslateStart(CreateSetup(services, project, settings, key, model, prepared), prepared, created);
    }

    /// <summary>The lines a run with these options would translate, for its progress; nothing is sent.</summary>
    public static async Task<int> CountLinesAsync(Project project, PreparedPrompt prepared, TranslateOptions options, CancellationToken cancellationToken) =>
        (await TranslationRunner.PlanAsync(project, project.Config.Translation, prepared.Prompt, options, cancellationToken)).Sum(b => b.Lines.Count);

    /// <summary>The run itself (<see cref="TranslationRunner"/>): lines, speaker names and batches.</summary>
    public static TranslationRunner CreateRunner(TranslateSetup setup, TranslateOptions options, IProgress<TranslationProgress>? progress) =>
        new(setup, options.UseCache, progress);

    /// <summary><c>vnt translate --estimate</c>: the tokens, cost and time of a run, without translating.</summary>
    public static Task<CostEstimate> EstimateAsync(TranslateSetup setup, TranslateOptions options, CancellationToken cancellationToken) =>
        CostEstimator.EstimateAsync(setup, options, cancellationToken);

    /// <summary><c>vnt translate --check</c>: one request of two lines, to see whether the model answers in the format.</summary>
    public static Task<CheckResult> CheckAsync(TranslateSetup setup, CancellationToken cancellationToken) =>
        TranslationRunner.CheckAsync(setup, cancellationToken);

    private static IScriptFormat? FormatFor(IEngine engine, string script) =>
        engine.ScriptFormats.FirstOrDefault(f => f.CanHandle(script));

    /// <summary>The script path of a per-script file: translation/scenario/ch01.ks.json is scenario/ch01.ks.</summary>
    private static string ScriptPath(Project project, string path) =>
        SafePaths.ToRelative(project.TranslationDirectory, path)[..^ScriptFiles.Extension.Length];
}
