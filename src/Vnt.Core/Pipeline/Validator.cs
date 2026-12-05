using Vnt.Core.Engines;
using Vnt.Core.Images;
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
/// <param name="ShrunkLines">Lines too long for the window at the normal size that repack will draw smaller.</param>
/// <param name="SplitLines">Lines too long for the window that repack will split into several messages.</param>
/// <param name="CheckedImages">Edited interface images that were checked.</param>
public sealed record ValidationResult(
    IReadOnlyList<ValidationIssue> Issues, int CheckedLines, int Untranslated, int NamesUntranslated, int ShrunkLines = 0, int SplitLines = 0,
    int CheckedImages = 0)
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
        IReadOnlyList<ImageEntry> images = await ImageFiles.ReadListAsync(project, cancellationToken);
        if (paths.Count == 0 && (images.Count == 0 || !Directory.Exists(Path.Combine(project.TranslationDirectory, ImageFiles.FolderName))))
        {
            throw new VntException("No translation files found.", new VntFix(VntFixAction.Export, "Run 'vnt export' first."));
        }

        IEngine engine = _engines.Get(project.Config.Engine);
        WrapSettings wrap = project.Config.Wrap ?? new WrapSettings();
        TextFitter? fitter = wrap.Mode == WrapMode.Off ? null : new TextFitter(wrap, project.Root, engine.LoadFont);
        int shrunk = 0, split = 0;
        GlossaryFile? glossary = await StatusReporter.ReadOptionalAsync(
            Path.Combine(project.Root, GlossaryFile.FileName), VntJson.Context.GlossaryFile, cancellationToken);
        IReadOnlyList<GlossaryTerm> terms = glossary?.Terms.Where(t => t.Source.Length > 0 && t.Translation.Length > 0).ToList() ?? new List<GlossaryTerm>();

        var issues = new List<ValidationIssue>();
        var shownKeys = new List<(string Script, TextUnit Unit)>();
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
                if (format is { HasShownKeys: true })
                {
                    shownKeys.Add((file.Script, unit));
                }

                if (!Placeholders.Match(unit.Source, unit.Translation))
                {
                    Add(IssueSeverity.Error, $"placeholders don't match the Japanese: {Placeholders.DescribeDifference(unit.Source, unit.Translation)}");
                }

                foreach (string problem in format?.CheckTranslation(unit, unit.Translation) ?? Array.Empty<string>())
                {
                    Add(IssueSeverity.Error, problem);
                }

                if (fitter is not null && wrap.Applies(unit.Kind))
                {
                    bool canShrink = Repacker.CanShrink(fitter, format);
                    TextFit fit = fitter.Fit(format?.PrepareTranslation(unit.Translation) ?? unit.Translation, canShrink);
                    if (fit.Lines > wrap.MaxLines && format is { CanSplitMessages: true })
                    {
                        split++;
                    }
                    else if (fit.Lines > wrap.MaxLines)
                    {
                        string size = canShrink ? $" even drawn at {fitter.MinScale}%" : "";
                        Add(IssueSeverity.Warning, $"needs {fit.Lines} lines{size}, but the message window shows {wrap.MaxLines}");
                    }
                    else if (fit.Scale < 100)
                    {
                        shrunk++;
                    }
                }

                // A line break between a term's words (a pre-broken summary, say) still counts as using it.
                string flat = terms.Count == 0 ? unit.Translation : unit.Translation.ReplaceLineEndings(" ");
                foreach (GlossaryTerm term in terms)
                {
                    if (unit.Source.Contains(term.Source, StringComparison.Ordinal)
                        && !flat.Contains(term.Translation, StringComparison.OrdinalIgnoreCase))
                    {
                        Add(IssueSeverity.Warning, $"the Japanese has '{term.Source}', but the translation doesn't use '{term.Translation}'");
                    }
                }
            }
        }

        // A shown name in several files is drawn with one translation, the first file's (Repacker.CollectShownKeys).
        var firstShown = new Dictionary<string, (string Script, string Translation)>(StringComparer.Ordinal);
        foreach ((string script, TextUnit unit) in shownKeys.OrderBy(s => s.Script, StringComparer.Ordinal))
        {
            if (!firstShown.TryAdd(unit.Source, (script, unit.Translation))
                && firstShown[unit.Source] is var first && first.Translation != unit.Translation)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Warning, script, unit.Id,
                    $"'{unit.Source}' is translated as '{first.Translation}' in {first.Script}, and the game shows that one everywhere"));
            }
        }

        NamesFile? names = await StatusReporter.ReadOptionalAsync(
            Path.Combine(project.TranslationDirectory, NamesFile.FileName), VntJson.Context.NamesFile, cancellationToken);
        int namesUntranslated = names?.Names.Count(n => n.Lines > 0 && string.IsNullOrEmpty(n.Translation)) ?? 0;
        foreach (NameEntry name in names?.Names.Where(n => !string.IsNullOrEmpty(n.Translation)) ?? [])
        {
            foreach (string problem in engine.ScriptFormats.SelectMany(f => f.CheckName(name.Translation)).Distinct(StringComparer.Ordinal))
            {
                issues.Add(new ValidationIssue(IssueSeverity.Error, NamesFile.FileName, name.Source, $"the name '{name.Translation}': {problem}"));
            }
        }

        // Names the game also looks speakers up by must fit the tables it looks them up in.
        Dictionary<string, string> translatedNames = names?.Translations() ?? new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string path, IScriptFormat format) in translatedNames.Count == 0 ? [] : Repacker.FindNameTables(project, engine))
        {
            byte[] table = await File.ReadAllBytesAsync(SafePaths.Combine(project.RawDirectory, path), cancellationToken);
            foreach ((string source, string problem) in format.CheckNames(path, table, translatedNames))
            {
                issues.Add(new ValidationIssue(IssueSeverity.Error, NamesFile.FileName, source, $"the name '{translatedNames[source]}': {problem}"));
            }
        }

        int checkedImages = CheckImages(project, images, issues);
        return new ValidationResult(issues, checkedLines, untranslated, namesUntranslated, shrunk, split, checkedImages);
    }

    /// <summary>
    /// Checks the edited copies in translation/images: an error when the game can't read one as the original's format,
    /// a warning when its size changed or when it isn't one of the game's images. Returns how many were checked.
    /// </summary>
    private static int CheckImages(Project project, IReadOnlyList<ImageEntry> images, List<ValidationIssue> issues)
    {
        int checkedImages = 0;
        foreach (ImageEntry image in images)
        {
            string copy = ImageFiles.EditPath(project.TranslationDirectory, image.Path);
            string original = ImageFiles.OriginalPath(project, image);
            if (!File.Exists(copy) || !File.Exists(original) || ImageFiles.SamePicture(original, copy, image))
            {
                continue;
            }

            checkedImages++;
            string name = $"{ImageFiles.FolderName}/{image.Path}";
            (string? error, string? warning) = Importer.CompareEdit(image, File.ReadAllBytes(copy));
            if (error is not null)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Error, name, null, error));
            }

            if (warning is not null)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Warning, name, null, warning));
            }
        }

        foreach (string unknown in Importer.FindUnknownImages(project, images))
        {
            issues.Add(new ValidationIssue(
                IssueSeverity.Warning, $"{ImageFiles.FolderName}/{unknown}", null,
                "not one of the game's interface images, so import ignores it; keep each edited copy at its original's path and name"));
        }

        return checkedImages;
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
