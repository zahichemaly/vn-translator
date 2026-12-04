using Vnt.Core.Engines;
using Vnt.Core.Images;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;

namespace Vnt.Core.Pipeline;

/// <param name="FromFolder">Read files extracted by another tool from this folder instead of the game's archives.</param>
/// <param name="AllFiles">Extract every file, not just scripts and interface images.</param>
public sealed record UnpackOptions(string? FromFolder = null, bool AllFiles = false);

/// <param name="SourceCount">How many archives were read (1 for a folder).</param>
/// <param name="FileCount">Files written to <c>raw/</c>.</param>
/// <param name="ScriptCount">Scripts whose text was read.</param>
/// <param name="UnitCount">Translatable lines found.</param>
/// <param name="KeptTranslations">Previously imported translations carried over to the new text.</param>
/// <param name="PatchEncryption">For encrypted games: whether the patch will be encrypted to match the game.</param>
/// <param name="ImageCount">Interface images found for editing (see <see cref="IEngine.IsUiImage"/>).</param>
/// <param name="KeptImages">Previously imported edited images carried over, because the game's original didn't change.</param>
/// <param name="KeyLines">Lines left out because the game also uses their text as a lookup key.</param>
public sealed record UnpackResult(
    int SourceCount, int FileCount, int ScriptCount, int UnitCount, int KeptTranslations, IReadOnlyList<string> Warnings,
    PatchEncryptionResult? PatchEncryption = null, int ImageCount = 0, int KeptImages = 0, int KeyLines = 0);

/// <summary>
/// <c>vnt unpack</c>: extracts the game's scripts and interface images into <c>raw/</c> and reads their text into
/// <c>store/</c>. Both folders are prepared next to the old ones and only swapped in when everything succeeded.
/// </summary>
public sealed class Unpacker
{
    private readonly EngineRegistry _engines;

    public Unpacker(EngineRegistry engines)
    {
        _engines = engines;
    }

    /// <summary>What was extracted into the staging folder.</summary>
    /// <param name="Unreplaceable">Files the game finds before any patch (see <see cref="IEngine.IsReplaceable"/>).</param>
    /// <param name="Images">Interface images, by path.</param>
    private sealed record Extracted(int SourceCount, List<string> Files, HashSet<string> Unreplaceable, List<string> Images);

    public async Task<UnpackResult> RunAsync(Project project, UnpackOptions options, CancellationToken cancellationToken)
    {
        IEngine engine = _engines.Get(project.Config.Engine);
        var warnings = new List<string>();
        if (engine.ScriptFormats.Count == 0)
        {
            warnings.Add($"Reading {engine.DisplayName} scripts isn't implemented yet, so no text can be found.");
        }

        string rawStaging = project.RawDirectory + ".tmp";
        string storeStaging = project.StoreDirectory + ".tmp";
        FileSystem.DeleteDirectory(rawStaging);
        FileSystem.DeleteDirectory(storeStaging);
        Directory.CreateDirectory(rawStaging);
        Directory.CreateDirectory(storeStaging);

        try
        {
            Extracted extracted = options.FromFolder is { } folder
                ? CopyFromFolder(engine, folder, rawStaging, options.AllFiles, warnings, cancellationToken)
                : await ExtractArchivesAsync(engine, project, rawStaging, options.AllFiles, warnings, cancellationToken);

            ScriptsRead read = await ReadScriptsAsync(engine, project, extracted, rawStaging, storeStaging, warnings, cancellationToken);
            if (read.Units == 0)
            {
                int scriptFiles = extracted.Files.Count(path => IsScript(engine, path));
                warnings.Add(scriptFiles == 0
                    ? "None of the game's files is a script vnt can read, so there's no text to translate. " +
                      "Run 'vnt inspect' to see which script types the game uses."
                    : $"The {scriptFiles:N0} scripts hold no text vnt recognizes. Run 'vnt inspect' to see which script types the game uses.");
            }

            (int images, int keptImages) = await ReadImagesAsync(engine, project, extracted.Images, rawStaging, storeStaging, warnings, cancellationToken);

            FileSystem.ReplaceDirectory(rawStaging, project.RawDirectory);
            FileSystem.ReplaceDirectory(storeStaging, project.StoreDirectory);

            // Games that decrypt every archive also decrypt our patch. The engine may know the game's keys, or extracted
            // originals show how to encrypt it.
            PatchEncryptionResult? encryption = await engine.LearnPatchEncryptionAsync(
                project.Config.GameDirectory, project.Config.PatchFileName, options.FromFolder, project.Root, cancellationToken);
            return new UnpackResult(
                extracted.SourceCount, extracted.Files.Count, read.Scripts, read.Units, read.Kept, warnings, encryption,
                images, keptImages, read.KeyLines);
        }
        catch
        {
            FileSystem.DeleteDirectory(rawStaging);
            FileSystem.DeleteDirectory(storeStaging);
            throw;
        }
    }

