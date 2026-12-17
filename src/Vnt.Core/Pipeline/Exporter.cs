using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;

namespace Vnt.Core.Pipeline;

/// <param name="FileCount">Translation files written.</param>
/// <param name="UnitCount">Lines in those files.</param>
/// <param name="TranslatedCount">Lines that already have a translation.</param>
/// <param name="NewlyRemovedCount">Translations moved to a file's "removed" list because their line changed or disappeared.</param>
/// <param name="NameCount">Speaker names in names.json.</param>
/// <param name="NamesTranslated">Names that already have a translation.</param>
/// <param name="ImageCount">Interface images in <c>translation/images</c>.</param>
/// <param name="ImagesEdited">Of those, copies that differ from the game's original.</param>
public sealed record ExportResult(
    int FileCount, int UnitCount, int TranslatedCount, int NewlyRemovedCount, int NameCount = 0, int NamesTranslated = 0,
    int ImageCount = 0, int ImagesEdited = 0);

/// <summary>
/// <c>vnt export</c>: writes one translation file per script. Existing translation files are merged, never
/// overwritten blindly: a line keeps the translation from its file when its ID and Japanese still match,
/// otherwise the last imported translation; translations that no longer match go to the file's "removed" list.
/// Interface images are copied to <c>translation/images</c> for editing, leaving copies already there alone.
/// </summary>
public static class Exporter
{
    public static async Task<ExportResult> RunAsync(Project project, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> storePaths = ScriptFiles.Enumerate(project.StoreDirectory);
        IReadOnlyList<ImageEntry> images = await ImageFiles.ReadListAsync(project, cancellationToken);
        if (storePaths.Count == 0 && images.Count == 0)
        {
            throw new VntException("Nothing to export yet.", new VntFix(VntFixAction.Unpack, "Run 'vnt unpack' first."));
        }

        int units = 0, translated = 0, removed = 0;
        var speakers = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string storePath in storePaths)
        {
            StoreFile store = await JsonFiles.ReadAsync(storePath, VntJson.Context.StoreFile, cancellationToken);
            foreach (TextUnit unit in store.Units)
            {
                if (!string.IsNullOrEmpty(unit.Speaker))
                {
                    speakers[unit.Speaker] = speakers.GetValueOrDefault(unit.Speaker) + 1;
                }
            }

            string? script = SafePaths.Normalize(store.Script)
                ?? throw new VntException($"{storePath} names an invalid script path '{store.Script}'.");

            string path = ScriptFiles.PathFor(project.TranslationDirectory, script);
            TranslationFile? existing = File.Exists(path)
                ? await JsonFiles.ReadAsync(path, VntJson.Context.TranslationFile, cancellationToken)
                : null;

            (TranslationFile file, int newlyRemoved) = Merge(store, existing);
            await JsonFiles.WriteAsync(path, file, VntJson.Context.TranslationFile, cancellationToken);

            units += file.Units.Count;
            translated += file.Units.Count(u => u.IsTranslated);
            removed += newlyRemoved;
        }

        NamesFile names = await ExportNamesAsync(project, speakers, cancellationToken);

        string glossary = Path.Combine(project.Root, GlossaryFile.FileName);
        if (!File.Exists(glossary))
        {
            await JsonFiles.WriteAsync(glossary, new GlossaryFile(), VntJson.Context.GlossaryFile, cancellationToken);
        }

