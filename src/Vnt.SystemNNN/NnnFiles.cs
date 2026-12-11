using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Pipeline;

namespace Vnt.SystemNNN;

/// <summary>
/// SystemNNN keeps its scripts, settings and lists as loose files, so the game folder plays the part of the one
/// archive: <see cref="Open(string)"/> lists the files vnt reads, by their path in the game folder
/// (<c>spt/a01.spt</c>). While a patch is installed, a file's original is its <c>.BAK</c>, and that is what's read.
/// <para>
/// A patch replaces each changed file by itself (<see cref="PatchKind.ReplacesArchive"/>, one "archive" per file), so
/// <see cref="BuildAsync"/> writes a single file.
/// </para>
/// </summary>
internal sealed class NnnFiles : IArchiveFormat
{
    /// <summary>The folders vnt reads, and the extensions of the files it reads in each.</summary>
    internal static readonly (string Folder, string[] Extensions)[] Folders =
    [
        ("spt", [".spt", ".xtx"]),
        ("init2", [".fxf"]),
        ("init", [".xtx"]),
        ("nya", [".xtx"]),
    ];

    public IArchiveReader Open(string archivePath) => new Reader(archivePath);

    public async Task<ArchiveBuildResult> BuildAsync(
        string outputPath, IReadOnlyList<PackFile> files, string? originalArchive, string projectDirectory, CancellationToken cancellationToken)
    {
        if (files.Count != 1)
        {
            throw new VntException($"A SystemNNN patch replaces one file at a time, not {files.Count}.");
        }

        await using FileStream source = File.OpenRead(files[0].SourcePath);
        await using FileStream output = File.Create(outputPath);
        await source.CopyToAsync(output, cancellationToken);
        return new ArchiveBuildResult();
    }

    /// <summary>The files of the game folder vnt reads, with the file each is read from.</summary>
    internal static List<FileEntry> List(string gameDirectory)
    {
        var entries = new List<FileEntry>();
        foreach ((string folder, string[] extensions) in Folders)
        {
            string directory = Path.Combine(gameDirectory, folder);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in Directory.EnumerateFiles(directory))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith(Installer.BakSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    name = name[..^Installer.BakSuffix.Length];
                }

                if (extensions.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
                {
                    names.Add(name);
                }
            }

            foreach (string name in names)
            {
                string original = Path.Combine(directory, name + Installer.BakSuffix);
                string source = File.Exists(original) ? original : Path.Combine(directory, name);
                entries.Add(new FileEntry($"{folder}/{name}", new FileInfo(source).Length, source));
            }
        }

        return entries;
    }

    /// <summary>A file of the game folder: its path there, and the file it's read from (its <c>.BAK</c> while installed).</summary>
    internal sealed record FileEntry(string Path, long Size, string Source) : ArchiveEntry(Path, Size);

    private sealed class Reader(string gameDirectory) : IArchiveReader
    {
        public IReadOnlyList<ArchiveEntry> Entries { get; } = List(gameDirectory);

        public async Task ExtractAsync(ArchiveEntry entry, Stream destination, CancellationToken cancellationToken)
        {
            await using FileStream source = File.OpenRead(((FileEntry)entry).Source);
            await source.CopyToAsync(destination, cancellationToken);
        }

        public void Dispose()
        {
        }
    }
}
