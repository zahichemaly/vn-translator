using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;

namespace Vnt.Core.Pipeline;

/// <param name="FileCount">Translation files imported.</param>
/// <param name="TranslatedCount">Lines in the whole project that now have a translation.</param>
/// <param name="TotalCount">Lines in the whole project.</param>
public sealed record ImportResult(
    int FileCount, int TranslatedCount, int TotalCount, IReadOnlyList<string> Warnings, int NamesTranslated = 0, int NameCount = 0);

/// <summary>
/// <c>vnt import</c>: checks the translation files and copies their translations into <c>store/</c>,
/// which is what <c>vnt repack</c> builds from.
/// </summary>
public static class Importer
{
    public static async Task<ImportResult> RunAsync(Project project, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> paths = ScriptFiles.Enumerate(project.TranslationDirectory);
        if (paths.Count == 0)
        {
            throw new VntException("No translation files found. Run 'vnt export' first.");
        }

        var warnings = new List<string>();
        int imported = 0;
        foreach (string path in paths)
        {
            string name = SafePaths.ToRelative(project.TranslationDirectory, path);
            TranslationFile file = await JsonFiles.ReadAsync(path, VntJson.Context.TranslationFile, cancellationToken);

            string? script = SafePaths.Normalize(file.Script ?? "");
            string? storePath = script is null ? null : ScriptFiles.PathFor(project.StoreDirectory, script);
            if (storePath is null || !File.Exists(storePath))
            {
                warnings.Add($"{name}: skipped, its script '{file.Script}' isn't in the project. Run 'vnt export' to refresh the translation files.");
                continue;
            }

            StoreFile store = await JsonFiles.ReadAsync(storePath, VntJson.Context.StoreFile, cancellationToken);
            (StoreFile updated, IReadOnlyList<string> fileWarnings) = Apply(store, file);
            warnings.AddRange(fileWarnings.Select(w => $"{name}: {w}"));
            if (!ReferenceEquals(updated, store))
            {
                await JsonFiles.WriteAsync(storePath, updated, VntJson.Context.StoreFile, cancellationToken);
            }

            imported++;
        }

        int translated = 0, total = 0;
        foreach (string storePath in ScriptFiles.Enumerate(project.StoreDirectory))
        {
            StoreFile store = await JsonFiles.ReadAsync(storePath, VntJson.Context.StoreFile, cancellationToken);
            total += store.Units.Count;
            translated += store.Units.Count(u => u.IsTranslated);
        }

        (int namesTranslated, int nameCount) = await ImportNamesAsync(project, warnings, cancellationToken);
        return new ImportResult(imported, translated, total, warnings, namesTranslated, nameCount);
    }

    private static async Task<(int Translated, int Total)> ImportNamesAsync(
        Project project, List<string> warnings, CancellationToken cancellationToken)
    {
        string path = Path.Combine(project.TranslationDirectory, NamesFile.FileName);
        if (!File.Exists(path))
        {
            return (0, 0);
        }

        NamesFile names = await JsonFiles.ReadAsync(path, VntJson.Context.NamesFile, cancellationToken);
        foreach (IGrouping<string, NameEntry> duplicate in names.Names.GroupBy(n => n.Source, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            warnings.Add($"{NamesFile.FileName}: the name '{duplicate.Key}' appears more than once; only the first one is used.");
        }

        await JsonFiles.WriteAsync(Path.Combine(project.StoreDirectory, NamesFile.FileName), names, VntJson.Context.NamesFile, cancellationToken);
        return (names.Translations().Count, names.Names.Count);
    }

    /// <summary>The store file with the translation file's translations applied, or the same instance if nothing changed.</summary>
    internal static (StoreFile Store, IReadOnlyList<string> Warnings) Apply(StoreFile store, TranslationFile file)
    {
        var warnings = new List<string>();
        var edited = new Dictionary<string, TextUnit>(StringComparer.Ordinal);
        foreach (TextUnit unit in file.Units ?? Array.Empty<TextUnit>())
        {
            if (!edited.TryAdd(unit.Id, unit))
            {
                warnings.Add($"line '{unit.Id}' appears more than once; only the first one was used.");
            }
        }

        HashSet<string> known = store.Units.Select(u => u.Id).ToHashSet(StringComparer.Ordinal);
        int unknown = edited.Keys.Count(id => !known.Contains(id));
        if (unknown > 0)
        {
            warnings.Add($"{FileSystem.Count(unknown, "line")} with unknown IDs ignored.");
        }

        bool changed = false;
        var units = new List<TextUnit>(store.Units.Count);
        foreach (TextUnit current in store.Units)
        {
            if (!edited.TryGetValue(current.Id, out TextUnit? fromFile))
            {
                units.Add(current);
                continue;
            }

            if (fromFile.Source != current.Source)
            {
                warnings.Add($"line '{current.Id}' changed in the game since it was exported, so its translation was skipped. Run 'vnt export' to update the file.");
                units.Add(current);
                continue;
            }

            if (!string.IsNullOrEmpty(fromFile.Translation) && !Placeholders.Match(current.Source, fromFile.Translation))
            {
                warnings.Add(
                    $"line '{current.Id}': its placeholders don't match the Japanese ({Placeholders.DescribeDifference(current.Source, fromFile.Translation)}), " +
                    "so it wasn't imported.");
                units.Add(current);
                continue;
            }

            TextUnit next = Accept(current, fromFile);
            changed |= next != current;
            units.Add(next);
        }

        return (changed ? store with { Units = units } : store, warnings);
    }

    /// <summary>
    /// Takes a line's translation from the file and settles its status: no text means untranslated; text a human
    /// wrote, or changed after the AI step, counts as reviewed.
    /// </summary>
    internal static TextUnit Accept(TextUnit current, TextUnit fromFile)
    {
        string translation = fromFile.Translation ?? "";
        if (translation.Length == 0)
        {
            return current with { Translation = "", Status = TranslationStatus.Untranslated, Origin = null };
        }

        TranslationStatus status = fromFile.Status;
        bool editedMachineLine = status == TranslationStatus.Machine
            && current.Status == TranslationStatus.Machine
            && current.IsTranslated
            && translation != current.Translation;

        if (status is TranslationStatus.Untranslated or TranslationStatus.Refused or TranslationStatus.Failed || editedMachineLine)
        {
            status = TranslationStatus.Reviewed;
        }

        return current with { Translation = translation, Status = status, Origin = fromFile.Origin };
    }
}
