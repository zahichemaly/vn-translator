using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;

namespace Vnt.Workflows.Editing;

/// <summary>A script's lines as its translation file has them, with what validate's checks found in each.</summary>
/// <param name="Checks">One per line, in the same order as <paramref name="Units"/>.</param>
/// <param name="Removed">Old translations in the file's removed list, which saving keeps.</param>
public sealed record ScriptLines(string Script, IReadOnlyList<TextUnit> Units, IReadOnlyList<LineCheck> Checks, int Removed);

/// <summary>Someone who speaks lines: the name as the game shows it, its English from names.json, and how many lines.</summary>
public sealed record Speaker(string Source, string Translation, int Lines);

/// <summary>Every line to translate, for the editor.</summary>
/// <param name="Speakers">The speakers of the lines, most lines first.</param>
/// <param name="Checker">Checks a line again as it's edited.</param>
public sealed record LinesData(IReadOnlyList<ScriptLines> Scripts, IReadOnlyList<Speaker> Speakers, LineChecker Checker)
{
    public int LineCount => Scripts.Sum(s => s.Units.Count);
}

/// <summary>A line as the editor changed it, to save in its script's translation file.</summary>
public sealed record LineEdit(string Script, TextUnit Line);

/// <param name="Saved">Lines written to their files.</param>
/// <param name="Files">Translation files written.</param>
/// <param name="Skipped">
/// Lines that weren't saved because their Japanese changed or they're gone since the editor read them: the game was
/// unpacked and exported again meanwhile.
/// </param>
public sealed record LinesSaveResult(int Saved, int Files, IReadOnlyList<LineEdit> Skipped);

/// <summary>
/// The translation lines editor: reads every translation file, settles a line's status as it's edited, and writes the
/// changed lines back into their files, which <c>vnt import</c> then reads as it would a translator's edits.
/// </summary>
public static class LinesWorkflow
{
    /// <summary>Reads every translation file and checks each translated line, as <c>vnt validate</c> does.</summary>
    public static async Task<LinesData> LoadAsync(VntServices services, Project project, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> paths = ScriptFiles.Enumerate(project.TranslationDirectory);
        if (paths.Count == 0)
        {
            throw new VntException("No translation files found.", new VntFix(VntFixAction.Export, "Run 'vnt export' first."));
        }

        IEngine engine = services.Engines.Get(project.Config.Engine);
        Task<LineChecker> checking = LineChecker.CreateAsync(engine, project, cancellationToken);
        TranslationFile[] files = await Task.WhenAll(paths.Select(path => JsonFiles.ReadAsync(path, VntJson.Context.TranslationFile, cancellationToken)));
        NamesFile? names = await StatusReporter.ReadOptionalAsync(
            Path.Combine(project.TranslationDirectory, NamesFile.FileName), VntJson.Context.NamesFile, cancellationToken);
        LineChecker checker = await checking;

        var scripts = new List<ScriptLines>(files.Length);
        foreach (TranslationFile file in files)
        {
            IScriptFormat? format = checker.FormatOf(file.Script);
            LineCheck[] checks = file.Units.Select(unit => checker.Check(format, unit, unit.FinalText)).ToArray();
            scripts.Add(new ScriptLines(file.Script, file.Units, checks, file.Removed?.Count ?? 0));
        }

        return new LinesData(scripts, Speakers(scripts, names), checker);
    }

    /// <summary>
    /// The line with the translation and reviewed text the editor now shows. Translation text a person wrote or changed
    /// is reviewed, and no text is untranslated. Text the same as the saved line's gives the saved line back, as if
    /// never changed, unless the person approved it. Reviewed text is kept as it's typed, and doesn't change the
    /// translation's status: a line with it counts as reviewed (<see cref="TextUnit.EffectiveStatus"/>). A line a person
    /// writes, approves or reviews loses the <see cref="TextUnit.Error"/> the AI step left on it.
    /// </summary>
    /// <param name="saved">The line as its file has it.</param>
    /// <param name="approved">The person marked the line reviewed (<see cref="MarkReviewed"/>).</param>
    /// <param name="reviewed">The reviewed text; null keeps the saved line's.</param>
    public static TextUnit Edit(TextUnit saved, string translation, bool approved = false, string? reviewed = null)
    {
        TextUnit line = EditTranslation(saved, translation, approved);
        return reviewed is null || reviewed == line.Reviewed ? line
            : line with { Reviewed = reviewed, Error = reviewed.Length > 0 ? null : line.Error };
    }

