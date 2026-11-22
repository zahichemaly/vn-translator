namespace Vnt.Core.Engines;

/// <summary>Reads and builds one archive format, such as XP3.</summary>
public interface IArchiveFormat
{
    IArchiveReader Open(string archivePath);

    /// <summary>Builds an archive containing <paramref name="files"/>. Replaces <paramref name="outputPath"/> if it exists.</summary>
    Task BuildAsync(string outputPath, IReadOnlyList<PackFile> files, CancellationToken cancellationToken);
}

/// <summary>An open archive.</summary>
public interface IArchiveReader : IDisposable
{
    IReadOnlyList<ArchiveEntry> Entries { get; }

    Task ExtractAsync(ArchiveEntry entry, Stream destination, CancellationToken cancellationToken);
}

/// <summary>A file inside an archive. Formats can derive from this to keep their own data, such as offsets.</summary>
public record ArchiveEntry(string Path, long Size);

/// <summary>A file to put into an archive at <see cref="EntryPath"/>, read from <see cref="SourcePath"/>.</summary>
public sealed record PackFile(string EntryPath, string SourcePath);
