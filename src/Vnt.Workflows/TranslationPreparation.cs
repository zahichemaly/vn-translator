using System.Globalization;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;
using Vnt.Core;
using Vnt.Translation;
namespace Vnt.Workflows;

public static class TranslationPreparation
{
    public static TranslationSettings SaveChoice(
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
            Quotes = previous?.Quotes,
        };
    }

    public static async Task<(PromptBuilder Prompt, PromptInputs Inputs, Func<string, TextUnit, string, bool>? Fits)> PreparePromptAsync(
        string toolDirectory, Project project, IEngine engine, Action<string> warning, CancellationToken ct)
    {
        PromptInputs inputs = await PromptInputs.LoadAsync(project, toolDirectory, ct);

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
                warning($"warning: Line lengths can't be checked: {ex.Message}");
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
        return (prompt, inputs, fits);
    }

    private static IScriptFormat? FormatFor(IEngine engine, string script) =>
        engine.ScriptFormats.FirstOrDefault(f => f.CanHandle(script));
    private static string ScriptPath(Project project, string path) =>
        SafePaths.ToRelative(project.TranslationDirectory, path)[..^ScriptFiles.Extension.Length];
}