    private static TextUnit EditTranslation(TextUnit saved, string translation, bool approved)
    {
        if (translation.Length == 0)
        {
            return string.IsNullOrEmpty(saved.Translation) ? saved : saved with { Translation = "", Status = TranslationStatus.Untranslated, Origin = null };
        }

        if (translation == saved.Translation)
        {
            return approved ? MarkReviewed(saved) : saved;
        }

        return saved with { Translation = translation, Status = TranslationStatus.Reviewed, Error = null };
    }

    /// <summary>The line marked as checked by a person, with its translation; a line without one is left as it is.</summary>
    public static TextUnit MarkReviewed(TextUnit line) =>
        !string.IsNullOrEmpty(line.Translation) && line.Status != TranslationStatus.Reviewed
            ? line with { Status = TranslationStatus.Reviewed, Error = null }
            : line;

    /// <summary>
    /// Writes the edited lines into their translation files. Each file is read again first, so lines translated
    /// meanwhile, by an AI run for example, are kept. A line whose Japanese changed or that's gone is skipped.
    /// </summary>
    public static async Task<LinesSaveResult> SaveAsync(Project project, IReadOnlyList<LineEdit> edits, CancellationToken cancellationToken)
    {
        var skipped = new List<LineEdit>();
        int saved = 0, files = 0;
        foreach (IGrouping<string, LineEdit> group in edits.GroupBy(e => e.Script, StringComparer.Ordinal))
        {
            string? script = SafePaths.Normalize(group.Key);
            string? path = script is null ? null : ScriptFiles.PathFor(project.TranslationDirectory, script);
            if (path is null || !File.Exists(path))
            {
                skipped.AddRange(group);
                continue;
            }

            TranslationFile file = await JsonFiles.ReadAsync(path, VntJson.Context.TranslationFile, cancellationToken);
            var wanted = new Dictionary<string, TextUnit>(StringComparer.Ordinal);
            foreach (LineEdit edit in group)
            {
                wanted[edit.Line.Id] = edit.Line;
            }

            var applied = new HashSet<string>(StringComparer.Ordinal);
            var units = new List<TextUnit>(file.Units.Count);
            foreach (TextUnit unit in file.Units)
            {
                if (wanted.TryGetValue(unit.Id, out TextUnit? edited) && edited.Source == unit.Source && applied.Add(unit.Id))
                {
                    units.Add(unit with
                    {
                        Translation = edited.Translation,
                        Reviewed = edited.Reviewed,
                        Status = edited.Status,
                        Origin = edited.Origin,
                        Error = edited.Error,
                    });
                }
                else
                {
                    units.Add(unit);
                }
            }

            skipped.AddRange(wanted.Values.Where(line => !applied.Contains(line.Id)).Select(line => new LineEdit(group.Key, line)));
            if (applied.Count > 0)
            {
                await JsonFiles.WriteAsync(path, file with { Units = units }, VntJson.Context.TranslationFile, cancellationToken);
                saved += applied.Count;
                files++;
            }
        }

        return new LinesSaveResult(saved, files, skipped);
    }

    /// <summary>Who speaks the lines, most lines first, with the English names.json gives them.</summary>
    private static List<Speaker> Speakers(IReadOnlyList<ScriptLines> scripts, NamesFile? names)
    {
        Dictionary<string, string> english = names?.Translations() ?? new Dictionary<string, string>(StringComparer.Ordinal);
        return scripts
            .SelectMany(s => s.Units)
            .Where(u => !string.IsNullOrEmpty(u.Speaker))
            .GroupBy(u => u.Speaker!, StringComparer.Ordinal)
            .Select(g => new Speaker(g.Key, english.GetValueOrDefault(g.Key, ""), g.Count()))
            .OrderByDescending(s => s.Lines)
            .ThenBy(s => s.Source, StringComparer.Ordinal)
            .ToList();
    }
}
