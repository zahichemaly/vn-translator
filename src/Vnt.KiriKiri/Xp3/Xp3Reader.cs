using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Vnt.Core;
using Vnt.Core.Engines;

namespace Vnt.KiriKiri.Xp3;

/// <summary>
/// Reads XP3 archives: both header versions, raw or zlib-compressed indexes, files split into stored or
/// zlib-compressed segments, and Adler-32 checks. Unknown index chunks are kept but otherwise ignored. With a
/// <see cref="CxdecCipher"/>, files are decrypted after decompression, as the game does, before their check.
/// </summary>
public sealed class Xp3Reader : IArchiveReader
{
    private const int BufferSize = 81920;
    private const long MaxIndexSize = 256L * 1024 * 1024;

    private readonly FileStream _stream;
    private readonly string _name;
    private readonly CxdecCipher? _cipher;

    private Xp3Reader(string path, FileStream stream, CxdecCipher? cipher)
    {
        _stream = stream;
        _name = Path.GetFileName(path);
        _cipher = cipher;
        ArchivePath = path;

        (int version, long indexOffset) = ReadHeader();
        HeaderVersion = version;

        (bool compressed, byte[] index) = ReadIndex(indexOffset);
        IndexCompressed = compressed;

        (List<Xp3Entry> entries, SortedDictionary<string, int> otherChunks) = ParseIndex(index);
        Xp3Entries = entries;
        OtherChunks = otherChunks;
    }

    public string ArchivePath { get; }

    /// <summary>1 for the original header, 2 for the newer one with the extra header at 0x17.</summary>
    public int HeaderVersion { get; }

    public bool IndexCompressed { get; }

    public IReadOnlyList<Xp3Entry> Xp3Entries { get; }

    /// <summary>
    /// Top-level index chunks other than file entries, with how often each appears. Some games use these for
    /// hashed file names.
    /// </summary>
    public IReadOnlyDictionary<string, int> OtherChunks { get; }

    public IReadOnlyList<ArchiveEntry> Entries => Xp3Entries;