    private static bool IsScript(IEngine engine, string path) => engine.ScriptFormats.Any(f => f.CanHandle(path));

    private static string Shorten(string path) => path.Length <= 80 ? path : string.Concat(path.AsSpan(0, 77), "...");

    private static Extracted CopyFromFolder(
        IEngine engine, string folder, string staging, bool allFiles, List<string> warnings, CancellationToken cancellationToken)
    {
        string root = Path.GetFullPath(folder);
        if (!Directory.Exists(root))
        {
            throw new VntException($"Folder not found: {root}");
        }

        // The game finds files by their override key (for KiriKiri, the file name), so only one file per key can be
        // patched. Unlike archives, a folder has no load order: the first path in sorted order wins.
        var files = new List<string>();
        var images = new List<string>();
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        var repeated = new List<(string Path, string Kept)>();
        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                     .Order(StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string relative = SafePaths.ToRelative(root, file);
            bool image = engine.IsUiImage(null, relative);
            if (!allFiles && !image && !IsScript(engine, relative))
            {
                continue;
            }

            string? path = SafePaths.Normalize(relative);
            if (path is null)
            {
                warnings.Add($"Skipped '{Shorten(relative)}': not a usable file path.");
                continue;
            }

            string key = engine.GetOverrideKey(path);
            if (!seen.TryAdd(key, path))
            {
                repeated.Add((path, seen[key]));
                continue;
            }

            string target = SafePaths.Combine(staging, path);
            FileSystem.EnsureParentDirectory(target);
            File.Copy(file, target);
            files.Add(path);
            if (image)
            {
                images.Add(path);
            }
        }

        if (repeated.Count > 0)
        {
            (string path, string kept) = repeated[0];
            warnings.Add(
                $"Skipped {repeated.Count:N0} {(repeated.Count == 1 ? "file" : "files")} with the same name as a file already " +
                $"used (for example '{Shorten(path)}', kept '{Shorten(kept)}'). The game finds files by name, so only one " +
                "copy of each can be used. If these are copies made by other tools, point --from-folder at a folder that " +
                "holds only the game's own files.");
        }

        return new Extracted(1, files, [], images);
    }

