using System.Globalization;
using Vnt.Cli.Parsing;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;
using Vnt.Translation;

namespace Vnt.Cli.Commands;

/// <summary><c>vnt config model</c>, <c>vnt config api-key</c> and <c>vnt translate</c>.</summary>
internal static class TranslationCommands
{
    private const int DefaultLocalContextTokens = 8192;

    // vnt config model ---------------------------------------------------------------------------------------------

    public static async Task<int> ConfigModelAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Workspace workspace = await Workspace.LoadAsync(services.Paths, ct);
        Project project = await workspace.ResolveProjectAsync(invocation.Option("project"), ct);
        IReadOnlyList<string> values = invocation.RepeatedArguments;

        if (values.Count == 0)
        {
            if (!services.Input.IsInteractive)
            {
                throw new VntException(
                    "Choosing a model asks questions, but there's no keyboard to answer them. Set it directly instead: " +
                    "'vnt config model anthropic <id>', 'vnt config model openai <id>' or 'vnt config model local <url> <model>'.");
            }

            await ChooseModelAsync(services, project, context, ct);
            return ExitCodes.Success;
        }

        ITranslationProvider provider = services.Providers.Get(values[0]);
        int expected = provider.IsLocal ? 3 : 2;
        if (values.Count != expected)
        {
            context.Error.WriteLine(provider.IsLocal
                ? $"error: Use 'vnt config model {provider.Id} <url> <model>'."
                : $"error: Use 'vnt config model {provider.Id} <id>'.");
            return ExitCodes.Usage;
        }

        string? baseUrl = provider.IsLocal ? values[1] : null;
        string modelId = values[^1];
        ApiKey? key = FindKey(services, provider, project.Config.Translation);
        ModelChoice choice = new(modelId);
        try
        {
            if (provider.ApiKeyVariable is null || key is not null)
            {
                IReadOnlyList<ModelChoice> models = await provider.ListModelsAsync(new ProviderConnection(baseUrl, key?.Value), ct);
                ModelChoice? listed = models.FirstOrDefault(m => string.Equals(m.Id, modelId, StringComparison.OrdinalIgnoreCase));
                if (listed is null)
                {
                    context.Error.WriteLine($"warning: '{modelId}' isn't in {Name(provider)}'s list of models; it was saved as typed.");
                }

                choice = listed ?? choice;
            }
        }
        catch (Exception ex) when (ex is VntException or ProviderException)
        {
            context.Error.WriteLine($"warning: Couldn't check the model: {ex.Message}");
        }

