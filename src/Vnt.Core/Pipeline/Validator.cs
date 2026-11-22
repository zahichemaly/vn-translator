using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;

namespace Vnt.Core.Pipeline;

public enum IssueSeverity
{
    /// <summary>The line would show wrong in the game, or won't be imported.</summary>
    Error,

    /// <summary>Worth a look: too long for the window, or not using the agreed glossary term.</summary>
    Warning,
}

public sealed record ValidationIssue(IssueSeverity Severity, string Script, string? UnitId, string Message);

/// <param name="CheckedLines">Translated lines that were checked.</param>
/// <param name="Untranslated">Lines without a translation.</param>
/// <param name="NamesUntranslated">Speaker names without a translation.</param>
public sealed record ValidationResult(IReadOnlyList<ValidationIssue> Issues, int CheckedLines, int Untranslated, int NamesUntranslated)
{
    public int Errors => Issues.Count(i => i.Severity == IssueSeverity.Error);

    public int Warnings => Issues.Count(i => i.Severity == IssueSeverity.Warning);
}

/// <summary>
/// <c>vnt validate</c>: checks the translation files as they are now, without importing them. Errors are placeholders
/// that don't match the Japanese and text the game would misread; warnings are lines too long for the message
/// window and glossary terms that weren't used.
/// </summary>
public sealed class Validator
{
    private readonly EngineRegistry _engines;

    public Validator(EngineRegistry engines)
    {
        _engines = engines;
    }

    public async Task<ValidationResult> RunAsync(Project project, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> paths = ScriptFiles.Enumerate(project.TranslationDirectory);
        if (paths.Count == 0)
        {
            throw new VntException("No translation files found. Run 'vnt export' first.");
        }

        IEngine engine = _engines.Get(project.Config.Engine);
        WrapSettings wrap = project.Config.Wrap ?? new WrapSettings();
        ITextMeasurer? measurer = wrap.Mode == WrapMode.Off ? null : wrap.CreateMeasurer(project.Root, engine.LoadFont);
        GlossaryFile? glossary = await StatusReporter.ReadOptionalAsync(
            Path.Combine(project.Root, GlossaryFile.FileName), VntJson.Context.GlossaryFile, cancellationToken);
        IReadOnlyList<GlossaryTerm> terms = glossary?.Terms.Where(t => t.Source.Length > 0 && t.Translation.Length > 0).ToList() ?? new List<GlossaryTerm>();

        var issues = new List<ValidationIssue>();
        int checkedLines = 0, untranslated = 0;
        foreach (string path in paths)
        {
            TranslationFile file = await JsonFiles.ReadAsync(path, VntJson.Context.TranslationFile, cancellationToken);
            IScriptFormat? format = await FindFormatAsync(project, engine, file.Script, cancellationToken);

            foreach (TextUnit unit in file.Units)
            {
                if (!unit.IsTranslated)
                {
                    untranslated++;
                    continue;
                }

                checkedLines++;
                void Add(IssueSeverity severity, string message) => issues.Add(new ValidationIssue(severity, file.Script, unit.Id, message));

                if (!Placeholders.Match(unit.Source, unit.Translation))
                {
                    Add(IssueSeverity.Error, $"placeholders don't match the Japanese: {Placeholders.DescribeDifference(unit.Source, unit.Translation)}");
                }

                foreach (string problem in format?.CheckTranslation(unit.Translation) ?? Array.Empty<string>())
                {
                    Add(IssueSeverity.Error, problem);
                }

                if (measurer is not null && wrap.Applies(unit.Kind))
                {
                    int lines = WordWrapper.CountLines(unit.Translation, wrap.Width, measurer);
                    if (lines > wrap.MaxLines)
                    {
                        Add(IssueSeverity.Warning, $"needs {lines} lines, but the message window shows {wrap.MaxLines}");
                    }
                }

                foreach (GlossaryTerm term in terms)
                {
                    if (unit.Source.Contains(term.Source, StringComparison.Ordinal)
                        && !unit.Translation.Contains(term.Translation, StringComparison.OrdinalIgnoreCase))
                    {
                        Add(IssueSeverity.Warning, $"the Japanese has '{term.Source}', but the translation doesn't use '{term.Translation}'");
                    }
                }
            }
        }

        NamesFile? names = await StatusReporter.ReadOptionalAsync(
            Path.Combine(project.TranslationDirectory, NamesFile.FileName), VntJson.Context.NamesFile, cancellationToken);
        int namesUntranslated = names?.Names.Count(n => n.Lines > 0 && string.IsNullOrEmpty(n.Translation)) ?? 0;
        return new ValidationResult(issues, checkedLines, untranslated, namesUntranslated);
    }

    /// <summary>The script's format, taken from the project's own copy of the script.</summary>
    private static async Task<IScriptFormat?> FindFormatAsync(Project project, IEngine engine, string script, CancellationToken cancellationToken)
    {
        string? normalized = SafePaths.Normalize(script);
        string? storePath = normalized is null ? null : ScriptFiles.PathFor(project.StoreDirectory, normalized);
        if (storePath is null || !File.Exists(storePath))
        {
            return null;
        }

        StoreFile store = await JsonFiles.ReadAsync(storePath, VntJson.Context.StoreFile, cancellationToken);
        return engine.ScriptFormats.FirstOrDefault(f => f.Id == store.Format);
    }
}
