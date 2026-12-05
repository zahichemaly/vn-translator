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

    private static readonly VntFix ExtractWithGarbro = new(
        VntFixAction.UnpackFromFolder, "Extract the game's files with GARbro and use 'vnt unpack --from-folder'.");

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

    /// <summary>
    /// The engine version (2500 for 2.50), when known. From 2.49, a game may use extra steps; when vnt's list of
    /// known games doesn't say which, entries they would change are refused rather than read wrong (see
    /// <see cref="WarcFormat.ReachedByExtraSteps"/>).
    /// </summary>
    public int? EngineVersion { get; internal set; }

    /// <summary>
    /// Whether vnt can't read the entry even with the game's keys: it needs a decode table vnt doesn't have, or
    /// extra steps vnt doesn't know or has no code for.
    /// </summary>
    internal bool NeedsUnsupportedSteps(WarcRow row) => Unsupported(row, () => ReadTag(row)) is not null;

    /// <summary>Why vnt can't read the entry (see <see cref="NeedsUnsupportedSteps"/>), or null when it can.</summary>
    private string? Unsupported(WarcRow row, Func<uint> tag)
    {
        KnownScheme? known = Scheme?.Known;
        if (row.UsesDecodeTable && known?.DecodeTable is null)
        {
            return $"{row.Name} in {_name} uses an extra encryption step vnt doesn't support.";
        }

        if (known?.Extra is { IsSupported: false } extra && WarcFormat.ReachedByExtraSteps(row, tag()))
        {
            return $"{row.Name} in {_name} uses an extra encryption step of {known.Title} ({extra.Variant}) that vnt " +
                   "doesn't support yet.";
        }

        if (known is null && EngineVersion >= WarcFormat.ExtraStepsVersion && WarcFormat.ReachedByExtraSteps(row, tag()))
        {
            return $"{row.Name} in {_name} uses the extra encryption of Shiina Rio 2.49 and later, and vnt doesn't " +
                   "know this game's.";
        }

        return null;
    }

    /// <summary>The entry's compression tag, read from its first 8 bytes; 0 when it has none.</summary>
    private uint ReadTag(WarcRow row)
    {
        Span<byte> header = stackalloc byte[WarcFormat.EntryHeaderSize];
        int length = (int)Math.Min(CheckPlacement(row), (uint)header.Length);
        _stream.Position = row.Offset;
        _stream.ReadExactly(header[..length]);
        return WarcFormat.ReadTag(header[..length]);
    }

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
        if (row.IsEncrypted && Scheme is null)
        {
            throw new VntException(
                $"{row.Name} in {_name} is encrypted, and vnt didn't find the game's keys in its executable.", ExtractWithGarbro);
        }

        byte[] stored = await ReadStoredAsync(row, cancellationToken);
        if (Unsupported(row, () => WarcFormat.ReadTag(stored)) is { } reason)
        {
            throw new VntException(reason, ExtractWithGarbro);
        }

        await destination.WriteAsync(Decode(stored, row), cancellationToken);
    }

    /// <summary>
    /// The entry's contents, in the engine's order: the game's keys, the first extra step and the decode table
    /// before unpacking; after it (compressed entries only), the decode table and the second extra step.
    /// </summary>
    private byte[] Decode(byte[] stored, WarcRow row)
    {
        KnownScheme? known = Scheme?.Known;
        if (stored.Length > WarcFormat.EntryHeaderSize)
        {
            Span<byte> payload = stored.AsSpan(WarcFormat.EntryHeaderSize);
            if (row.IsEncrypted)
            {
                WarcKeyCipher.DecryptEntry(payload, Scheme!);
            }

            known?.Extra?.BeforeUnpacking(payload);
            if ((row.Flags & WarcFormat.DecodeBeforeUnpacking) != 0)
            {
                WarcDecodeTable.Apply(payload, known!.DecodeTable!);
            }
        }

        byte[] contents = Unpack(stored, row);
        if (stored.Length > WarcFormat.EntryHeaderSize && WarcFormat.ReadTag(stored) == WarcFormat.TagYpk)
        {
            if ((row.Flags & WarcFormat.DecodeAfterUnpacking) != 0)
            {
                WarcDecodeTable.Apply(contents, known!.DecodeTable!);
            }

            known?.Extra?.AfterUnpacking(contents);
        }

        return contents;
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
/// <param name="engineVersion">The engine version for an archive's folder (from RIO.INI), when known.</param>
public sealed class WarcArchiveFormat(
    Func<string, WarcReader, WarcScheme?>? findKeys = null, Func<string, int?>? engineVersion = null) : IArchiveFormat
{
    public IArchiveReader Open(string archivePath)
    {
        WarcReader reader = WarcReader.Open(archivePath);
        string directory = Path.GetDirectoryName(Path.GetFullPath(archivePath))!;
        reader.EngineVersion = engineVersion?.Invoke(directory);
        if (findKeys is not null && reader.WarcEntries.Any(e => e.Row.IsEncrypted))
        {
            reader.Scheme = findKeys(directory, reader);
            reader.EngineVersion ??= reader.Scheme?.Version;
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

        await WarcWriter.WriteAsync(originalArchive, outputPath, files, cancellationToken, ExtraSteps(originalArchive));
        return new ArchiveBuildResult();
    }

    /// <summary>
    /// The extra steps a patch for this game must apply (engine 2.49 and later): the game applies its own to every
    /// file of a patch too, encrypted or not (checked in the sixth test game, dev-docs/games/libra.md). Null for older
    /// games and for known games without them.
    /// </summary>
    private WarcExtraStep? ExtraSteps(string originalArchive)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(originalArchive))!;
        if (!(engineVersion?.Invoke(directory) >= WarcFormat.ExtraStepsVersion))
        {
            return null;
        }

        using WarcReader original = WarcReader.Open(originalArchive);
        KnownScheme? known = findKeys?.Invoke(directory, original)?.Known;
        return known switch
        {
            null => throw new VntException(
                "vnt can't build a patch for this game: it uses the extra encryption of Shiina Rio 2.49 and later, and " +
                "vnt doesn't know this game's."),
            { Extra: { IsSupported: false } extra } => throw new VntException(
                $"vnt can't build a patch for {known.Title}: its extra encryption step ({extra.Variant}) isn't " +
                "supported yet."),
            _ => known.Extra,
        };
    }
}
