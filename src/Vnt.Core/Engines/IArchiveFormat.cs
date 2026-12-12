namespace Vnt.Core.Engines;

/// <summary>Reads and builds one archive format, such as XP3.</summary>
public interface IArchiveFormat
{
    IArchiveReader Open(string archivePath);

    /// <summary>
    /// Opens one of the game's archives for a project, with the keys the project keeps for encrypted archives (see
    /// <see cref="IEngine.FindArchiveKeysAsync"/>).
    /// </summary>
    IArchiveReader Open(string archivePath, string projectDirectory) => Open(archivePath);

    /// <summary>
    /// Builds an archive containing <paramref name="files"/>. Replaces <paramref name="outputPath"/> if it exists.
    /// </summary>
    /// <param name="originalArchive">
    /// For engines whose patch replaces an archive (<see cref="PatchKind.ReplacesArchive"/>): the game's original,
    /// whose other files the patch keeps. Null for patches that are new archives.
    /// </param>
    /// <param name="projectDirectory">
    /// The project folder, where <see cref="IEngine.LearnPatchEncryptionAsync"/> keeps what's needed to encrypt the
    /// archive for games that decrypt every archive they load.
    /// </param>
    Task<ArchiveBuildResult> BuildAsync(
        string outputPath, IReadOnlyList<PackFile> files, string? originalArchive, string projectDirectory, CancellationToken cancellationToken);
}

/// <param name="Encryption">How the archive was encrypted to match the game, or null when it wasn't.</param>
/// <param name="Companions">
/// For engines whose patch replaces archives (<see cref="PatchKind.ReplacesArchive"/>): other files of the game that
/// change with the archive, which the build wrote beside it in the same folder, by file name. Such as the <c>.gtb</c>
/// index of a SystemNNN <c>.gpk</c> picture pack, which gives each picture's place in the pack. The patch replaces them
/// as it does the archive.
/// </param>
public sealed record ArchiveBuildResult(string? Encryption = null, IReadOnlyList<string>? Companions = null);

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
