using System.Buffers.Binary;
using Vnt.Core.Engines;

namespace Vnt.ShiinaRio.Warc;

/// <summary>Constants of the WARC archive format (Shiina Rio).</summary>
internal static class WarcFormat
{
    /// <summary><c>WARC 1.</c>, followed by the minor version digit (<c>WARC 1.7</c>).</summary>
    public static ReadOnlySpan<byte> Magic => "WARC 1."u8;

    /// <summary>The magic (8 bytes) and the index offset, XORed with <see cref="IndexOffsetKey"/>.</summary>
    public const int HeaderSize = 12;

    public const uint IndexOffsetKey = 0xF182AD82;

    /// <summary>The only version vnt reads: its index is zlib-compressed. 1.2–1.6 use a range coder instead.</summary>
    public const int SupportedVersion = 170;

    /// <summary>The index block starts with 8 bytes the engine keeps as they are; the zlib-compressed rows follow.</summary>
    public const int IndexHeaderSize = 8;

    /// <summary>Contents encrypted with the game's own keys.</summary>
    public const uint EncryptedFlag = 0x80000000;

    /// <summary>Contents scrambled with the decode table (<see cref="WarcDecodeTable"/>), before or after unpacking.</summary>
    public const uint DecodeTableFlags = DecodeBeforeUnpacking | DecodeAfterUnpacking;

    public const uint DecodeBeforeUnpacking = 0x20000000;

    public const uint DecodeAfterUnpacking = 0x40000000;

    /// <summary>
    /// The first engine version (2.49) with per-game extra encryption steps (<see cref="WarcExtraStep"/>): a second
    /// XOR of large entries before unpacking, and a seed XORed into large files after (dev-docs/games/libra.md).
    /// </summary>
    public const int ExtraStepsVersion = 2490;

    /// <summary>The extra steps change only data of this many bytes or more.</summary>
    public const int ExtraStepLength = 0x400;

    /// <summary>Stored entries start with a tag (XOR the unpacked size's low 24 bits with this) and the unpacked size.</summary>
    public const uint TagKey = 0x82AD82;

    public const int EntryHeaderSize = 8;

    public const uint TagYh1 = 0x314859; // "YH1": Huffman
    public const uint TagYpk = 0x4B5059; // "YPK": zlib
    public const uint TagYlz = 0x5A4C59; // "YLZ": LZ

    /// <summary>The minor version from the magic, as 100 + 10 × digit (WARC 1.7 → 170), or null for other files.</summary>
    public static int? ReadVersion(ReadOnlySpan<byte> header) =>
        header.Length >= 8 && header.StartsWith(Magic) && header[7] is >= (byte)'0' and <= (byte)'9'
            ? 100 + (header[7] - '0') * 10
            : null;

    /// <summary>The compression tag of a stored entry, or 0 when it's too short to have one.</summary>
    public static uint ReadTag(ReadOnlySpan<byte> stored)
    {
        if (stored.Length < EntryHeaderSize)
        {
            return 0;
        }

        uint tag = BinaryPrimitives.ReadUInt32LittleEndian(stored);
        uint unpacked = BinaryPrimitives.ReadUInt32LittleEndian(stored[4..]);
        return (tag ^ (unpacked ^ TagKey)) & 0xFFFFFF;
    }

    /// <summary>
    /// Whether the extra steps of engine 2.49 and later change this entry: stored data of 0x400 bytes or more after
    /// the tag, encrypted or not, or a compressed file that unpacks to 0x400 bytes or more.
    /// </summary>
    public static bool ReachedByExtraSteps(WarcRow row, uint tag) =>
        row.StoredSize >= EntryHeaderSize + ExtraStepLength
        || (tag is TagYpk or TagYh1 && row.UnpackedSize >= ExtraStepLength);

    public static string DescribeTag(uint tag) => tag switch
    {
        TagYh1 => "YH1",
        TagYpk => "YPK",
        TagYlz => "YLZ",
        _ => "stored",
    };
}

/// <summary>A row of a WARC archive's index.</summary>
/// <param name="RawName">The name's bytes up to its first zero, in Shift-JIS.</param>
/// <param name="Offset">Where the stored entry starts in the archive.</param>
/// <param name="StoredSize">The stored entry's size, its 8-byte tag included when it has one.</param>
/// <param name="FileTime">A Windows file time.</param>
public sealed record WarcRow(byte[] RawName, string Name, uint Offset, uint StoredSize, uint UnpackedSize, long FileTime, uint Flags)
{
    /// <summary>
    /// A row whose name starts with a byte of 0x80 or more. The test game has 11 such rows, each repeating a real
    /// file's name with its first byte changed; they look like deleted entries. GARbro skips them too.
    /// </summary>
    public bool IsLeftover => RawName.Length == 0 || RawName[0] >= 0x80;

    /// <summary>Whether reading the contents needs the game's own keys or tables.</summary>
    public bool IsEncrypted => (Flags & (WarcFormat.EncryptedFlag | WarcFormat.DecodeTableFlags)) != 0;

    /// <summary>Whether the contents also need a table from the game's executable, which vnt doesn't support.</summary>
    public bool UsesDecodeTable => (Flags & WarcFormat.DecodeTableFlags) != 0;
}

/// <summary>A file in a WARC archive: the first row with its name that isn't a leftover.</summary>
public sealed record WarcEntry(WarcRow Row) : ArchiveEntry(Row.Name, Row.UnpackedSize);
