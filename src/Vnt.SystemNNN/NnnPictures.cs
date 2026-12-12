using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Images;
using Vnt.Core.Pipeline;
using Vnt.SystemNNN.Gpk;
using Vnt.SystemNNN.Spt;

namespace Vnt.SystemNNN;

/// <summary>
/// SystemNNN's pictures: packs of an index and pictures (<see cref="GpkPack"/>) in the game's <c>dwq</c> folder. In the
/// game folder's file list (<see cref="NnnFiles"/>) each pack is a folder of pictures named after its <c>.gpk</c>, such
/// as <c>dwq/sys0.gpk/ta_md7_title01.png</c>. A picture is offered as the file it's stored as, a PNG, JPEG or BMP;
/// those stored with a mask can't be read yet. A patch rebuilds each pack with its edited pictures, each kept in its
/// own format, and the pack's index with it.
/// </summary>
internal static class NnnPictures
{
    /// <summary>The folder of the packs.</summary>
    public const string Folder = "dwq";

    public const string PackExtension = ".gpk";

    public const string IndexExtension = ".gtb";

    /// <summary>A picture in a pack, as a file of the game folder.</summary>
    /// <param name="Path">
    /// Its path in the game folder's file list, such as <c>dwq/sys0.gpk/ta_md7_title01.png</c>; without an extension
    /// for a kind vnt can't read yet.
    /// </param>
    /// <param name="Size">The size of its file: the entry's data, without the header.</param>
    /// <param name="Pack">The pack's path, such as <c>dwq/sys0.gpk</c>.</param>
    /// <param name="Source">The file it's read from: the pack, or its <c>.BAK</c> while a patch is installed.</param>
    /// <param name="DataOffset">Where its file starts in <paramref name="Source"/>.</param>
    internal sealed record PackPicture(string Path, long Size, string Pack, string Name, GpkKind Kind, string Source, long DataOffset)
        : ArchiveEntry(Path, Size)
    {
        /// <summary>Whether vnt can offer it for editing (see <see cref="GpkHeader.Extension"/>).</summary>
        public bool Offered => System.IO.Path.HasExtension(Path);
    }

    /// <summary>A pack of the game folder with its pictures, or the reason vnt can't read it.</summary>
    /// <param name="Path">Such as <c>dwq/sys0.gpk</c>.</param>
    internal sealed record PackListing(string Path, IReadOnlyList<PackPicture> Pictures, string? Problem);

    /// <summary>
    /// The packs in the game's <c>dwq</c> folder, by name, each with its pictures, read from the originals (a file's
    /// <c>.BAK</c> while a patch is installed). Of two pictures with the same name, ignoring case, the first is listed.
    /// </summary>
    public static List<PackListing> ReadPacks(string gameDirectory)
    {
        var packs = new List<PackListing>();
        string folder = Path.Combine(gameDirectory, Folder);
        if (!Directory.Exists(folder))
        {
            return packs;
        }

        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(folder))
        {
            string name = Path.GetFileName(file);
            if (name.EndsWith(Installer.BakSuffix, StringComparison.OrdinalIgnoreCase))
            {
                name = name[..^Installer.BakSuffix.Length];
            }

            if (name.EndsWith(IndexExtension, StringComparison.OrdinalIgnoreCase))
            {
                names.Add(name[..^IndexExtension.Length]);
            }
        }

        foreach (string name in names)
        {
            string pack = $"{Folder}/{name}{PackExtension}";
            string? index = Original(gameDirectory, $"{Folder}/{name}{IndexExtension}");
            string? source = Original(gameDirectory, pack);
            if (index is null || source is null)
            {
                packs.Add(new PackListing(pack, [], $"{name}{PackExtension} is missing"));
                continue;
            }

            try
            {
                packs.Add(new PackListing(pack, ReadPictures(pack, File.ReadAllBytes(index), source), null));
            }
            catch (InvalidDataException ex)
            {
                packs.Add(new PackListing(pack, [], ex.Message));
            }
        }

