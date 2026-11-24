using System.Buffers.Binary;
using Vnt.Core;
using Vnt.Core.Engines;

namespace Vnt.ShiinaRio.Warc;

/// <summary>
/// Reads WARC 1.7 archives (Shiina Rio): the header, the encrypted index, and the contents of entries, raw or
/// YPK-compressed. Encrypted contents need the game's own keys (<see cref="Scheme"/>), which the engine finds in the
/// game's executable; without them, files from GARbro come in through <c>unpack --from-folder</c> instead.
/// </summary>
public sealed class WarcReader : IArchiveReader
{
    private const int BufferSize = 81920;

    private readonly FileStream _stream;
    private readonly string _name;

    private WarcReader(string path, FileStream stream)
    {
        ArchivePath = path;
        _stream = stream;
        _name = Path.GetFileName(path);

        Span<byte> header = stackalloc byte[WarcFormat.HeaderSize];
        if (stream.Length < WarcFormat.HeaderSize || stream.Read(header) != header.Length
            || WarcFormat.ReadVersion(header) is not { } version)
        {
            throw new VntException($"{_name} isn't a WARC archive.");
        }

        Version = version;
        Magic = header[..8].ToArray();
        if (version != WarcFormat.SupportedVersion)
        {
            throw new VntException(
                $"{_name} is a WARC {version / 100}.{version / 10 % 10} archive; vnt reads only WARC 1.7 so far.");
        }

        IndexOffset = BinaryPrimitives.ReadUInt32LittleEndian(header[8..]) ^ WarcFormat.IndexOffsetKey;
        if (IndexOffset < WarcFormat.HeaderSize || IndexOffset >= stream.Length)
        {
            throw new VntException($"{_name} is damaged: its index offset lies outside the file.");
        }

        var stored = new byte[(int)Math.Min(WarcIndexLayout.LargestBuffer, stream.Length - IndexOffset)];
        stream.Position = IndexOffset;
        stream.ReadExactly(stored);
        Index = WarcIndex.TryRead(stored, IndexOffset, version)
            ?? throw new VntException($"{_name}'s index can't be read: its layout isn't one vnt knows.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        WarcEntries = Index.Rows
            .Where(r => !r.IsLeftover && names.Add(r.Name))
            .Select(r => new WarcEntry(r))
            .ToList();
    }

    public string ArchivePath { get; }

    /// <summary>100 + 10 × the minor version: 170 for WARC 1.7.</summary>
    public int Version { get; }

    /// <summary>The first 8 bytes of the file, <c>WARC 1.7</c>.</summary>
    internal byte[] Magic { get; }

    public uint IndexOffset { get; }

    public WarcIndex Index { get; }

    /// <summary>The files: one per name, leftover rows left out.</summary>
    public IReadOnlyList<WarcEntry> WarcEntries { get; }

    public IReadOnlyList<ArchiveEntry> Entries => WarcEntries;

    public static WarcReader Open(string path)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize);
        try
        {
            return new WarcReader(path, stream);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>Whether the file starts with the WARC magic, without reading its index.</summary>
    public static bool IsWarc(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            Span<byte> header = stackalloc byte[8];
            return stream.Read(header) == header.Length && WarcFormat.ReadVersion(header) is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Copies everything between the header and the index: every entry as stored, leftovers included.</summary>
    internal async Task CopyDataBlockAsync(Stream destination, CancellationToken cancellationToken)
    {
        _stream.Position = WarcFormat.HeaderSize;
        long remaining = IndexOffset - WarcFormat.HeaderSize;
        var buffer = new byte[BufferSize];
        while (remaining > 0)
        {
            int read = await _stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), cancellationToken);
            if (read == 0)
            {
                throw new VntException($"{_name} ended early, so the archive is damaged.");
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            remaining -= read;
        }
    }

    /// <summary>The game's own keys for encrypted entries, when the engine found them; null otherwise.</summary>
    public WarcScheme? Scheme { get; internal set; }

    /// <summary>The entry's bytes as stored in the archive, tag included.</summary>
    public async Task<byte[]> ReadStoredAsync(WarcRow row, CancellationToken cancellationToken)
    {
        var stored = new byte[CheckPlacement(row)];
        _stream.Position = row.Offset;
        await _stream.ReadExactlyAsync(stored, cancellationToken);
        return stored;
    }

    /// <summary>The entry's bytes as stored in the archive, read synchronously (for the key search).</summary>
    internal byte[] ReadStored(WarcRow row)
    {
        var stored = new byte[CheckPlacement(row)];
        _stream.Position = row.Offset;
        _stream.ReadExactly(stored);
        return stored;
    }

    public async Task ExtractAsync(ArchiveEntry entry, Stream destination, CancellationToken cancellationToken)
    {
        WarcRow row = entry is WarcEntry warc
            ? warc.Row
            : throw new ArgumentException("The entry doesn't come from a WARC archive.", nameof(entry));
        if (row.UsesDecodeTable)
        {
            throw new VntException(
                $"{row.Name} in {_name} uses an extra encryption step vnt doesn't support. Extract the game's files " +
                "with GARbro and use 'vnt unpack --from-folder'.");
        }

        if (row.IsEncrypted && Scheme is null)
        {
            throw new VntException(
                $"{row.Name} in {_name} is encrypted, and vnt didn't find the game's keys in its executable. Extract " +
                "the game's files with GARbro and use 'vnt unpack --from-folder'.");
        }

        byte[] stored = await ReadStoredAsync(row, cancellationToken);
        if (row.IsEncrypted && stored.Length > WarcFormat.EntryHeaderSize)
        {
            WarcKeyCipher.DecryptEntry(stored.AsSpan(WarcFormat.EntryHeaderSize), Scheme!);
        }

        byte[] contents = Unpack(stored, row);
        await destination.WriteAsync(contents, cancellationToken);
    }

    private uint CheckPlacement(WarcRow row) =>
        (ulong)row.Offset + row.StoredSize <= (ulong)_stream.Length
            ? row.StoredSize
            : throw new VntException($"{row.Name} in {_name} lies outside the file, so the archive is damaged.");

    /// <summary>The contents of an unencrypted stored entry: YPK unpacked, or the bytes as they are.</summary>
    internal byte[] Unpack(byte[] stored, WarcRow row)
    {
        uint tag = WarcFormat.ReadTag(stored);
        byte[] contents = tag switch
        {
            WarcFormat.TagYpk => Ypk.Unpack(stored, row.UnpackedSize, $"{row.Name} in {_name}"),
            WarcFormat.TagYh1 or WarcFormat.TagYlz => throw new VntException(
                $"{row.Name} in {_name} is compressed with {WarcFormat.DescribeTag(tag)}, which vnt can't read yet."),
            _ => stored,
        };

        return contents.Length == row.UnpackedSize
            ? contents
            : throw new VntException(
                $"{row.Name} in {_name} unpacks to {contents.Length} bytes instead of {row.UnpackedSize}, so the archive is damaged.");
    }

    public void Dispose() => _stream.Dispose();
}

/// <summary>
/// The WARC format for the pipeline. Archives with encrypted entries get the game's keys from
/// <paramref name="findKeys"/>; a patch is a copy of the original archive (see <see cref="WarcWriter"/>).
/// </summary>
/// <param name="findKeys">The game's keys for an archive's folder, checked against the open archive; null to skip.</param>
public sealed class WarcArchiveFormat(Func<string, WarcReader, WarcScheme?>? findKeys = null) : IArchiveFormat
{
    public IArchiveReader Open(string archivePath)
    {
        WarcReader reader = WarcReader.Open(archivePath);
        if (findKeys is not null && reader.WarcEntries.Any(e => e.Row.IsEncrypted))
        {
            reader.Scheme = findKeys(Path.GetDirectoryName(Path.GetFullPath(archivePath))!, reader);
        }

        return reader;
    }

    public async Task<ArchiveBuildResult> BuildAsync(
        string outputPath, IReadOnlyList<PackFile> files, string? originalArchive, string projectDirectory, CancellationToken cancellationToken)
    {
        if (originalArchive is null)
        {
            throw new VntException("A Shiina Rio patch is built from the game's original archive, and none was given.");
        }

        await WarcWriter.WriteAsync(originalArchive, outputPath, files, cancellationToken);
        return new ArchiveBuildResult();
    }
}