    private static async Task<Extracted> ExtractArchivesAsync(
        IEngine engine, Project project, string staging, bool allFiles, List<string> warnings, CancellationToken cancellationToken)
    {
        IArchiveFormat format = engine.Archive ?? throw new VntException(
            $"Reading {engine.DisplayName} archives isn't implemented yet. " +
            "Use --from-folder <dir> with files extracted by another tool.");

        string gameDirectory = project.Config.GameDirectory;
        if (!Directory.Exists(gameDirectory))
        {
            throw new VntException(
                $"The game folder wasn't found: {gameDirectory}. If the game moved, run 'vnt config game <path>'.");
        }

        IReadOnlyList<string> archives = engine.FindArchives(gameDirectory, project.Config.PatchFileName);
        if (archives.Count == 0)
        {
            throw new VntException($"No {engine.DisplayName} archives found in {gameDirectory}.");
        }

        var readers = new List<IArchiveReader>();
        try
        {
            // Later archives replace earlier entries with the same override key, like the game itself does,
            // except entries the engine says can't be replaced. Whether an image belongs to the interface is judged
            // where the game first has it: a patch may store art at its root.
            var winners = new Dictionary<string, (IArchiveReader Reader, ArchiveEntry Entry, string Path, bool Replaceable, bool Image)>(StringComparer.Ordinal);
            var first = new Dictionary<string, (string Archive, string Path)>(StringComparer.Ordinal);
            foreach (string archivePath in archives)
            {
                IArchiveReader reader = format.Open(archivePath, project.Root);
                readers.Add(reader);
                foreach (ArchiveEntry entry in reader.Entries)
                {
                    bool script = IsScript(engine, entry.Path);
                    string? path = SafePaths.Normalize(entry.Path);
                    if (path is null)
                    {
                        if (allFiles || script)
                        {
                            warnings.Add($"Skipped '{Shorten(entry.Path)}' in {Path.GetFileName(archivePath)}: not a usable file path.");
                        }

                        continue;
                    }

                    string key = engine.GetOverrideKey(path);
                    if (!first.TryGetValue(key, out (string Archive, string Path) origin))
                    {
                        origin = (archivePath, path);
                        first[key] = origin;
                    }

                    bool image = engine.IsUiImage(origin.Archive, origin.Path);
                    if (!allFiles && !script && !image)
                    {
                        continue;
                    }

                    if (winners.TryGetValue(key, out var earlier) && !earlier.Replaceable)
                    {
                        continue;
                    }

                    winners[key] = (reader, entry, path, engine.IsReplaceable(archivePath, path), image);
                }
            }

            var files = new List<string>(winners.Count);
            var unreplaceable = new HashSet<string>(StringComparer.Ordinal);
            var images = new List<string>();
            foreach ((IArchiveReader reader, ArchiveEntry entry, string path, bool replaceable, bool image) in winners.Values)
            {
                // An image the patch can't replace is no use to edit.
                bool editable = image && replaceable;
                if (!allFiles && !editable && !IsScript(engine, path))
                {
                    continue;
                }

                string target = SafePaths.Combine(staging, path);
                FileSystem.EnsureParentDirectory(target);
                await using (FileStream output = File.Create(target))
                {
                    await reader.ExtractAsync(entry, output, cancellationToken);
                }

                files.Add(path);
                if (!replaceable)
                {
                    unreplaceable.Add(path);
                }

                if (editable)
                {
                    images.Add(path);
                }
            }

            return new Extracted(archives.Count, files, unreplaceable, images);
        }
        finally
        {
            foreach (IArchiveReader reader in readers)
            {
                reader.Dispose();
            }
        }
    }

    private sealed record ScriptsRead(int Scripts, int Units, int Kept, int KeyLines);

    private static async Task<ScriptsRead> ReadScriptsAsync(
        IEngine engine,
        Project project,
        Extracted extracted,
        string rawStaging,
        string storeStaging,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        int scripts = 0, units = 0, kept = 0, keyLines = 0;
        GameProfile profile = project.Profile;
        var found = new List<(string Path, IScriptFormat Format)>();
        foreach (string path in extracted.Files.Order(StringComparer.Ordinal))
        {
            if (engine.ScriptFormats.FirstOrDefault(f => f.CanHandle(path)) is { } scriptFormat)
            {
                found.Add((path, scriptFormat));
            }
        }

        Dictionary<string, HashSet<string>> keys = await FindLookupKeysAsync(found, rawStaging, cancellationToken);
        bool keysShown = await AnyShowsKeysAsync(found, rawStaging, cancellationToken);

        foreach ((string path, IScriptFormat format) in found)
        {
            if (format.HasShownKeys && !keysShown)
            {
                continue; // No script draws these names, so their translations would never be seen.
            }

            byte[] data = await File.ReadAllBytesAsync(SafePaths.Combine(rawStaging, path), cancellationToken);
            IReadOnlyList<TextUnit> extractedUnits;
            try
            {
                extractedUnits = format.Extract(path, data, profile);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                warnings.Add($"Couldn't read the text in {path}: {ex.Message}");
                continue;
            }

            if (keys.TryGetValue(format.Id, out HashSet<string>? formatKeys) && formatKeys.Count > 0)
            {
                int before = extractedUnits.Count;
                extractedUnits = [.. extractedUnits.Where(u => !formatKeys.Contains(u.Source))];
                keyLines += before - extractedUnits.Count;
            }

            if (extractedUnits.Count == 0)
            {
                // Files the format reads but that hold no text, such as data tables, need no translation file.
                continue;
            }

            // Shown names are drawn by other scripts: their own file never goes into the patch.
            if (extracted.Unreplaceable.Contains(path) && !format.HasShownKeys)
            {
                warnings.Add(
                    $"Left out the {FileSystem.Count(extractedUnits.Count, "line")} in {path}: the game reads it before any patch, " +
                    "so a translation of it would never be seen.");
                continue;
            }

            string? duplicate = extractedUnits.GroupBy(u => u.Id).FirstOrDefault(g => g.Count() > 1)?.Key;
            if (duplicate is not null)
            {
                warnings.Add($"Couldn't read the text in {path}: the line ID '{duplicate}' appears more than once.");
                continue;
            }

            string previousPath = ScriptFiles.PathFor(project.StoreDirectory, path);
            StoreFile? previous = File.Exists(previousPath)
                ? await JsonFiles.ReadAsync(previousPath, VntJson.Context.StoreFile, cancellationToken)
                : null;
            (IReadOnlyList<TextUnit> merged, int keptHere) = CarryOverTranslations(extractedUnits, previous);

            var store = new StoreFile { Script = path, Format = format.Id, Units = merged };
            await JsonFiles.WriteAsync(ScriptFiles.PathFor(storeStaging, path), store, VntJson.Context.StoreFile, cancellationToken);

            scripts++;
            units += merged.Count;
            kept += keptHere;
        }

        return new ScriptsRead(scripts, units, kept, keyLines);
    }

