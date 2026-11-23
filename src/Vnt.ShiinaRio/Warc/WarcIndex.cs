using System.Buffers.Binary;
using System.IO.Compression;

namespace Vnt.ShiinaRio.Warc;

/// <summary>
/// The shape of an index: the size of the name field and how many rows the engine's index buffer holds. Both vary
/// between engine versions, and the buffer's size seeds the index cipher, so the reader tries each shape.
/// </summary>
public sealed record WarcIndexLayout(int NameSize, int MaxRows)
{
    /// <summary>Name, offset, stored size, unpacked size, file time (8 bytes), flags.</summary>
    public int RowSize => NameSize + 24;

    /// <summary>The engine's index buffer, which it decrypts whole however short the stored index is.</summary>
    public int BufferSize => RowSize * MaxRows;

    /// <summary>The test game's shape (32-byte names, 16,384 rows) first, then the others GARbro knows.</summary>
    public static IReadOnlyList<WarcIndexLayout> Candidates { get; } =
        [new(0x20, 16384), new(0x20, 8192), new(0x10, 8192), new(0x10, 16384)];

    public static int LargestBuffer => Candidates.Max(c => c.BufferSize);
}

/// <summary>
/// A WARC 1.7 index: the 8 header bytes the engine keeps as they are, then the rows, zlib-compressed. In the file
/// the block is XORed with the index offset (per 32-bit word) and the inverted version byte, then encrypted with
/// <see cref="WarcKeyCipher"/>.
/// </summary>
public sealed record WarcIndex(WarcIndexLayout Layout, byte[] Header, IReadOnlyList<WarcRow> Rows)
{
    /// <summary>
    /// Reads the index from the bytes stored at <paramref name="indexOffset"/>, trying each layout. A layout fits
    /// when its rows inflate to whole rows and every row that isn't a leftover lies between the header and the
    /// index. Null when none fits.
    /// </summary>
    public static WarcIndex? TryRead(ReadOnlySpan<byte> stored, uint indexOffset, int version)
    {
        foreach (WarcIndexLayout layout in WarcIndexLayout.Candidates)
        {
            byte[] plain = Unprotect(stored[..Math.Min(stored.Length, layout.BufferSize)], indexOffset, version, layout);
            if (TryParse(plain, layout, out WarcIndex? index)
                && index.Rows.Count > 0
                && index.Rows.Where(r => !r.IsLeftover).All(r => Fits(r, indexOffset)))
            {
                return index;
            }
        }

        return null;
    }

    /// <summary>Decrypts stored index bytes: the key cipher, then the XORs.</summary>
    public static byte[] Unprotect(ReadOnlySpan<byte> stored, uint indexOffset, int version, WarcIndexLayout layout)
    {
        byte[] data = stored.ToArray();
        WarcKeyCipher.Decrypt(data, (uint)layout.BufferSize);
        Xor(data, indexOffset, version);
        return data;
    }

    /// <summary>The inverse of <see cref="Unprotect"/>: the bytes to store at <paramref name="indexOffset"/>.</summary>
    public static byte[] Protect(ReadOnlySpan<byte> plain, uint indexOffset, int version, WarcIndexLayout layout)
    {
        byte[] data = plain.ToArray();
        Xor(data, indexOffset, version);
        WarcKeyCipher.Encrypt(data, (uint)layout.BufferSize);
        return data;
    }

    /// <summary>The decrypted block: <see cref="Header"/>, then the rows, zlib-compressed.</summary>
    public byte[] ToPlain()
    {
        var rows = new byte[Rows.Count * Layout.RowSize];
        for (int i = 0; i < Rows.Count; i++)
        {
            WriteRow(rows.AsSpan(i * Layout.RowSize, Layout.RowSize), Rows[i], Layout);
        }

        using var output = new MemoryStream();
        output.Write(Header);
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(rows);
        }

        return output.ToArray();
    }

    private static bool TryParse(byte[] plain, WarcIndexLayout layout, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out WarcIndex? index)
    {
        index = null;
        if (plain.Length <= WarcFormat.IndexHeaderSize || plain[WarcFormat.IndexHeaderSize] != 0x78)
        {
            return false; // Not the start of a zlib stream.
        }

        byte[] rows;
        try
        {
            using var input = new MemoryStream(plain, WarcFormat.IndexHeaderSize, plain.Length - WarcFormat.IndexHeaderSize);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            zlib.CopyTo(output);
            rows = output.ToArray();
        }
        catch (InvalidDataException)
        {
            return false;
        }

        if (rows.Length % layout.RowSize != 0 || rows.Length / layout.RowSize > layout.MaxRows)
        {
            return false;
        }

        var list = new List<WarcRow>(rows.Length / layout.RowSize);
        for (int at = 0; at < rows.Length; at += layout.RowSize)
        {
            list.Add(ReadRow(rows.AsSpan(at, layout.RowSize), layout));
        }

        index = new WarcIndex(layout, plain[..WarcFormat.IndexHeaderSize], list);
        return true;
    }

    private static WarcRow ReadRow(ReadOnlySpan<byte> row, WarcIndexLayout layout)
    {
        ReadOnlySpan<byte> field = row[..layout.NameSize];
        int zero = field.IndexOf((byte)0);
        byte[] rawName = (zero < 0 ? field : field[..zero]).ToArray();
        ReadOnlySpan<byte> rest = row[layout.NameSize..];
        return new WarcRow(
            rawName,
            RioText.LenientShiftJis.GetString(rawName),
            BinaryPrimitives.ReadUInt32LittleEndian(rest),
            BinaryPrimitives.ReadUInt32LittleEndian(rest[4..]),
            BinaryPrimitives.ReadUInt32LittleEndian(rest[8..]),
            BinaryPrimitives.ReadInt64LittleEndian(rest[12..]),
            BinaryPrimitives.ReadUInt32LittleEndian(rest[20..]));
    }

    private static void WriteRow(Span<byte> row, WarcRow value, WarcIndexLayout layout)
    {
        if (value.RawName.Length > layout.NameSize)
        {
            throw new ArgumentException($"The name '{value.Name}' is longer than {layout.NameSize} bytes.", nameof(value));
        }

        row.Clear();
        value.RawName.CopyTo(row);
        Span<byte> rest = row[layout.NameSize..];
        BinaryPrimitives.WriteUInt32LittleEndian(rest, value.Offset);
        BinaryPrimitives.WriteUInt32LittleEndian(rest[4..], value.StoredSize);
        BinaryPrimitives.WriteUInt32LittleEndian(rest[8..], value.UnpackedSize);
        BinaryPrimitives.WriteInt64LittleEndian(rest[12..], value.FileTime);
        BinaryPrimitives.WriteUInt32LittleEndian(rest[20..], value.Flags);
    }

    private static bool Fits(WarcRow row, uint indexOffset) =>
        row.Offset >= WarcFormat.HeaderSize && (ulong)row.Offset + row.StoredSize <= indexOffset;

    /// <summary>XORs every 32-bit word with the offset and, from WARC 1.7, every byte with the inverted version.</summary>
    private static void Xor(Span<byte> data, uint indexOffset, int version)
    {
        Span<byte> offset = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(offset, indexOffset);
        byte versionKey = version >= 170 ? (byte)~version : (byte)0;
        for (int i = 0; i < data.Length; i++)
        {
            data[i] ^= (byte)(offset[i & 3] ^ versionKey);
        }
    }
}
