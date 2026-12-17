using Vnt.Core.Engines;
using Vnt.Core.Images;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;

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
/// <param name="LinesWithErrors">Lines the last <c>vnt translate</c> left with an <see cref="TextUnit.Error"/>; each is also a warning.</param>
public sealed record ValidationResult(
    IReadOnlyList<ValidationIssue> Issues, int CheckedLines, int Untranslated, int NamesUntranslated, int ShrunkLines = 0, int SplitLines = 0,
    int CheckedImages = 0, int LinesWithErrors = 0)
{
    public int Errors => Issues.Count(i => i.Severity == IssueSeverity.Error);

    public int Warnings => Issues.Count(i => i.Severity == IssueSeverity.Warning);
}

/// <summary>
/// <c>vnt validate</c>: checks the translation files as they are now, without importing them. Errors are placeholders
/// that don't match the Japanese and text the game would misread; warnings are lines too long for the message
/// window, glossary terms that weren't used, notes in place of the English, and lines <c>vnt translate</c> left with
/// an error.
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
        LineChecker checker = await LineChecker.CreateAsync(engine, project, cancellationToken);
        int shrunk = 0, split = 0;

        var issues = new List<ValidationIssue>();
        var shownKeys = new List<(string Script, TextUnit Unit)>();
        int checkedLines = 0, untranslated = 0, withErrors = 0;
        foreach (string path in paths)
        {
            TranslationFile file = await JsonFiles.ReadAsync(path, VntJson.Context.TranslationFile, cancellationToken);
            IScriptFormat? format = checker.FormatOf(file.Script);

            foreach (TextUnit unit in file.Units)
            {
                if (unit.HasError)
                {
                    withErrors++;
                    issues.Add(new ValidationIssue(
                        IssueSeverity.Warning, file.Script, unit.Id, $"the last 'vnt translate' couldn't translate it. {unit.Error}"));
                }

                if (!unit.IsTranslated)
                {
                    untranslated++;
                    continue;
                }

                checkedLines++;
                if (format is { HasShownKeys: true })
                {
                    shownKeys.Add((file.Script, unit));
                }

                LineCheck check = checker.Check(format, unit, unit.FinalText);
                issues.AddRange(check.Problems.Select(p => new ValidationIssue(p.Severity, file.Script, unit.Id, p.Message)));
                split += check.Split ? 1 : 0;
                shrunk += check.Shrunk ? 1 : 0;
            }
        }

        // A shown name in several files is drawn with one translation, the first file's (Repacker.CollectShownKeys).
        var firstShown = new Dictionary<string, (string Script, string Translation)>(StringComparer.Ordinal);
        foreach ((string script, TextUnit unit) in shownKeys.OrderBy(s => s.Script, StringComparer.Ordinal))
        {
            if (!firstShown.TryAdd(unit.Source, (script, unit.FinalText))
                && firstShown[unit.Source] is var first && first.Translation != unit.FinalText)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Warning, script, unit.Id,
                    $"'{unit.Source}' is translated as '{first.Translation}' in {first.Script}, and the game shows that one everywhere"));
            }
        }

        NamesFile? names = await StatusReporter.ReadOptionalAsync(
            Path.Combine(project.TranslationDirectory, NamesFile.FileName), VntJson.Context.NamesFile, cancellationToken);
        int namesUntranslated = names?.Names.Count(n => n.Lines > 0 && string.IsNullOrEmpty(n.Translation)) ?? 0;
        foreach ((string source, string translation, string problem) in await CheckNamesAsync(engine, project, names?.Names ?? [], cancellationToken))
        {
            issues.Add(new ValidationIssue(IssueSeverity.Error, NamesFile.FileName, source, $"the name '{translation}': {problem}"));
        }

        int checkedImages = CheckImages(project, images, issues);
        return new ValidationResult(issues, checkedLines, untranslated, namesUntranslated, shrunk, split, checkedImages, withErrors);
    }

    /// <summary>
    /// The problems with translated speaker names: characters the game can't show, then names that don't fit the tables
    /// the game also looks speakers up by.
    /// </summary>
    internal static async Task<List<(string Source, string Translation, string Problem)>> CheckNamesAsync(
        IEngine engine, Project project, IReadOnlyList<NameEntry> names, CancellationToken cancellationToken)
    {
        var problems = new List<(string, string, string)>();
        foreach (NameEntry name in names.Where(n => !string.IsNullOrEmpty(n.Translation)))
        {
            foreach (string problem in CheckName(engine, name.Translation))
            {
                problems.Add((name.Source, name.Translation, problem));
            }
        }

        Dictionary<string, string> translatedNames = new NamesFile { Names = names }.Translations();
        foreach ((string path, IScriptFormat format) in translatedNames.Count == 0 ? [] : Repacker.FindNameTables(project, engine))
        {
            byte[] table = await File.ReadAllBytesAsync(SafePaths.Combine(project.RawDirectory, path), cancellationToken);
            foreach ((string source, string problem) in format.CheckNames(path, table, translatedNames))
            {
                problems.Add((source, translatedNames[source], problem));
            }
        }

        return problems;
    }

    /// <summary>The characters in a speaker name's translation that the game can't show.</summary>
    internal static IReadOnlyList<string> CheckName(IEngine engine, string translation) =>
        engine.ScriptFormats.SelectMany(f => f.CheckName(translation)).Distinct(StringComparer.Ordinal).ToList();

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
}