    /// <summary>
    /// Every lookup key in the scripts of formats that use them (<see cref="IScriptFormat.FindLookupKeys"/>), by
    /// format. A key in one script can belong to text shown by another, so all are read before any lines.
    /// </summary>
    private static async Task<Dictionary<string, HashSet<string>>> FindLookupKeysAsync(
        List<(string Path, IScriptFormat Format)> scripts, string rawStaging, CancellationToken cancellationToken)
    {
        var keys = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach ((string path, IScriptFormat format) in scripts.Where(s => s.Format.UsesLookupKeys))
        {
            byte[] data = await File.ReadAllBytesAsync(SafePaths.Combine(rawStaging, path), cancellationToken);
            IReadOnlyCollection<string> found;
            try
            {
                found = format.FindLookupKeys(path, data);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                continue; // Extract reports the script as unreadable.
            }

            if (!keys.TryGetValue(format.Id, out HashSet<string>? set))
            {
                keys[format.Id] = set = new HashSet<string>(StringComparer.Ordinal);
            }

            set.UnionWith(found);
        }

        return keys;
    }

    /// <summary>
    /// Whether any script draws the names of a <see cref="IScriptFormat.HasShownKeys"/> format
    /// (<see cref="IScriptFormat.ShowsKeys"/>), when the game has such names at all.
    /// </summary>
    private static async Task<bool> AnyShowsKeysAsync(
        List<(string Path, IScriptFormat Format)> scripts, string rawStaging, CancellationToken cancellationToken)
    {
        if (!scripts.Any(s => s.Format.HasShownKeys))
        {
            return false;
        }

        foreach ((string path, IScriptFormat format) in scripts.Where(s => s.Format.CanShowKeys))
        {
            byte[] data = await File.ReadAllBytesAsync(SafePaths.Combine(rawStaging, path), cancellationToken);
            try
            {
                if (format.ShowsKeys(path, data))
                {
                    return true;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Extract reports the script as unreadable.
            }
        }

        return false;
    }

    /// <summary>
    /// Lists the interface images in <c>store/images.json</c> with their format and size, and carries over edited
    /// copies imported before, as long as the game's original is the same as when they were imported. An image in one
    /// of the engine's own formats is listed as the pictures it holds, each written as a PNG into
    /// <c>store/originals</c>.
    /// </summary>
    private static async Task<(int Images, int Kept)> ReadImagesAsync(
        IEngine engine, Project project, List<string> paths, string rawStaging, string storeStaging, List<string> warnings,
        CancellationToken cancellationToken)
    {
        var entries = new List<ImageEntry>(paths.Count);
        var unreadable = new List<string>();
        var damaged = new List<(string Path, string Reason)>();
        var changed = new List<string>();
        int kept = 0;

        // Carries over the imported edit of an image whose original is the same as before.
        void CarryOver(ImageEntry entry, string original)
        {
            string edit = ImageFiles.EditPath(project.StoreDirectory, entry.Path);
            if (!File.Exists(edit))
            {
                return;
            }

            string oldOriginal = ImageFiles.OriginalPath(project, entry);
            if (File.Exists(oldOriginal) && ImageFiles.SamePicture(oldOriginal, original, entry))
            {
                string target = ImageFiles.EditPath(storeStaging, entry.Path);
                FileSystem.EnsureParentDirectory(target);
                File.Copy(edit, target);
                kept++;
            }
            else
            {
                changed.Add(entry.Path);
            }
        }

        foreach (string path in paths.Order(StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string raw = SafePaths.Combine(rawStaging, path);
            byte[] data = await File.ReadAllBytesAsync(raw, cancellationToken);
            if (engine.ImageContainers.FirstOrDefault(f => f.CanHandle(path)) is { } format)
            {
                // Every picture is read before any is listed, so a damaged file is left out as a whole.
                var pictures = new List<(ImageEntry Entry, RgbaImage Picture)>();
                try
                {
                    IImageContainer container = format.Open(data);
                    foreach (string name in container.Pictures)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        RgbaImage picture = container.Decode(name);
                        pictures.Add((new ImageEntry(ImageEntry.PicturePath(path, name), "png", picture.Width, picture.Height, path, name), picture));
                    }
                }
                catch (InvalidDataException ex)
                {
                    damaged.Add((path, ex.Message));
                    continue;
                }

                foreach ((ImageEntry entry, RgbaImage picture) in pictures)
                {
                    string original = ImageFiles.OriginalPath(rawStaging, storeStaging, entry);
                    FileSystem.EnsureParentDirectory(original);
                    await File.WriteAllBytesAsync(original, Png.Encode(picture), cancellationToken);
                    entries.Add(entry);
                    CarryOver(entry, original);
                }

                continue;
            }

            ImageInfo? info = ImageInfo.Read(data);
            if (info is null)
            {
                unreadable.Add(path);
                continue;
            }

            var image = new ImageEntry(path, info.Format, info.Width, info.Height);
            entries.Add(image);
            CarryOver(image, raw);
        }

        if (unreadable.Count > 0)
        {
            warnings.Add(
                $"Left out {FileSystem.Count(unreadable.Count, "image")} that {(unreadable.Count == 1 ? "isn't" : "aren't")} " +
                $"a PNG, JPEG or BMP file vnt can read, for example {Shorten(unreadable[0])}.");
        }

        if (damaged.Count > 0)
        {
            warnings.Add(
                $"Left out the pictures in {FileSystem.Count(damaged.Count, "image file")} vnt couldn't read, for example " +
                $"{Shorten(damaged[0].Path)}: {damaged[0].Reason}.");
        }

        if (changed.Count > 0)
        {
            warnings.Add(
                $"The game's {FileSystem.Count(changed.Count, "image")} changed since your edited {(changed.Count == 1 ? "copy was" : "copies were")} " +
                $"imported, for example {Shorten(changed[0])}. Check the copies in translation{Path.DirectorySeparatorChar}{ImageFiles.FolderName} " +
                "against the new originals, then run 'vnt import'.");
        }

        if (entries.Count > 0)
        {
            await JsonFiles.WriteAsync(
                Path.Combine(storeStaging, ImageFiles.ListFileName), new ImagesFile { Images = entries }, VntJson.Context.ImagesFile, cancellationToken);
        }

        return (entries.Count, kept);
    }

    /// <summary>Keeps imported translations for lines whose ID and Japanese are unchanged.</summary>
    internal static (IReadOnlyList<TextUnit> Units, int Kept) CarryOverTranslations(
        IReadOnlyList<TextUnit> extracted, StoreFile? previous)
    {
        if (previous is null)
        {
            return (extracted, 0);
        }

        Dictionary<string, TextUnit> old = previous.Units
            .GroupBy(u => u.Id)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        int kept = 0;
        var units = new List<TextUnit>(extracted.Count);
        foreach (TextUnit unit in extracted)
        {
            if (old.TryGetValue(unit.Id, out TextUnit? before) && before.Source == unit.Source && before.IsTranslated)
            {
                units.Add(unit with { Translation = before.Translation, Status = before.Status, Origin = before.Origin });
                kept++;
            }
            else
            {
                units.Add(unit);
            }
        }

        return (units, kept);
    }
}
