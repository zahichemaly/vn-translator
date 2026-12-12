using System.Buffers.Binary;
using System.Text;

namespace Vnt.SystemNNN.Gpk;

/// <summary>How a picture in a pack is stored: <c>PACKTYPE=</c> in its header.</summary>
internal enum GpkKind
{
    /// <summary>A <c>PACKTYPE</c> vnt doesn't know.</summary>
    Unknown,

    /// <summary><c>PACKTYPE=0</c>: a BMP file.</summary>
    Bmp,

    /// <summary><c>PACKTYPE=2A</c>: a BMP, then its mask.</summary>
    BmpWithMask,

    /// <summary><c>PACKTYPE=3A</c>: a packed BMP, then its mask.</summary>
    PackedBmpWithMask,

    /// <summary><c>PACKTYPE=5</c>: a JPEG file.</summary>
    Jpeg,

    /// <summary><c>PACKTYPE=7A</c>: a JPEG, then its mask.</summary>
    JpegWithMask,

    /// <summary><c>PACKTYPE=8A</c>: a PNG file, with its own transparency.</summary>
    Png,
}

/// <summary>
/// The 64 bytes before each picture in a <c>.gpk</c> pack (dev-docs/games/mindead-blood.md), part text, part numbers:
/// <list type="bullet">
/// <item><b>0x00:</b> the type as text, padded with spaces: <c>PNG</c>, <c>JPEG</c>, <c>BMP</c>, <c>BMP+MASK</c>,
/// <c>PACKBMP+MASK</c>, <c>JPEG+MASK</c>. Some BMPs have a note instead (<c>IF PACKTYPE==0 CUT THIS 64 BYTE THEN REMAKE
/// BMP</c>) over the first 0x30 bytes.</item>
/// <item><b>0x10–0x1F:</b> four numbers: margins when an <c>A</c> follows the kind (see <see cref="Margins"/>), else
/// spaces.</item>
/// <item><b>0x20:</b> the data's size; <b>0x24, 0x28:</b> the picture's width and height. A BMP has no size there, and
/// only some have the width and height.</item>
/// <item><b>0x30:</b> <c>PACKTYPE=</c> and the kind (see <see cref="GpkKind"/>), padded with spaces.</item>
/// </list>
/// </summary>
internal sealed class GpkHeader
{
    public const int Size = 64;

    private const string PackTypeLabel = "PACKTYPE=";

    private readonly byte[] _bytes;

    private GpkHeader(byte[] bytes)
    {
        _bytes = bytes;
        Type = Encoding.ASCII.GetString(bytes.AsSpan(0, 16)).TrimEnd(' ', '\0');
        string packType = Encoding.ASCII.GetString(bytes.AsSpan(0x30, 16));
        PackType = packType.StartsWith(PackTypeLabel, StringComparison.Ordinal)
            ? packType[PackTypeLabel.Length..].TrimEnd(' ', '\0')
            : "";
        Kind = PackType switch
        {
            "0" => GpkKind.Bmp,
            "2A" => GpkKind.BmpWithMask,
            "3A" => GpkKind.PackedBmpWithMask,
            "5" => GpkKind.Jpeg,
            "7A" => GpkKind.JpegWithMask,
            "8A" => GpkKind.Png,
            _ => GpkKind.Unknown,
        };
    }

    /// <summary>The type text at the start, such as <c>PNG</c> or <c>PACKBMP+MASK</c>.</summary>
    public string Type { get; }

    /// <summary>The text after <c>PACKTYPE=</c>, such as <c>8A</c>; empty when there's none.</summary>
    public string PackType { get; }

    public GpkKind Kind { get; }

    /// <summary>A picture with its mask after it: a BMP, packed BMP or JPEG with a mask.</summary>
    public bool IsMasked => Kind is GpkKind.BmpWithMask or GpkKind.PackedBmpWithMask or GpkKind.JpegWithMask;