        TranslationSettings settings = SaveChoice(project, provider, baseUrl, choice, contextTokens: null);
        await project.UpdateAsync(c => c with { Translation = settings }, ct);
        WriteSaved(context, settings);
        return ExitCodes.Success;
    }

    /// <summary>
    /// Asks for the provider, its key if it has none, the server address for local models, then a model from the
    /// provider's own list, and saves the choice in project.json.
    /// </summary>
    private static async Task<TranslationSettings> ChooseModelAsync(
        CommandServices services, Project project, CommandContext context, CancellationToken ct)
    {
        IReadOnlyList<ITranslationProvider> providers = services.Providers.Providers;
        context.Out.WriteLine("Choose the provider:");
        for (int i = 0; i < providers.Count; i++)
        {
            context.Out.WriteLine($"  {i + 1}. {providers[i].DisplayName}");
        }

        ITranslationProvider provider = providers[AskNumber(services, context, providers.Count) - 1];

        string? baseUrl = null;
        if (provider.IsLocal)
        {
            string suggested = project.Config.Translation?.BaseUrl ?? provider.SuggestedBaseUrl ?? "http://localhost:1234/v1";
            baseUrl = Ask(services, context, $"Server URL [{suggested}]: ") is { Length: > 0 } url ? url : suggested;
        }

        ApiKey? key = FindKey(services, provider, project.Config.Translation)
            ?? (provider.ApiKeyVariable is null ? null : AskForKey(services, provider, context, $"No {Name(provider)} API key yet. Paste it: "));

        IReadOnlyList<ModelChoice> models;
        try
        {
            models = await provider.ListModelsAsync(new ProviderConnection(baseUrl, key?.Value), ct);
        }
        catch (ProviderException ex)
        {
            context.Out.WriteLine($"Couldn't get the list of models: {ex.Message}");
            models = [];
        }

        ModelChoice choice = models.Count == 0
            ? new ModelChoice(Ask(services, context, "Type the model's ID: ") is { Length: > 0 } typed
                ? typed
                : throw new VntException("No model was chosen."))
            : PickModel(services, context, provider, models);

        int? contextTokens = null;
        if (provider.IsLocal)
        {
            int suggested = choice.ContextTokens ?? DefaultLocalContextTokens;
            string answer = Ask(services, context, $"Context size in tokens [{suggested}]: ");
            contextTokens = answer.Length == 0 ? suggested
                : int.TryParse(answer, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tokens) && tokens > 0 ? tokens
                : throw new VntException($"'{answer}' isn't a number of tokens.");
        }

        TranslationSettings settings = SaveChoice(project, provider, baseUrl, choice, contextTokens);
        await project.UpdateAsync(c => c with { Translation = settings }, ct);
        WriteSaved(context, settings);
        return settings;
    }

    private static ModelChoice PickModel(
        CommandServices services, CommandContext context, ITranslationProvider provider, IReadOnlyList<ModelChoice> models)
    {
        List<ModelChoice> sorted = models
            .OrderByDescending(m => m.Created ?? DateTimeOffset.MinValue)
            .ThenBy(m => m.Id, StringComparer.Ordinal)
            .ToList();
        List<ModelChoice> shown = sorted.Where(m => m.Translates).ToList();
        bool hidden = shown.Count < sorted.Count;
        if (shown.Count == 0)
        {
            shown = sorted;
            hidden = false;
        }

        while (true)
        {
            context.Out.WriteLine(provider.IsLocal ? "Models on the server:" : "Models on your account (newest first):");
            int nameWidth = shown.Max(m => (m.DisplayName ?? m.Id).Length);
            int idWidth = shown.Max(m => m.Id.Length);
            for (int i = 0; i < shown.Count; i++)
            {
                ModelChoice model = shown[i];
                string window = model.ContextTokens is { } tokens ? $"{FormatTokens(tokens)} context" : "";
                string price = provider.IsLocal ? "" : PriceTable.Describe(PriceTable.Find(model.Id));
                string name = model.DisplayName is { } display && display != model.Id
                    ? $"{display.PadRight(nameWidth)}  {model.Id.PadRight(idWidth)}"
                    : model.Id.PadRight(nameWidth + idWidth + 2);
                context.Out.WriteLine($"  {i + 1}. {name}  {window,-13} {price}".TrimEnd());
            }

            if (hidden)
            {
                context.Out.WriteLine($"  a. Show all {sorted.Count} models (some can't translate, such as embedding models)");
            }

            string answer = Ask(services, context, "Number: ");
            if (hidden && answer.Equals("a", StringComparison.OrdinalIgnoreCase))
            {
                shown = sorted;
                hidden = false;
                continue;
            }

            if (int.TryParse(answer, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) && number >= 1 && number <= shown.Count)
            {
                return shown[number - 1];
            }

            context.Out.WriteLine($"Type a number from 1 to {shown.Count}.");
        }
    }

    /// <summary>The settings for a newly chosen model. Tuning that doesn't depend on the model is kept.</summary>
    private static TranslationSettings SaveChoice(
        Project project, ITranslationProvider provider, string? baseUrl, ModelChoice choice, int? contextTokens)
    {
        TranslationSettings? previous = project.Config.Translation;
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

    private static void WriteSaved(CommandContext context, TranslationSettings settings)
    {
        string name = settings.ModelInfo?.DisplayName is { } display && display != settings.Model
            ? $"{display} ({settings.Model})"
            : settings.Model ?? "";
        string where = settings.BaseUrl is { } url ? $" at {url}" : "";
        context.Out.WriteLine($"Saved: {name}{where}.");
        if (settings.Provider != "local")
        {
            context.Out.WriteLine(settings.Prices is null
                ? "Price: unknown. Add \"prices\" to the \"translation\" section of project.json to see costs."
                : $"Price: {PriceTable.Describe(settings.Prices)}.");
        }
    }

    // vnt config api-key -------------------------------------------------------------------------------------------

    public static Task<int> ConfigApiKeyAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        IReadOnlyList<string> values = invocation.RepeatedArguments;
        ApiKeyStore keys = services.Keys;
        if (values.Count == 0)
        {
            if (invocation.HasOption("remove"))
            {
                context.Error.WriteLine("error: Name the provider: 'vnt config api-key <provider> --remove'.");
                return Task.FromResult(ExitCodes.Usage);
            }

            foreach (ITranslationProvider provider in services.Providers.Providers.Where(p => p.ApiKeyVariable is not null))
            {
                ApiKey? key = keys.Find(provider.Id, provider.ApiKeyVariable);
                string state = key switch
                {
                    null => "no key",
                    { Source: ApiKeySource.Environment } => $"from {key.Variable} ({key.Masked})",
                    _ => $"saved ({key.Masked})",
                };
                context.Out.WriteLine($"  {provider.Id,-10} {state}");
            }

            context.Out.WriteLine("Saved keys are encrypted for your Windows account in " + Path.Combine(services.Paths.KeysDirectory, ApiKeyStore.FileName));
            return Task.FromResult(ExitCodes.Success);
        }

        if (values.Count > 1)
        {
            context.Error.WriteLine(
                "error: The key is never typed on the command line, where it would stay in the shell's history. " +
                $"Run 'vnt config api-key {values[0]}' and paste it when asked.");
            return Task.FromResult(ExitCodes.Usage);
        }

        ITranslationProvider chosen = services.Providers.Get(values[0]);
        if (chosen.ApiKeyVariable is null)
        {
            throw new VntException($"{chosen.DisplayName} doesn't need an API key.");
        }

        if (invocation.HasOption("remove"))
        {
            context.Out.WriteLine(keys.Remove(chosen.Id)
                ? $"Removed the saved {Name(chosen)} API key."
                : $"No {Name(chosen)} API key was saved.");
            return Task.FromResult(ExitCodes.Success);
        }

        AskForKey(services, chosen, context, $"Paste your {Name(chosen)} API key: ");
        if (services.Environment(chosen.ApiKeyVariable) is { Length: > 0 })
        {
            context.Error.WriteLine($"warning: {chosen.ApiKeyVariable} is set, so it's used instead of the saved key until you remove it.");
        }

        return Task.FromResult(ExitCodes.Success);
    }

    // vnt translate ------------------------------------------------------------------------------------------------

    public static async Task<int> TranslateAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await PipelineCommands.OpenProjectAsync(services, invocation, context, ct);
        IEngine engine = services.Engines.Get(project.Config.Engine);
        if (ScriptFiles.Enumerate(project.TranslationDirectory).Count == 0)
        {
            throw new VntException("No translation files found. Run 'vnt export' first.");
        }

        if (invocation.HasOption("include-reviewed") && !invocation.HasOption("retranslate"))
        {
            context.Error.WriteLine("error: --include-reviewed only goes with --retranslate.");
            return ExitCodes.Usage;
        }

        int? limit = null;
        if (invocation.Option("limit") is { } limitText)
        {
            limit = int.TryParse(limitText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int lines) && lines > 0
                ? lines
                : throw new VntException($"--limit needs a number of lines, not '{limitText}'.");
        }

        if (await GoldenPrompt.EnsureAsync(project.Root, services.Paths.ToolDirectory, ct))
        {
            context.Out.WriteLine(
                $"Created {GoldenPrompt.FileName} from the template. Edit it to set the tone, honorifics and how each character speaks.");
        }

        var options = new TranslateOptions(
            limit,
            invocation.Option("scripts"),
            invocation.HasOption("retranslate"),
            invocation.HasOption("include-reviewed"),
            UseCache: !invocation.HasOption("no-cache"));

        (PromptBuilder prompt, PromptInputs inputs, Func<string, TextUnit, string, bool>? fits) =
            await PreparePromptAsync(services, project, engine, context, ct);

        if (invocation.HasOption("show-prompt"))
        {
            await ShowPromptAsync(project, prompt, options, context, invocation.HasOption("names") ? inputs : null, ct);
            return ExitCodes.Success;
        }

        TranslationSettings settings = project.Config.Translation is { Provider: not null, Model: not null } saved
            ? saved
            : services.Input.IsInteractive
                ? await ChooseModelFirstAsync(services, project, context, ct)
                : throw new VntException(
                    "No AI model has been chosen for this project. Choose one with 'vnt config model', or in a script with " +
                    "'vnt config model anthropic <id>'.");

        ITranslationProvider provider = services.Providers.Get(settings.Provider!);
        ApiKey? key = FindKey(services, provider, settings);
        if (key is null && provider.ApiKeyVariable is not null)
        {
            key = services.Input.IsInteractive
                ? AskForKey(services, provider, context, $"No {Name(provider)} API key yet. Paste it: ")
                : throw new VntException(
                    $"No {Name(provider)} API key. Save one with 'vnt config api-key {provider.Id}', or set {provider.ApiKeyVariable}.");
        }

        WriteWarnings(project, inputs, invocation.HasOption("names"), context);
        context.Out.WriteLine(provider.IsLocal
            ? $"Translating with {invocation.Option("model") ?? settings.Model} on {settings.BaseUrl}; nothing leaves this machine."
            : $"Translating with {invocation.Option("model") ?? settings.Model}. The script's text is sent to {Name(provider)}.");

        var setup = new TranslateSetup(
            project,
            settings,
            invocation.Option("model") ?? settings.Model!,
            provider,
            new ProviderConnection(settings.BaseUrl, key?.Value),
            prompt,
            script => FormatFor(engine, script),
            fits);
        var runner = new TranslationRunner(setup, options.UseCache, line => context.Out.WriteLine(line));

        if (invocation.HasOption("names"))
        {
            NamesResult names = await runner.TranslateNamesAsync(ct);
            WriteNamesSummary(names, settings, context);
            return ExitCodes.Success;
        }

        TranslateResult result = await runner.RunAsync(options, ct);
        WriteSummary(result, settings, context);
        return ExitCodes.Success;
    }

    private static async Task<TranslationSettings> ChooseModelFirstAsync(
        CommandServices services, Project project, CommandContext context, CancellationToken ct)
    {
        context.Out.WriteLine("No AI model has been chosen for this project yet.");
        return await ChooseModelAsync(services, project, context, ct);
    }

    /// <summary>The instructions, and a check of whether a translation fits the message window.</summary>
    private static async Task<(PromptBuilder Prompt, PromptInputs Inputs, Func<string, TextUnit, string, bool>? Fits)> PreparePromptAsync(
        CommandServices services, Project project, IEngine engine, CommandContext context, CancellationToken ct)
    {
        PromptInputs inputs = await PromptInputs.LoadAsync(project, services.Paths.ToolDirectory, ct);

        WrapSettings? wrap = project.Config.Wrap;
        TextFitter? fitter = null;
        if (wrap is { Mode: not WrapMode.Off })
        {
            try
            {
                fitter = new TextFitter(wrap, project.Root, engine.LoadFont);
            }
            catch (VntException ex)
            {
                context.Error.WriteLine($"warning: Line lengths can't be checked: {ex.Message}");
            }
        }

        // Only the rules of the formats this project uses, so the instructions stay the same for every request.
        List<IScriptFormat> formats = ScriptFiles.Enumerate(project.TranslationDirectory)
            .Select(path => FormatFor(engine, ScriptPath(project, path)))
            .OfType<IScriptFormat>()
            .Distinct()
            .ToList();
        List<string> rules = formats.SelectMany(f => f.TranslationRules).Distinct(StringComparer.Ordinal).ToList();

        var prompt = new PromptBuilder(inputs, rules, LengthBudget.Characters(wrap, fitter?.Measurer), wrap?.MaxLines ?? 3);
        Func<string, TextUnit, string, bool>? fits = fitter is null || wrap is null
            ? null
            : (script, unit, text) => !wrap.Applies(unit.Kind)
                || fitter.Fit(text, Repacker.CanShrink(fitter, FormatFor(engine, script))).Lines <= wrap.MaxLines;
        return (prompt, inputs, fits);
    }

    private static async Task ShowPromptAsync(
        Project project, PromptBuilder prompt, TranslateOptions options, CommandContext context, PromptInputs? names, CancellationToken ct)
    {
        context.Out.WriteLine("===== Instructions (the system prompt, the same for every request) =====");
        context.Out.WriteLine(prompt.System);
        if (names is not null)
        {
            List<NameEntry> empty = names.Names.Where(n => string.IsNullOrWhiteSpace(n.Translation)).Take(100).ToList();
            context.Out.WriteLine("===== First request =====");
            context.Out.WriteLine(empty.Count == 0 ? "Every speaker name already has a translation." : prompt.NamesMessage(empty));
            return;
        }

        IReadOnlyList<TranslationBatch> batches = await TranslationRunner.PlanAsync(project, project.Config.Translation, prompt, options, ct);
        context.Out.WriteLine($"===== First request (of {batches.Count}) =====");
        context.Out.WriteLine(batches.Count == 0
            ? "No lines need a translation."
            : prompt.BatchMessage(batches[0].Script, batches[0].Label, batches[0].Context, batches[0].Lines));
        context.Out.WriteLine("Nothing was sent.");
    }

    private static void WriteWarnings(Project project, PromptInputs inputs, bool namesOnly, CommandContext context)
    {
        if (project.Config.Wrap is { Mode: not WrapMode.Off, Calibrated: not true })
        {
            context.Error.WriteLine(
                "warning: The word-wrap width was detected but hasn't been checked in the game, and the length limit given " +
                "to the model depends on it. Check it with 'vnt repack --wrap-test', then record it with 'vnt config wrap-width <n>'.");
        }

        if (inputs.Story is null && inputs.Characters is null)
        {
            context.Out.WriteLine(
                $"No game context yet: translations are better with {PromptInputs.ContextFolder}/{PromptInputs.StoryFile} and " +
                $"{PromptInputs.ContextFolder}/{PromptInputs.CharactersFile}, which you can write by hand.");
        }

        int untranslatedNames = inputs.Names.Count(n => string.IsNullOrWhiteSpace(n.Translation));
        if (!namesOnly && untranslatedNames > 0)
        {
            context.Out.WriteLine(
                $"{untranslatedNames:N0} speaker {(untranslatedNames == 1 ? "name has" : "names have")} no translation yet. " +
                "Run 'vnt translate --names' first and review them in names.json, so every line uses the same names.");
        }
    }

    private static void WriteSummary(TranslateResult result, TranslationSettings settings, CommandContext context)
    {
        if (result.Selected == 0)
        {
            context.Out.WriteLine("No lines need a translation. Add --retranslate to redo lines an earlier run translated.");
            return;
        }

        string cache = result.CacheHits > 0 ? $", {result.CacheHits:N0} answered from the cache" : "";
        context.Out.WriteLine(
            $"Translated {result.Translated:N0} of {Count(result.Selected, "line")} in {Count(result.Requests, "request")}{cache}.");
        if (result.TranslatedPerScript.Count > 1)
        {
            foreach ((string script, int count) in result.TranslatedPerScript.OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                context.Out.WriteLine($"  {script}: {count:N0}");
            }
        }

        WriteIds(context, result.Refused, "refused by the model and left empty (status \"refused\")");
        WriteIds(context, result.Failed, "failed the checks after retries and were left empty (status \"failed\")");
        if (result.TooLong > 0)
        {
            context.Out.WriteLine(
                $"{Count(result.TooLong, "line")} {(result.TooLong == 1 ? "is" : "are")} still too long for the message window; 'vnt validate' lists them.");
        }

        WriteUsage(context, result.Usage, result.Cost);
        if (result.StoppedAtMaxCost)
        {
            context.Out.WriteLine(
                $"Stopped before going over the maximum cost of ${settings.MaxCost:0.00} (maxCost in project.json). Run it again to continue.");
        }

        context.Out.WriteLine("Next: read the results in the translation folder, then run vnt import");
    }

    private static void WriteNamesSummary(NamesResult result, TranslationSettings settings, CommandContext context)
    {
        if (result.Selected == 0)
        {
            context.Out.WriteLine("Every speaker name already has a translation.");
            return;
        }

        context.Out.WriteLine($"Translated {result.Translated:N0} of {Count(result.Selected, "speaker name")} in names.json.");
        if (result.Left.Count > 0)
        {
            context.Out.WriteLine($"Still empty: {string.Join(", ", result.Left.Take(20))}{(result.Left.Count > 20 ? ", …" : "")}");
        }

        WriteUsage(context, result.Usage, result.Cost);
        context.Out.WriteLine("Next: review names.json in the translation folder, then run vnt translate");
    }

    private static void WriteIds(CommandContext context, IReadOnlyList<string> ids, string what)
    {
        if (ids.Count > 0)
        {
            context.Out.WriteLine($"{Count(ids.Count, "line")} {(ids.Count == 1 ? "was" : "were")} {what}:");
            foreach (string id in ids.Take(20))
            {
                context.Out.WriteLine($"  {id}");
            }

            if (ids.Count > 20)
            {
                context.Out.WriteLine($"  … and {ids.Count - 20:N0} more");
            }
        }
    }

    private static void WriteUsage(CommandContext context, TokenUsage usage, decimal? cost)
    {
        if (usage.InputTokens + usage.OutputTokens == 0)
        {
            return;
        }

        string tokens = $"{usage.InputTokens:N0} input tokens ({usage.CacheReadTokens:N0} from the provider's cache), {usage.OutputTokens:N0} output tokens";
        context.Out.WriteLine(cost is { } dollars ? $"Cost: about ${dollars:0.00} ({tokens})." : $"Used {tokens}.");
    }

    // Shared --------------------------------------------------------------------------------------------------------

    private static ApiKey? FindKey(CommandServices services, ITranslationProvider provider, TranslationSettings? settings) =>
        services.Keys.Find(provider.Id, settings?.ApiKeyEnv ?? provider.ApiKeyVariable);

    /// <summary>Asks for a key without showing it, and saves it encrypted.</summary>
    private static ApiKey AskForKey(CommandServices services, ITranslationProvider provider, CommandContext context, string question)
    {
        if (services.Input.IsInteractive)
        {
            context.Out.Write(question);
        }

        string key = services.Input.ReadSecret()?.Trim() ?? "";
        if (key.Length == 0)
        {
            throw new VntException("No key was given.");
        }

        services.Keys.Save(provider.Id, key);
        context.Out.WriteLine("Saved, encrypted for your Windows account.");
        return new ApiKey(key, ApiKeySource.Saved, null);
    }

    private static string Ask(CommandServices services, CommandContext context, string question)
    {
        context.Out.Write(question);
        return services.Input.ReadLine()?.Trim() ?? throw new VntException("No answer was given.");
    }

    private static int AskNumber(CommandServices services, CommandContext context, int count)
    {
        while (true)
        {
            string answer = Ask(services, context, "Number: ");
            if (int.TryParse(answer, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) && number >= 1 && number <= count)
            {
                return number;
            }

            context.Out.WriteLine($"Type a number from 1 to {count}.");
        }
    }

    /// <summary>"Anthropic" for "Anthropic (Claude)".</summary>
    private static string Name(ITranslationProvider provider)
    {
        int bracket = provider.DisplayName.IndexOf(" (", StringComparison.Ordinal);
        return bracket > 0 ? provider.DisplayName[..bracket] : provider.DisplayName;
    }

    private static IScriptFormat? FormatFor(IEngine engine, string script) =>
        engine.ScriptFormats.FirstOrDefault(f => f.CanHandle(script));

    /// <summary>The script path of a per-script file: translation/scenario/ch01.ks.json is scenario/ch01.ks.</summary>
    private static string ScriptPath(Project project, string path) =>
        SafePaths.ToRelative(project.TranslationDirectory, path)[..^ScriptFiles.Extension.Length];

    private static string FormatTokens(int tokens) =>
        tokens >= 1_000_000 ? $"{tokens / 1_000_000.0:0.#}M" : tokens >= 1000 ? $"{tokens / 1000.0:0.#}K" : tokens.ToString(CultureInfo.InvariantCulture);

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count:N0} {noun}s";
}