        int edited = ExportImages(project, images);
        return new ExportResult(
            storePaths.Count, units, translated, removed, names.Names.Count, names.Names.Count(n => n.Translation.Length > 0),
            images.Count, edited);
    }

    /// <summary>
    /// Copies each interface image to <c>translation/images</c> unless a copy is already there, and returns how many
    /// copies differ from the original: those were edited.
    /// </summary>
    private static int ExportImages(Project project, IReadOnlyList<ImageEntry> images)
    {
        int edited = 0;
        foreach (ImageEntry image in images)
        {
            string original = ImageFiles.OriginalPath(project, image);
            string copy = ImageFiles.EditPath(project.TranslationDirectory, image.Path);
            if (!File.Exists(original))
            {
                throw new VntException(
                    $"The original {image.Path} is missing from {Path.GetDirectoryName(original)}.",
                    new VntFix(VntFixAction.Unpack, "Run 'vnt unpack' again."));
            }

            if (!File.Exists(copy))
            {
                FileSystem.EnsureParentDirectory(copy);
                File.Copy(original, copy);
            }
            else if (!ImageFiles.SamePicture(original, copy, image))
            {
                edited++;
            }
        }

        return edited;
    }

    /// <summary>
    /// Writes names.json: every speaker, most frequent first, keeping translations from the existing file or the
    /// last import. Names no longer used are kept at the end so no work is lost.
    /// </summary>
    private static async Task<NamesFile> ExportNamesAsync(
        Project project, Dictionary<string, int> speakers, CancellationToken cancellationToken)
    {
        string path = Path.Combine(project.TranslationDirectory, NamesFile.FileName);
        string storePath = Path.Combine(project.StoreDirectory, NamesFile.FileName);
        Dictionary<string, string> known = File.Exists(storePath)
            ? (await JsonFiles.ReadAsync(storePath, VntJson.Context.NamesFile, cancellationToken)).Translations()
            : new Dictionary<string, string>(StringComparer.Ordinal);
        NamesFile? existing = File.Exists(path) ? await JsonFiles.ReadAsync(path, VntJson.Context.NamesFile, cancellationToken) : null;
        foreach (NameEntry entry in existing?.Names ?? Array.Empty<NameEntry>())
        {
            known[entry.Source] = entry.Translation;
        }

        var entries = speakers
            .OrderByDescending(s => s.Value)
            .ThenBy(s => s.Key, StringComparer.Ordinal)
            .Select(s => new NameEntry(s.Key, known.GetValueOrDefault(s.Key, ""), s.Value))
            .ToList();
        entries.AddRange(known
            .Where(k => !speakers.ContainsKey(k.Key) && k.Value.Length > 0)
            .OrderBy(k => k.Key, StringComparer.Ordinal)
            .Select(k => new NameEntry(k.Key, k.Value, 0)));

        var names = new NamesFile { Names = entries };
        await JsonFiles.WriteAsync(path, names, VntJson.Context.NamesFile, cancellationToken);
        return names;
    }

    internal static (TranslationFile File, int NewlyRemoved) Merge(StoreFile store, TranslationFile? existing)
    {
        IReadOnlyList<TextUnit> existingUnits = existing?.Units ?? Array.Empty<TextUnit>();
        Dictionary<string, TextUnit> existingById = existingUnits
            .GroupBy(u => u.Id)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var matched = new HashSet<string>(StringComparer.Ordinal);
        var units = new List<TextUnit>(store.Units.Count);
        foreach (TextUnit unit in store.Units)
        {
            if (existingById.TryGetValue(unit.Id, out TextUnit? edited) && edited.Source == unit.Source)
            {
                units.Add(unit with
                {
                    Translation = edited.Translation,
                    Reviewed = edited.Reviewed,
                    Status = edited.Status,
                    Origin = edited.Origin,
                    Error = edited.Error,
                });
                matched.Add(unit.Id);
            }
            else
            {
                units.Add(unit);
            }
        }

        var removed = new List<TextUnit>(existing?.Removed ?? Array.Empty<TextUnit>());
        int newlyRemoved = 0;
        foreach (TextUnit old in existingUnits)
        {
            if (old.IsTranslated && !matched.Contains(old.Id) && !removed.Contains(old))
            {
                removed.Add(old);
                newlyRemoved++;
            }
        }

        var file = new TranslationFile
        {
            Script = store.Script,
            Units = units,
            Removed = removed.Count > 0 ? removed : null,
        };
        return (file, newlyRemoved);
    }
}