    /// <summary>
    /// A picture vnt offers converted to PNG, as the engine reads it (<see cref="DwqPicture"/>): a BMP, whose rows the
    /// engine takes top first and whose 24-bit pixels red first, unlike an image editor, or a picture with a mask.
    /// </summary>
    public bool IsConverted => Kind == GpkKind.Bmp || IsMasked;

    /// <summary>
    /// The four numbers at 0x10, which the engine takes as margins (top, left, right, bottom) when an <c>A</c> follows
    /// the kind: the rows and columns at the edges that it needn't draw, which the mask leaves empty.
    /// </summary>
    public (int Top, int Left, int Right, int Bottom) Margins => (
        BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(0x10)), BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(0x14)),
        BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(0x18)), BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(0x1C)));

    /// <summary>The data's size in bytes (not in a BMP's header).</summary>
    public int DataSize => BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(0x20));

    public int Width => BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(0x24));

    public int Height => BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(0x28));

    /// <summary>
    /// The extension of the file a picture is offered as: <c>.png</c> or <c>.jpg</c> for the file it's stored as, and
    /// <c>.dwq</c> for one vnt converts (<see cref="IsConverted"/>), whose whole entry, the engine's own picture file, is
    /// offered for the image hook to read (<see cref="DwqPictureFormat"/>). Null for a kind vnt doesn't know.
    /// </summary>
    public string? Extension => Kind switch
    {
        GpkKind.Png => ".png",
        GpkKind.Jpeg => ".jpg",
        _ when IsConverted => DwqPictureFormat.Extension,
        _ => null,
    };

    /// <summary>The image format of a picture offered as the file it's stored as, as <see cref="Core.Images.ImageInfo"/> names it.</summary>
    public string? Format => Kind switch
    {
        GpkKind.Png => "png",
        GpkKind.Jpeg => "jpeg",
        _ => null,
    };

    /// <summary>
    /// The header of a PNG entry, as MinDeaD BlooD's 138 PNG entries without margins have it: <c>PNG</c>, zero margins,
    /// the PNG's size, width and height, spaces, then <c>PACKTYPE=8A</c>. The engine takes the PNG's alpha as the mask.
    /// </summary>
    public static byte[] ForPng(int dataSize, int width, int height)
    {
        byte[] header = Encoding.ASCII.GetBytes("PNG".PadRight(16) + new string('\0', 16) + new string(' ', 16) + (PackTypeLabel + "8A").PadRight(16));
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x20), dataSize);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x24), width);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x28), height);
        return header;
    }

    /// <exception cref="InvalidDataException">There are fewer than 64 bytes.</exception>
    public static GpkHeader Read(ReadOnlySpan<byte> bytes) =>
        bytes.Length < Size ? throw new InvalidDataException("A picture's header is cut short.") : new GpkHeader(bytes[..Size].ToArray());

    /// <summary>
    /// Where an offered picture's file is in an entry of this length (header included): after the header, the
    /// <see cref="DataSize"/> bytes it gives. A picture vnt converts is offered as its whole entry.
    /// </summary>
    /// <exception cref="InvalidDataException">The size doesn't fit in the entry.</exception>
    public (long Start, long Length) Data(long entryLength)
    {
        long available = entryLength - Size;
        if (IsConverted)
        {
            return (0, entryLength);
        }

        return DataSize > 0 && DataSize <= available
            ? (Size, DataSize)
            : throw new InvalidDataException($"A picture's header gives {DataSize} bytes of data, but the entry has {available}.");
    }

    /// <summary>
    /// The header for a new picture of the same kind: this one with the data's size, width and height changed where it
    /// gives them. Everything else, such as a BMP's note, stays.
    /// </summary>
    public byte[] WithPicture(int dataSize, int width, int height)
    {
        byte[] header = (byte[])_bytes.Clone();
        if (Kind != GpkKind.Bmp)
        {
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x20), dataSize);
        }

        if (Kind != GpkKind.Bmp || Type == "BMP")
        {
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x24), width);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x28), height);
        }

        return header;
    }
}