        return packs;
    }

    /// <summary>The pictures of one pack, from its index and the pack file.</summary>
    private static List<PackPicture> ReadPictures(string pack, byte[] index, string source)
    {
        using FileStream stream = File.OpenRead(source);
        GpkPack contents = GpkPack.Read(index, stream.Length);
        var pictures = new List<PackPicture>(contents.Entries.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (GpkEntry entry in contents.Entries)
        {
            GpkHeader header = GpkPack.ReadHeader(stream, entry);
            if (!seen.Add(entry.Name))
            {
                continue;
            }

            (long start, long length) = header.Extension is null
                ? (GpkHeader.Size, entry.Length - GpkHeader.Size)
                : header.Data(entry.Length);
            pictures.Add(new PackPicture(
                $"{pack}/{entry.Name}{header.Extension}", length, pack, entry.Name, header.Kind, source, entry.Offset + start));
        }

        return pictures;
    }

    /// <summary>The pack a picture's path is in, such as <c>dwq/sys0.gpk</c> for <c>dwq/sys0.gpk/ta_md7_title01.png</c>, or null for any other file.</summary>
    public static string? PackOf(string path)
    {
        int slash = path.LastIndexOf('/');
        if (slash <= Folder.Length)
        {
            return null;
        }

        string pack = path[..slash];
        return pack.StartsWith(Folder + "/", StringComparison.OrdinalIgnoreCase)
            && pack.EndsWith(PackExtension, StringComparison.OrdinalIgnoreCase)
            && pack.IndexOf('/', Folder.Length + 1) < 0
            ? pack
            : null;
    }

    /// <summary>
    /// Whether a picture belongs to the game's interface, where text a translation should replace may be drawn:
    /// <list type="bullet">
    /// <item><b>Every picture of the system pack</b> (<c>sys0</c>): menus, buttons, dialogs, the settings, save and
    /// load screens, notices, and the letters and effects they use.</item>
    /// <item><b>Pictures in other packs that the interface names</b> (<paramref name="named"/>, see
    /// <see cref="NamedByTheInterface"/>), such as the settings and save screens' backgrounds in <c>bg0</c>.</item>
    /// </list>
    /// The other packs hold story art: backgrounds, event pictures, sprites and thumbnails.
    /// </summary>
    public static bool IsInterface(string pack, string name, IReadOnlySet<string> named) =>
        IsSystemPack(pack) || named.Contains(name);

    /// <summary>A pack named <c>sys…</c>, which holds the system's pictures.</summary>
    public static bool IsSystemPack(string pack) =>
        Path.GetFileName(pack).StartsWith("sys", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The picture names the interface uses: the words of every settings file (<c>init2\*.fxf</c>), such as
    /// <c>ta_md7_configbtn1_01</c> or <c>sys\bg_md7_warning01</c> without its folder, and the symbols of the back
    /// scripts they name (<c>backScriptName</c>), which draw the screens' backgrounds: MinDeaD BlooD's
    /// <c>md7_backscript</c> loads <c>bg_md7_config1</c> for the settings screen. Case is ignored.
    /// </summary>
    public static IReadOnlySet<string> NamedByTheInterface(string gameDirectory)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var backScripts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<NnnFiles.FileEntry> files = NnnFiles.List(gameDirectory);
        foreach (NnnFiles.FileEntry file in files.Where(f => f.Path.StartsWith("init2/", StringComparison.Ordinal) || f.Path.StartsWith("init/", StringComparison.Ordinal)))
        {
            NnnSettings settings = NnnSettings.Read(File.ReadAllBytes(file.Source), NnnSettings.IsScrambled(file.Path));
            foreach ((string key, string value) in settings.Entries())
            {
                string[] words = value.Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries);
                names.UnionWith(words.Select(WithoutFolder));
                if (key.Equals("backScriptName", StringComparison.OrdinalIgnoreCase) && words.Length > 0)
                {
                    backScripts.Add($"{SystemNNNEngine.ScriptFolder}/{words[0]}.spt");
                }
            }
        }

        foreach (NnnFiles.FileEntry file in files.Where(f => backScripts.Contains(f.Path)))
        {
            try
            {
                names.UnionWith(SptFile.Read(File.ReadAllBytes(file.Source)).Symbols.Select(s => WithoutFolder(NnnText.Decode(s))));
            }
            catch (VntException)
            {
                // A script vnt can't read names no pictures; unpack reports the script itself.
            }
        }

        return names;
    }

    /// <summary>
    /// Builds a pack with edited pictures (<paramref name="files"/>, at paths such as
    /// <c>dwq/sys0.gpk/ta_md7_title01.png</c>) in place of the originals at <paramref name="outputPath"/>, from the
    /// original pack and its index, and writes the new index beside it. Each picture must be in the format it's stored
    /// in. Returns the index's file name as the build's companion: it changes with the pack.
    /// </summary>
    public static async Task<ArchiveBuildResult> BuildPackAsync(
        string outputPath, string pack, IReadOnlyList<PackFile> files, string originalPack, CancellationToken cancellationToken)
    {
        string indexName = Path.GetFileNameWithoutExtension(pack) + IndexExtension;
        string gameFolder = Path.GetDirectoryName(Path.GetFullPath(originalPack))!;
        string originalIndex = Path.Combine(gameFolder, indexName + Installer.BakSuffix);
        if (!File.Exists(originalIndex))
        {
            originalIndex = Path.Combine(gameFolder, indexName);
        }

        if (!File.Exists(originalIndex))
        {
            throw new VntException($"{Folder}/{indexName} is missing from {gameFolder}, so the patch can't rebuild {pack}.");
        }

        await using FileStream original = File.OpenRead(originalPack);
        GpkPack contents;
        try
        {
            contents = GpkPack.Read(await File.ReadAllBytesAsync(originalIndex, cancellationToken), original.Length);
        }
        catch (InvalidDataException ex)
        {
            throw new VntException($"Couldn't read {pack}: {ex.Message}.");
        }

        var byName = new Dictionary<string, GpkEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (GpkEntry entry in contents.Entries)
        {
            byName.TryAdd(entry.Name, entry);
        }

        var replacements = new Dictionary<int, byte[]>();
        foreach (PackFile file in files)
        {
            if (!string.Equals(PackOf(file.EntryPath), pack, StringComparison.OrdinalIgnoreCase))
            {
                throw new VntException($"{file.EntryPath} isn't a picture of {pack}.");
            }

            string fileName = file.EntryPath[(pack.Length + 1)..];
            if (!byName.TryGetValue(Path.GetFileNameWithoutExtension(fileName), out GpkEntry? entry))
            {
                throw new VntException($"{pack} has no picture named {Path.GetFileNameWithoutExtension(fileName)}.");
            }

            GpkHeader header;
            try
            {
                header = GpkPack.ReadHeader(original, entry);
            }
            catch (InvalidDataException ex)
            {
                throw new VntException($"Couldn't read {entry.Name} in {pack}: {ex.Message}.");
            }

            if (header.Extension is null || header.Format is null || !header.Extension.Equals(Path.GetExtension(fileName), StringComparison.OrdinalIgnoreCase))
            {
                throw new VntException($"{pack} doesn't store {entry.Name} as a {Path.GetExtension(fileName).TrimStart('.').ToUpperInvariant()} file.");
            }

            byte[] data = await File.ReadAllBytesAsync(file.SourcePath, cancellationToken);
            ImageInfo info = ImageInfo.Read(data) is { } read && read.Format == header.Format
                ? read
                : throw new VntException($"The edited {file.EntryPath} isn't a {header.Format.ToUpperInvariant()} file, which is what {pack} stores there.");
            replacements[entry.Index] = [.. header.WithPicture(data.Length, info.Width, info.Height), .. data];
        }

        byte[] index;
        await using (FileStream output = File.Create(outputPath))
        {
            try
            {
                index = await contents.WriteAsync(original, replacements, output, cancellationToken);
            }
            catch (InvalidDataException ex)
            {
                throw new VntException($"Couldn't rebuild {pack}: {ex.Message}.");
            }
        }

        await File.WriteAllBytesAsync(Path.Combine(Path.GetDirectoryName(outputPath)!, indexName), index, cancellationToken);
        return new ArchiveBuildResult(Companions: [indexName]);
    }

    /// <summary>The file a game file is read from: its <c>.BAK</c> while a patch is installed, else itself; null when neither is there.</summary>
    private static string? Original(string gameDirectory, string path)
    {
        string file = Path.Combine(gameDirectory, path.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(file + Installer.BakSuffix) ? file + Installer.BakSuffix : File.Exists(file) ? file : null;
    }

    private static string WithoutFolder(string word) => word[(word.LastIndexOfAny(['\\', '/']) + 1)..];
}
