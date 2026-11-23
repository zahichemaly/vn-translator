using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;

namespace Vnt.Core.Pipeline;

/// <param name="FromFolder">Read files extracted by another tool from this folder instead of the game's archives.</param>
/// <param name="AllFiles">Extract every file, not just scripts.</param>
public sealed record UnpackOptions(string? FromFolder = null, bool AllFiles = false);

/// <param name="SourceCount">How many archives were read (1 for a folder).</param>
/// <param name="FileCount">Files written to <c>raw/</c>.</param>
/// <param name="ScriptCount">Scripts whose text was read.</param>
/// <param name="UnitCount">Translatable lines found.</param>
/// <param name="KeptTranslations">Previously imported translations carried over to the new text.</param>
/// <param name="PatchEncryption">For files from a folder: whether the patch will be encrypted to match the game.</param>
public sealed record UnpackResult(
    int SourceCount, int FileCount, int ScriptCount, int UnitCount, int KeptTranslations, IReadOnlyList<string> Warnings,
    PatchEncryptionResult? PatchEncryption = null);

/// <summary>
/// <c>vnt unpack</c>: extracts the game's files into <c>raw/</c> and reads their text into <c>store/</c>.
/// Both folders are prepared next to the old ones and only swapped in when everything succeeded.
/// </summary>
public sealed class Unpacker
{
    private readonly EngineRegistry _engines;

    public Unpacker(EngineRegistry engines)
    {
        _engines = engines;
    }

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
            (int sourceCount, List<string> files) = options.FromFolder is { } folder
                ? CopyFromFolder(engine, folder, rawStaging, options.AllFiles, warnings, cancellationToken)
                : await ExtractArchivesAsync(engine, project, rawStaging, options.AllFiles, warnings, cancellationToken);

            (int scripts, int units, int kept) = await ReadScriptsAsync(
                engine, project, files, rawStaging, storeStaging, warnings, cancellationToken);
            if (units == 0)
            {
                warnings.Add(files.Count == 0
                    ? "None of the game's files is a script vnt can read, so there's no text to translate. " +
                      "Run 'vnt inspect' to see which script types the game uses."
                    : $"The {files.Count:N0} scripts hold no text vnt recognizes. Run 'vnt inspect' to see which script types the game uses.");
            }

            FileSystem.ReplaceDirectory(rawStaging, project.RawDirectory);
            FileSystem.ReplaceDirectory(storeStaging, project.StoreDirectory);

            // Games that decrypt every archive also decrypt our patch; extracted originals show how to encrypt it.
            PatchEncryptionResult? encryption = options.FromFolder is { } extractedFolder
                ? await engine.LearnPatchEncryptionAsync(
                    project.Config.GameDirectory, project.Config.PatchFileName, extractedFolder, project.Root, cancellationToken)
                : null;
            return new UnpackResult(sourceCount, files.Count, scripts, units, kept, warnings, encryption);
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

    private static (int SourceCount, List<string> Files) CopyFromFolder(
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
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        var repeated = new List<(string Path, string Kept)>();
        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                     .Order(StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string relative = SafePaths.ToRelative(root, file);
            if (!allFiles && !IsScript(engine, relative))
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

        return (1, files);
    }

    private static async Task<(int SourceCount, List<string> Files)> ExtractArchivesAsync(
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
            // except entries the engine says can't be replaced.
            var winners = new Dictionary<string, (IArchiveReader Reader, ArchiveEntry Entry, string Path, bool Replaceable)>(StringComparer.Ordinal);
            foreach (string archivePath in archives)
            {
                IArchiveReader reader = format.Open(archivePath);
                readers.Add(reader);
                foreach (ArchiveEntry entry in reader.Entries)
                {
                    if (!allFiles && !IsScript(engine, entry.Path))
                    {
                        continue;
                    }

                    string? path = SafePaths.Normalize(entry.Path);
                    if (path is null)
                    {
                        warnings.Add($"Skipped '{Shorten(entry.Path)}' in {Path.GetFileName(archivePath)}: not a usable file path.");
                        continue;
                    }

                    string key = engine.GetOverrideKey(path);
                    if (winners.TryGetValue(key, out var earlier) && !earlier.Replaceable)
                    {
                        continue;
                    }

                    winners[key] = (reader, entry, path, engine.IsReplaceable(archivePath, path));
                }
            }

            var files = new List<string>(winners.Count);
            foreach ((IArchiveReader reader, ArchiveEntry entry, string path, _) in winners.Values)
            {
                string target = SafePaths.Combine(staging, path);
                FileSystem.EnsureParentDirectory(target);
                await using (FileStream output = File.Create(target))
                {
                    await reader.ExtractAsync(entry, output, cancellationToken);
                }

                files.Add(path);
            }

            return (archives.Count, files);
        }
        finally
        {
            foreach (IArchiveReader reader in readers)
            {
                reader.Dispose();
            }
        }
    }

    private static async Task<(int Scripts, int Units, int Kept)> ReadScriptsAsync(
        IEngine engine,
        Project project,
        List<string> files,
        string rawStaging,
        string storeStaging,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        int scripts = 0, units = 0, kept = 0;
        GameProfile profile = project.Profile;

        foreach (string path in files.Order(StringComparer.Ordinal))
        {
            IScriptFormat? format = engine.ScriptFormats.FirstOrDefault(f => f.CanHandle(path));
            if (format is null)
            {
                continue;
            }

            byte[] data = await File.ReadAllBytesAsync(SafePaths.Combine(rawStaging, path), cancellationToken);
            IReadOnlyList<TextUnit> extracted;
            try
            {
                extracted = format.Extract(path, data, profile);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                warnings.Add($"Couldn't read the text in {path}: {ex.Message}");
                continue;
            }

            if (extracted.Count == 0)
            {
                // Files the format reads but that hold no text, such as data tables, need no translation file.
                continue;
            }

            string? duplicate = extracted.GroupBy(u => u.Id).FirstOrDefault(g => g.Count() > 1)?.Key;
            if (duplicate is not null)
            {
                warnings.Add($"Couldn't read the text in {path}: the line ID '{duplicate}' appears more than once.");
                continue;
            }

            string previousPath = ScriptFiles.PathFor(project.StoreDirectory, path);
            StoreFile? previous = File.Exists(previousPath)
                ? await JsonFiles.ReadAsync(previousPath, VntJson.Context.StoreFile, cancellationToken)
                : null;
            (IReadOnlyList<TextUnit> merged, int keptHere) = CarryOverTranslations(extracted, previous);

            var store = new StoreFile { Script = path, Format = format.Id, Units = merged };
            await JsonFiles.WriteAsync(ScriptFiles.PathFor(storeStaging, path), store, VntJson.Context.StoreFile, cancellationToken);

            scripts++;
            units += merged.Count;
            kept += keptHere;
        }

        return (scripts, units, kept);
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
