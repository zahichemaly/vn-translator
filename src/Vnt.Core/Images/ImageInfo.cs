using System.Buffers.Binary;

namespace Vnt.Core.Images;

/// <summary>
/// An image's format and size, read from its header. Only formats people can open and save in an ordinary image
/// editor are known: PNG, JPEG and BMP.
/// </summary>
/// <param name="Format"><c>png</c>, <c>jpeg</c> or <c>bmp</c>.</param>
public sealed record ImageInfo(string Format, int Width, int Height)
{
    /// <summary>File extensions of the formats <see cref="Read"/> knows.</summary>
    public static IReadOnlySet<string> Extensions { get; } =
        new HashSet<string>([".png", ".jpg", ".jpeg", ".bmp"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the path has the extension of an image format vnt can check.</summary>
    public static bool HasImageExtension(string path) => Extensions.Contains(Path.GetExtension(path));

    /// <summary>The image's format and size, or null when it isn't a PNG, JPEG or BMP file vnt can read.</summary>
    public static ImageInfo? Read(ReadOnlySpan<byte> data)
    {
        try
        {
            return ReadPng(data) ?? ReadJpeg(data) ?? ReadBmp(data);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null; // A truncated header.
        }
    }

    /// <summary>"PNG 91×91".</summary>
    public string Describe() => $"{Format.ToUpperInvariant()} {Width}×{Height}";

    private static ImageInfo? ReadPng(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
        if (!data.StartsWith(signature) || data.Length < 24 || !data[12..16].SequenceEqual("IHDR"u8))
        {
            return null;
        }

        return Sized("png", BinaryPrimitives.ReadInt32BigEndian(data[16..]), BinaryPrimitives.ReadInt32BigEndian(data[20..]));
    }

    /// <summary>The size from the first start-of-frame segment.</summary>
    private static ImageInfo? ReadJpeg(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
        {
            return null;
        }

        int position = 2;
        while (position + 4 <= data.Length)
        {
            if (data[position] != 0xFF)
            {
                return null;
            }

            byte marker = data[position + 1];
            if (marker == 0xFF)
            {
                position++; // Fill byte.
                continue;
            }

            if (marker is 0x01 or (>= 0xD0 and <= 0xD7))
            {
                position += 2; // No length.
                continue;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(data[(position + 2)..]);
            bool startOfFrame = marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC;
            if (startOfFrame)
            {
                ReadOnlySpan<byte> frame = data.Slice(position + 4, 5);
                return Sized("jpeg", BinaryPrimitives.ReadUInt16BigEndian(frame[3..]), BinaryPrimitives.ReadUInt16BigEndian(frame[1..]));
            }

            if (marker == 0xDA || length < 2)
            {
                return null; // Image data before any frame header.
            }

            position += 2 + length;
        }

        return null;
    }

    private static ImageInfo? ReadBmp(ReadOnlySpan<byte> data)
    {
        if (data.Length < 26 || data[0] != 'B' || data[1] != 'M')
        {
            return null;
        }

        int headerSize = BinaryPrimitives.ReadInt32LittleEndian(data[14..]);
        return headerSize == 12
            ? Sized("bmp", BinaryPrimitives.ReadInt16LittleEndian(data[18..]), BinaryPrimitives.ReadInt16LittleEndian(data[20..]))
            : Sized("bmp", BinaryPrimitives.ReadInt32LittleEndian(data[18..]), Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(data[22..])));
    }

    private static ImageInfo? Sized(string format, int width, int height) =>
        width > 0 && height > 0 ? new ImageInfo(format, width, height) : null;

    /// <summary>
    /// Problems with an edited copy of an image: an error when the game couldn't read it as the original's format,
    /// and a warning when its size changed, since games place interface pictures by their size.
    /// </summary>
    public static (string? Error, string? Warning) CompareEdit(ImageInfo original, ReadOnlySpan<byte> edited)
    {
        ImageInfo? info = Read(edited);
        if (info is null || info.Format != original.Format)
        {
            string found = info is null ? "it isn't an image vnt can read" : $"it's a {info.Format.ToUpperInvariant()} file";
            return ($"{found}; save it as {original.Format.ToUpperInvariant()}, like the original, so the game can read it", null);
        }

        return info.Width != original.Width || info.Height != original.Height
            ? (null, $"it's {info.Width}×{info.Height} but the original is {original.Width}×{original.Height}; the game may cut it off or place it wrong")
            : (null, null);
    }
}
