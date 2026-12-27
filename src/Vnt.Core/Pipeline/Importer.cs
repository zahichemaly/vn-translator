using Vnt.Core.Images;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;

namespace Vnt.Core.Pipeline;

/// <param name="FileCount">Translation files imported.</param>
/// <param name="TranslatedCount">Lines in the whole project that now have a translation.</param>
/// <param name="TotalCount">Lines in the whole project.</param>
/// <param name="ImagesEdited">Edited interface images now in <c>store/images</c>, which repack puts into the patch.</param>
/// <param name="ImageCount">Interface images in the project.</param>
public sealed record ImportResult(
    int FileCount, int TranslatedCount, int TotalCount, IReadOnlyList<string> Warnings, int NamesTranslated = 0, int NameCount = 0,
    int ImagesEdited = 0, int ImageCount = 0);

/// <summary>
/// <c>vnt import</c>: checks the translation files and copies their translations into <c>store/</c>,
/// which is what <c>vnt repack</c> builds from. Edited interface images go to <c>store/images</c>. A line a person has
/// written or reviewed loses the <c>error</c> the AI step left on it, in its translation file.
/// </summary>
public static class Importer
{
    public static async Task<ImportResult> RunAsync(Project project, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> paths = ScriptFiles.Enumerate(project.TranslationDirectory);
        IReadOnlyList<ImageEntry> images = await ImageFiles.ReadListAsync(project, cancellationToken);
        if (paths.Count == 0 && (images.Count == 0 || !Directory.Exists(Path.Combine(project.TranslationDirectory, ImageFiles.FolderName))))
        {
            throw new VntException("No translation files found.", new VntFix(VntFixAction.Export, "Run 'vnt export' first."));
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

            if (ClearErrors(file, updated) is { } cleared)
            {
                await JsonFiles.WriteAsync(path, cleared, VntJson.Context.TranslationFile, cancellationToken);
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
        int imagesEdited = ImportImages(project, images, warnings);
        return new ImportResult(imported, translated, total, warnings, namesTranslated, nameCount, imagesEdited, images.Count);
    }

    /// <summary>
    /// Copies each edited interface image from <c>translation/images</c> to <c>store/images</c>, after checking the
    /// game can read it. A copy that's the same as the original undoes an earlier import; a missing copy leaves the
    /// earlier import alone. Returns how many edited images the store now holds.
    /// </summary>
    private static int ImportImages(Project project, IReadOnlyList<ImageEntry> images, List<string> warnings)
    {
        int edited = 0;
        foreach (ImageEntry image in images)
        {
            string copy = ImageFiles.EditPath(project.TranslationDirectory, image.Path);
            string stored = ImageFiles.EditPath(project.StoreDirectory, image.Path);
            string original = ImageFiles.OriginalPath(project, image);
            string name = $"{ImageFiles.FolderName}/{image.Path}";
            if (!File.Exists(copy))
            {
                edited += File.Exists(stored) ? 1 : 0;
                continue;
            }

            if (!File.Exists(original))
            {
                throw new VntException(
                    $"The original {image.Path} is missing from {Path.GetDirectoryName(original)}.",
                    new VntFix(VntFixAction.Unpack, "Run 'vnt unpack' again."));
            }

            if (ImageFiles.SamePicture(original, copy, image))
            {
                if (File.Exists(stored))
                {
                    File.Delete(stored);
                }

                continue;
            }

            (string? error, string? warning) = CompareEdit(image, File.ReadAllBytes(copy));
            if (error is not null)
            {
                warnings.Add($"{name}: {error}. It wasn't imported.");
                edited += File.Exists(stored) ? 1 : 0;
                continue;
            }

            if (warning is not null)
            {
                warnings.Add($"{name}: {warning}.");
            }

            FileSystem.EnsureParentDirectory(stored);
            File.Copy(copy, stored, overwrite: true);
            edited++;
        }

        List<string> unknown = FindUnknownImages(project, images);
        if (unknown.Count > 0)
        {
            warnings.Add(
                $"{FileSystem.Count(unknown.Count, "image")} in {ImageFiles.FolderName}/ {(unknown.Count == 1 ? "isn't" : "aren't")} one of the " +
                $"game's interface images, so {(unknown.Count == 1 ? "it was" : "they were")} ignored (for example '{unknown[0]}'). " +
                "Keep each edited copy at its original's path and name.");
        }

        return edited;
    }

    /// <summary>
    /// Problems with an edited copy of an image (see <see cref="ImageInfo.CompareEdit"/>). A picture vnt converts back
    /// into the engine's own format must also be a PNG vnt can read in full.
    /// </summary>
    internal static (string? Error, string? Warning) CompareEdit(ImageEntry image, byte[] edited)
    {
        (string? error, string? warning) = ImageInfo.CompareEdit(new ImageInfo(image.Format, image.Width, image.Height), edited);
        if (error is null && image.Container is not null)
        {
            try
            {
                Png.Decode(edited);
            }
            catch (InvalidDataException ex)
            {
                return ($"vnt can't read it ({ex.Message}); save it again as an ordinary PNG", null);
            }
        }

        return (error, warning);
    }

    /// <summary>Image files in <c>translation/images</c> that aren't copies of the project's interface images.</summary>
    internal static List<string> FindUnknownImages(Project project, IReadOnlyList<ImageEntry> images)
    {
        string folder = Path.Combine(project.TranslationDirectory, ImageFiles.FolderName);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var known = images.Select(i => i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(file => SafePaths.ToRelative(folder, file))
            .Where(path => ImageInfo.HasImageExtension(path) && !known.Contains(path))
            .Order(StringComparer.Ordinal)
            .ToList();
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

            // Only the English the game shows is checked: a translation replaced by reviewed text never reaches it.
            string shown = fromFile.FinalText;
            if (shown.Length > 0 && !Placeholders.Match(current.Source, shown))
            {
                warnings.Add(
                    $"line '{current.Id}': {(fromFile.HasReviewed ? "its reviewed text's" : "its")} placeholders don't match the Japanese " +
                    $"({Placeholders.DescribeDifference(current.Source, shown)}), so it wasn't imported.");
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
    /// The translation file without the <see cref="TextUnit.Error"/> of each line a person has now written or
    /// reviewed, as the store took it: the error was the AI step's, and the line no longer needs it. Null when no
    /// line's error goes.
    /// </summary>
    internal static TranslationFile? ClearErrors(TranslationFile file, StoreFile store)
    {
        if (!(file.Units ?? Array.Empty<TextUnit>()).Any(u => u.HasError))
        {
            return null;
        }

        var stored = new Dictionary<string, TextUnit>(StringComparer.Ordinal);
        foreach (TextUnit unit in store.Units)
        {
            stored.TryAdd(unit.Id, unit);
        }

        bool changed = false;
        var units = new List<TextUnit>(file.Units!.Count);
        foreach (TextUnit unit in file.Units)
        {
            bool personWrote = unit.HasError
                && stored.TryGetValue(unit.Id, out TextUnit? imported)
                && imported.Source == unit.Source
                && imported.EffectiveStatus == TranslationStatus.Reviewed
                && imported.FinalText == unit.FinalText;
            changed |= personWrote;
            units.Add(personWrote ? unit with { Error = null } : unit);
        }

        return changed ? file with { Units = units } : null;
    }

    /// <summary>
    /// Takes a line's translation and reviewed text from the file and settles the translation's status: no text means
    /// untranslated; text a human wrote, or changed after the AI step, counts as reviewed. Reviewed text is taken as
    /// it is, and a file without it clears it.
    /// </summary>
    internal static TextUnit Accept(TextUnit current, TextUnit fromFile)
    {
        string translation = fromFile.Translation ?? "";
        string reviewed = fromFile.Reviewed ?? "";
        if (translation.Length == 0)
        {
            return current with { Translation = "", Reviewed = reviewed, Status = TranslationStatus.Untranslated, Origin = null };
        }

        TranslationStatus status = fromFile.Status;
        bool editedMachineLine = status == TranslationStatus.Machine
            && current.Status == TranslationStatus.Machine
            && !string.IsNullOrEmpty(current.Translation)
            && translation != current.Translation;

        if (status is TranslationStatus.Untranslated or TranslationStatus.Refused or TranslationStatus.Failed || editedMachineLine)
        {
            status = TranslationStatus.Reviewed;
        }

        return current with { Translation = translation, Reviewed = reviewed, Status = status, Origin = fromFile.Origin };
    }
}