    /// <param name="cipher">The game's cxdec keys, for a game whose archives they decrypt; null to read files as stored.</param>
    public static Xp3Reader Open(string path, CxdecCipher? cipher = null)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize);
        try
        {
            return new Xp3Reader(path, stream, cipher);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>The file's contents, decrypted if the reader has a cipher, checked against its Adler-32.</summary>
    public Task ExtractAsync(ArchiveEntry entry, Stream destination, CancellationToken cancellationToken) =>
        ExtractAsync(entry, destination, asStored: false, cancellationToken);

    /// <summary>
    /// The stored bytes after decompression, neither decrypted nor checked: for an encrypted archive, the
    /// encrypted contents.
    /// </summary>
    public Task ExtractUncheckedAsync(Xp3Entry entry, Stream destination, CancellationToken cancellationToken) =>
        ExtractAsync(entry, destination, asStored: true, cancellationToken);

    private async Task ExtractAsync(ArchiveEntry entry, Stream destination, bool asStored, CancellationToken cancellationToken)
    {
        if (entry is not Xp3Entry file)
        {
            throw new ArgumentException("The entry doesn't come from an XP3 archive.", nameof(entry));
        }

        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            uint checksum = Adler32.Initial;
            long position = 0;
            CxdecCipher? cipher = asStored ? null : _cipher;
            foreach (Xp3Segment segment in file.Segments)
            {
                if (segment.Method is not (Xp3Format.MethodRaw or Xp3Format.MethodZlib))
                {
                    throw new VntException(
                        $"{file.Path} in {_name} uses an unknown compression method ({segment.Method}). The archive may be encrypted.");
                }

                if (segment.Offset < 0 || segment.PackedSize < 0 || segment.OriginalSize < 0
                    || segment.Offset > _stream.Length - segment.PackedSize)
                {
                    throw Damaged($"{file.Path} points outside the archive");
                }

                _stream.Position = segment.Offset;
                var bounded = new BoundedStream(_stream, segment.PackedSize);
                await using Stream source = segment.IsCompressed ? new ZLibStream(bounded, CompressionMode.Decompress) : bounded;

                long remaining = segment.OriginalSize;
                while (remaining > 0)
                {
                    int read;
                    try
                    {
                        read = await source.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), cancellationToken);
                    }
                    catch (InvalidDataException ex)
                    {
                        throw new VntException($"{file.Path} in {_name} can't be decompressed. The archive may be encrypted.", ex);
                    }

                    if (read == 0)
                    {
                        throw Damaged($"{file.Path} is shorter than its index says");
                    }

                    cipher?.Apply(file.Checksum, position, buffer.AsSpan(0, read));
                    checksum = Adler32.Update(checksum, buffer.AsSpan(0, read));
                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    remaining -= read;
                    position += read;
                }
            }

            if (!asStored && file.Checksum != 0 && checksum != file.Checksum)
            {
                throw new VntException(_cipher is null
                    ? $"{file.Path} in {_name} failed its checksum. The archive may be encrypted or damaged."
                    : $"{file.Path} in {_name} failed its checksum after decryption with {_cipher.Describe()}. " +
                      "The archive may be damaged, or the game changed since its keys were worked out.");
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public void Dispose() => _stream.Dispose();

    private (int Version, long IndexOffset) ReadHeader()
    {
        int headerLength = Xp3Format.Magic.Length + 8;
        Span<byte> header = stackalloc byte[headerLength];
        if (_stream.Length < headerLength || ReadAt(0, header) < headerLength
            || !header[..Xp3Format.Magic.Length].SequenceEqual(Xp3Format.Magic))
        {
            throw new VntException($"{_name} isn't an XP3 archive.");
        }

        long indexOffset = BinaryPrimitives.ReadInt64LittleEndian(header[Xp3Format.Magic.Length..]);
        if (indexOffset != Xp3Format.CushionOffset)
        {
            return (1, indexOffset);
        }

        // Version 2: a flag byte, an 8-byte size and the real index offset follow at 0x17.
        Span<byte> cushion = stackalloc byte[17];
        ReadExactly(Xp3Format.CushionOffset, cushion);
        return (2, BinaryPrimitives.ReadInt64LittleEndian(cushion[9..]));
    }

    private (bool Compressed, byte[] Index) ReadIndex(long offset)
    {
        if (offset <= 0 || offset >= _stream.Length)
        {
            throw Damaged("its index offset is out of range");
        }

        Span<byte> head = stackalloc byte[17];
        ReadExactly(offset, head[..1]);
        int flag = head[0];
        if ((flag & Xp3Format.IndexContinue) != 0)
        {
            throw new VntException($"{_name} uses a chained index, which isn't supported.");
        }

        switch (flag & Xp3Format.MethodMask)
        {
            case Xp3Format.MethodZlib:
            {
                ReadExactly(offset + 1, head[1..]);
                long packed = BinaryPrimitives.ReadInt64LittleEndian(head[1..]);
                long original = BinaryPrimitives.ReadInt64LittleEndian(head[9..]);
                if (packed <= 0 || packed > _stream.Length - offset - 17 || original < 0 || original > MaxIndexSize)
                {
                    throw Damaged("its index size is out of range");
                }

                byte[] compressed = new byte[packed];
                ReadExactly(offset + 17, compressed);
                byte[] index = new byte[original];
                try
                {
                    using var zlib = new ZLibStream(new MemoryStream(compressed), CompressionMode.Decompress);
                    zlib.ReadExactly(index);
                }
                catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
                {
                    throw new VntException($"{_name}'s index can't be decompressed. The archive may be encrypted.", ex);
                }

                return (true, index);
            }

            case Xp3Format.MethodRaw:
            {
                ReadExactly(offset + 1, head[1..9]);
                long size = BinaryPrimitives.ReadInt64LittleEndian(head[1..]);
                if (size < 0 || size > _stream.Length - offset - 9 || size > MaxIndexSize)
                {
                    throw Damaged("its index size is out of range");
                }

                byte[] index = new byte[size];
                ReadExactly(offset + 9, index);
                return (false, index);
            }

            default:
                throw new VntException(
                    $"{_name} uses an unknown index format ({flag & Xp3Format.MethodMask}). The archive may be encrypted.");
        }
    }

    private (List<Xp3Entry> Entries, SortedDictionary<string, int> OtherChunks) ParseIndex(byte[] index)
    {
        var entries = new List<Xp3Entry>();
        var other = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach ((string tag, int start, int length) in Chunks(index, 0, index.Length))
        {
            if (tag == "File")
            {
                entries.Add(ParseFile(index, start, length));
            }
            else
            {
                other[tag] = other.GetValueOrDefault(tag) + 1;
            }
        }

        return (entries, other);
    }

    private Xp3Entry ParseFile(byte[] data, int start, int length)
    {
        string? name = null;
        uint flags = 0;
        long size = 0, packed = 0;
        uint checksum = 0;
        var segments = new List<Xp3Segment>();
        var extra = new List<string>();

        foreach ((string tag, int chunkStart, int chunkLength) in Chunks(data, start, length))
        {
            ReadOnlySpan<byte> body = data.AsSpan(chunkStart, chunkLength);
            switch (tag)
            {
                case "info":
                {
                    if (body.Length < 22)
                    {
                        throw Damaged("a file entry's info is truncated");
                    }

                    flags = BinaryPrimitives.ReadUInt32LittleEndian(body);
                    size = BinaryPrimitives.ReadInt64LittleEndian(body[4..]);
                    packed = BinaryPrimitives.ReadInt64LittleEndian(body[12..]);
                    int characters = BinaryPrimitives.ReadUInt16LittleEndian(body[20..]);
                    if (22 + (characters * 2) > body.Length)
                    {
                        throw Damaged("a file name is truncated");
                    }

                    name = Encoding.Unicode.GetString(body.Slice(22, characters * 2));
                    break;
                }

                case "segm":
                    if (body.Length % 28 != 0)
                    {
                        throw Damaged("a file's segment list is truncated");
                    }

                    for (int i = 0; i < body.Length; i += 28)
                    {
                        ReadOnlySpan<byte> segment = body.Slice(i, 28);
                        segments.Add(new Xp3Segment(
                            (int)(BinaryPrimitives.ReadUInt32LittleEndian(segment) & Xp3Format.MethodMask),
                            BinaryPrimitives.ReadInt64LittleEndian(segment[4..]),
                            BinaryPrimitives.ReadInt64LittleEndian(segment[12..]),
                            BinaryPrimitives.ReadInt64LittleEndian(segment[20..])));
                    }

                    break;

                case "adlr":
                    if (body.Length >= 4)
                    {
                        checksum = BinaryPrimitives.ReadUInt32LittleEndian(body);
                    }

                    break;

                default:
                    extra.Add(tag);
                    break;
            }
        }

        if (name is null)
        {
            throw Damaged("a file entry has no name");
        }

        return new Xp3Entry(name, size, flags, packed, checksum, segments, extra);
    }

    /// <summary>Splits index data into chunks: a 4-character tag, an 8-byte length and the body.</summary>
    private List<(string Tag, int Start, int Length)> Chunks(byte[] data, int start, int length)
    {
        var chunks = new List<(string, int, int)>();
        int position = start;
        int end = start + length;
        while (position < end)
        {
            if (end - position < 12)
            {
                throw Damaged("its index is truncated");
            }

            string tag = Encoding.ASCII.GetString(data, position, 4);
            long size = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(position + 4, 8));
            if (size < 0 || size > end - position - 12)
            {
                throw Damaged($"the index chunk '{tag}' is truncated");
            }

            chunks.Add((tag, position + 12, (int)size));
            position += 12 + (int)size;
        }

        return chunks;
    }

    private int ReadAt(long position, Span<byte> buffer)
    {
        _stream.Position = position;
        return _stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
    }

    private void ReadExactly(long position, Span<byte> buffer)
    {
        if (ReadAt(position, buffer) < buffer.Length)
        {
            throw Damaged("it ends unexpectedly");
        }
    }

    private VntException Damaged(string reason) => new($"{_name} is damaged or isn't a standard XP3 archive: {reason}.");
}
