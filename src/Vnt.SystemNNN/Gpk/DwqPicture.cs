using System.Buffers.Binary;
using Vnt.Core.Images;

namespace Vnt.SystemNNN.Gpk;

/// <summary>
/// The pictures SystemNNN stores in ways image editors don't read as the engine does, read as the engine draws them,
/// and the entry that takes an edited one's place (dev-docs/PHASE-10-SYSTEMNNN.md, "Masked pictures";
/// dev-docs/games/mindead-blood.md). After the 64-byte header:
/// <list type="bullet">
/// <item><b>The picture:</b> a BMP file (<c>PACKTYPE=0</c>, or <c>2A</c> with a mask), a packed BMP (<c>3A</c>: BMP
/// headers and a palette, then the packed rows) or a JPEG (<c>7A</c>). One with a mask has the header's width and
/// height; a plain BMP has its own, since some of the game's have a note in the header instead.</item>
/// <item><b>The mask,</b> after a <c>2A</c>, <c>3A</c> or <c>7A</c> picture: BMP headers, a palette (<c>biClrUsed</c>
/// entries, or 256), then packed rows. Each value is looked up in the palette, and its red is the pixel's opacity, 0 to
/// 255.</item>
/// <item><b>Packed rows:</b> palette indices, row by row with no padding. A byte other than 0 is one pixel; a 0 and a count
/// are that many 0 pixels, ending at the row's end. Each row is then XORed with the one above it, as already
/// rebuilt.</item>
/// <item><b>Row order:</b> top first, whatever the sign of the BMP's height: MinDeaD BlooD's pictures with a positive
/// height read upright that way (the words of <c>old</c>, the symbols of <c>spfont24</c>), and its masks line up with
/// them and with the header's margins.</item>
/// <item><b>Colour order:</b> a 24-bit pixel is red, green, blue, the reverse of an ordinary BMP: the engine reads it so,
/// and the game draws MinDeaD BlooD's title logo red that way. A palette is an ordinary BMP's, blue first.</item>
/// </list>
/// An edited picture goes back as a PNG entry, whose alpha the engine takes as the mask, except a plain BMP left opaque,
/// which stays a BMP entry in the engine's layout, so the engine loads it as it did the original: vnt's PNGs always have
/// alpha, which would give it a mask.
/// </summary>
internal static class DwqPicture
{
    private const int FileHeaderSize = 14;

    private const int InfoHeaderSize = 40;

    /// <summary>The picture of an entry vnt converts (<see cref="GpkHeader.IsConverted"/>): a mask as its alpha, and a plain BMP opaque.</summary>
    /// <exception cref="InvalidDataException">The entry isn't one vnt converts, or is damaged; the message says how.</exception>
    public static RgbaImage Decode(ReadOnlySpan<byte> entry)
    {
        GpkHeader header = GpkHeader.Read(entry);
        if (!header.IsConverted)
        {
            throw new InvalidDataException($"it's a {Describe(header)} picture, which vnt offers as it is");
        }

        try
        {
            return header.Kind == GpkKind.Bmp ? ReadBmp(entry[GpkHeader.Size..], size: null).Picture : DecodeMasked(header, entry);
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            throw new InvalidDataException("the entry is cut short");
        }
    }

    /// <summary>
    /// The entry that takes an edited picture's place in its pack, for an original with this header: a BMP entry for a
    /// plain BMP left opaque (<see cref="BmpEntry"/>), else a PNG entry (<see cref="PngEntry"/>).
    /// </summary>
    public static byte[] Replacement(GpkHeader original, RgbaImage picture) =>
        original.Kind == GpkKind.Bmp && IsOpaque(picture) ? BmpEntry(original, picture) : PngEntry(picture);

    /// <summary>
    /// A PNG entry (<see cref="GpkHeader.ForPng"/>) with the picture as an 8-bit RGBA PNG, whose alpha the engine takes as
    /// the mask.
    /// </summary>
    public static byte[] PngEntry(RgbaImage picture)
    {
        byte[] png = Png.Encode(picture);
        return [.. GpkHeader.ForPng(png.Length, picture.Width, picture.Height), .. png];
    }

    /// <summary>
    /// A BMP entry as the engine reads one: the original's header with the new width and height where it gives them
    /// (<see cref="GpkHeader.WithPicture"/>), then a 24-bit BMP with its rows top first and each pixel red, green, blue.
    /// Its height is negative, so an ordinary reader takes the rows top first too.
    /// </summary>
    public static byte[] BmpEntry(GpkHeader original, RgbaImage picture)
    {
        int width = picture.Width, height = picture.Height;
        int stride = (width * 3 + 3) & ~3;
        const int pixelOffset = FileHeaderSize + InfoHeaderSize;
        int size = checked(pixelOffset + stride * height);
        var bmp = new byte[size];
        (bmp[0], bmp[1]) = ((byte)'B', (byte)'M');
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(2), size);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(10), pixelOffset);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(14), InfoHeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22), -height);
        BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(28), 24);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(34), stride * height);
        byte[] pixels = picture.Pixels;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int from = (y * width + x) * 4, to = pixelOffset + y * stride + x * 3;
                (bmp[to], bmp[to + 1], bmp[to + 2]) = (pixels[from], pixels[from + 1], pixels[from + 2]);
            }
        }

        return [.. original.WithPicture(size, width, height), .. bmp];
    }

    private static bool IsOpaque(RgbaImage picture)
    {
        for (int i = 3; i < picture.Pixels.Length; i += 4)
        {
            if (picture.Pixels[i] != 255)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A BMP, packed BMP or JPEG with a mask, of the header's width and height.</summary>
    private static RgbaImage DecodeMasked(GpkHeader header, ReadOnlySpan<byte> entry)
    {
        int width = header.Width, height = header.Height;
        if (width <= 0 || height <= 0 || (long)width * height > RgbaImage.MaxPixels)
        {
            throw new InvalidDataException($"its header gives its size as {width}×{height}");
        }

        if (header.DataSize <= 0 || header.DataSize > entry.Length - GpkHeader.Size)
        {
            throw new InvalidDataException($"its header gives {header.DataSize} bytes of picture, but the entry has {entry.Length - GpkHeader.Size}");
        }

        ReadOnlySpan<byte> data = entry.Slice(GpkHeader.Size, header.DataSize);
        (RgbaImage picture, int maskAt) = header.Kind switch
        {
            GpkKind.BmpWithMask => ReadBmp(data, (width, height)),
            GpkKind.PackedBmpWithMask => (ReadPackedBmp(data, width, height), data.Length),
            _ => (ReadJpeg(data, width, height), data.Length),
        };

        ApplyMask(entry[(GpkHeader.Size + maskAt)..], picture);
        return picture;
    }

    /// <summary>
    /// A BMP file's rows (8, 24 or 32 bits), top first, opaque; returns the picture and where its last row ends. A 24- or
    /// 32-bit pixel is red, green and blue in that order (see the class's summary).
    /// </summary>
    /// <param name="size">The width and height its header must give; null to take them from its header.</param>
    private static (RgbaImage Picture, int End) ReadBmp(ReadOnlySpan<byte> data, (int Width, int Height)? size)
    {
        Bitmap bmp = Bitmap.Read(data, size, "picture", paletteWhenUnused: false);
        int width = bmp.Width, height = bmp.Height;
        int bytesPerPixel = bmp.BitCount / 8;
        if (bmp.BitCount is not (8 or 24 or 32))
        {
            throw new InvalidDataException($"its picture is a {bmp.BitCount}-bit BMP, which vnt can't read");
        }

        int stride = (width * bytesPerPixel + 3) & ~3;
        int end = checked(bmp.PixelOffset + stride * height);
        if (end > data.Length)
        {
            throw new InvalidDataException("its picture is cut short");
        }

        var picture = new RgbaImage(width, height);
        byte[] pixels = picture.Pixels;
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = data.Slice(bmp.PixelOffset + y * stride, width * bytesPerPixel);
            for (int x = 0; x < width; x++)
            {
                int at = (y * width + x) * 4;
                if (bmp.BitCount == 8)
                {
                    bmp.Colour(row[x], pixels.AsSpan(at, 3));
                }
                else
                {
                    // Red first, as the engine reads them: the reverse of an ordinary BMP's blue, green, red.
                    pixels[at] = row[x * bytesPerPixel];
                    pixels[at + 1] = row[x * bytesPerPixel + 1];
                    pixels[at + 2] = row[x * bytesPerPixel + 2];
                }

                pixels[at + 3] = 255;
            }
        }

        return (picture, end);
    }

    /// <summary>A packed BMP: 8-bit palette indices in packed rows (see the class's summary).</summary>
    private static RgbaImage ReadPackedBmp(ReadOnlySpan<byte> data, int width, int height)
    {
        Bitmap bmp = Bitmap.Read(data, (width, height), "picture", paletteWhenUnused: true);
        byte[] indices = Unpack(data[bmp.PixelOffset..], width, height, "picture");
        var picture = new RgbaImage(width, height);
        byte[] pixels = picture.Pixels;
        for (int i = 0; i < indices.Length; i++)
        {
            bmp.Colour(indices[i], pixels.AsSpan(i * 4, 3));
            pixels[i * 4 + 3] = 255;
        }

        return picture;
    }

    private static RgbaImage ReadJpeg(ReadOnlySpan<byte> data, int width, int height)
    {
        RgbaImage picture;
        try
        {
            picture = Jpeg.Decode(data);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"its picture can't be read: {ex.Message}");
        }

        return picture.Width == width && picture.Height == height
            ? picture
            : throw new InvalidDataException($"its JPEG is {picture.Width}×{picture.Height}, but its header says {width}×{height}");
    }

    /// <summary>Sets the picture's alpha from the mask at the start of <paramref name="mask"/>, which runs to the entry's end.</summary>
    private static void ApplyMask(ReadOnlySpan<byte> mask, RgbaImage picture)
    {
        if (mask.IsEmpty)
        {
            throw new InvalidDataException("its mask is missing");
        }

        Bitmap bmp = Bitmap.Read(mask, (picture.Width, picture.Height), "mask", paletteWhenUnused: true);
        byte[] values = Unpack(mask[bmp.PixelOffset..], picture.Width, picture.Height, "mask");
        byte[] pixels = picture.Pixels;
        for (int i = 0; i < values.Length; i++)
        {
            pixels[i * 4 + 3] = bmp.Red(values[i]);
        }
    }

    /// <summary>Packed rows of palette indices (see the class's summary).</summary>
    private static byte[] Unpack(ReadOnlySpan<byte> packed, int width, int height, string what)
    {
        var values = new byte[width * height];
        int at = 0;
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = values.AsSpan(y * width, width);
            for (int x = 0; x < width;)
            {
                if (at >= packed.Length)
                {
                    throw new InvalidDataException($"its {what} is cut short");
                }

                byte value = packed[at++];
                if (value != 0)
                {
                    row[x++] = value;
                    continue;
                }

                if (at >= packed.Length)
                {
                    throw new InvalidDataException($"its {what} is cut short");
                }

                x += packed[at++]; // Zeros already; a run past the row's end stops there.
            }

            if (y > 0)
            {
                ReadOnlySpan<byte> above = values.AsSpan((y - 1) * width, width);
                for (int x = 0; x < width; x++)
                {
                    row[x] ^= above[x];
                }
            }
        }

        return values;
    }

    private static string Describe(GpkHeader header) => header.Type.Length > 0 && !header.Type.Contains(' ', StringComparison.Ordinal) ? header.Type : $"PACKTYPE={header.PackType}";

    /// <summary>A BMP file header and info header, and the palette after them, as the engine reads them.</summary>
    private sealed class Bitmap
    {
        private Bitmap(int width, int height, int bitCount, int pixelOffset, byte[] palette)
        {
            Width = width;
            Height = height;
            BitCount = bitCount;
            PixelOffset = pixelOffset;
            Palette = palette;
        }

        public int Width { get; }

        /// <summary>The number of rows, whatever the sign the header gives it.</summary>
        public int Height { get; }

        public int BitCount { get; }

        /// <summary>Where the pixels start, from the start of the file header.</summary>
        public int PixelOffset { get; }

        /// <summary>Four bytes per colour: blue, green, red and one unused.</summary>
        public byte[] Palette { get; }

        /// <param name="size">The width and height the header must give; null to take any it gives.</param>
        /// <param name="paletteWhenUnused">
        /// Whether a palette is there when <c>biClrUsed</c> is 0: 256 colours, as the engine reads packed rows and masks;
        /// otherwise one of 2 to the bit count colours, for 8 bits or fewer, as in any BMP.
        /// </param>
        public static Bitmap Read(ReadOnlySpan<byte> data, (int Width, int Height)? size, string what, bool paletteWhenUnused)
        {
            if (data.Length < FileHeaderSize + InfoHeaderSize || data[0] != 'B' || data[1] != 'M')
            {
                throw new InvalidDataException($"its {what} doesn't start with a BMP header");
            }

            int infoSize = BinaryPrimitives.ReadInt32LittleEndian(data[14..]);
            int bmpWidth = BinaryPrimitives.ReadInt32LittleEndian(data[18..]);
            long bmpHeight = Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(data[22..]));
            int bitCount = BinaryPrimitives.ReadUInt16LittleEndian(data[28..]);
            long used = BinaryPrimitives.ReadUInt32LittleEndian(data[46..]);
            if (size is { } expected)
            {
                if (infoSize < InfoHeaderSize || bmpWidth != expected.Width || bmpHeight != expected.Height)
                {
                    throw new InvalidDataException($"its {what}'s BMP header gives {bmpWidth}×{bmpHeight}, but the entry's says {expected.Width}×{expected.Height}");
                }
            }
            else if (infoSize < InfoHeaderSize || bmpWidth <= 0 || bmpHeight <= 0 || bmpWidth * bmpHeight > RgbaImage.MaxPixels)
            {
                throw new InvalidDataException($"its {what}'s BMP header gives its size as {bmpWidth}×{bmpHeight}");
            }

            long colours = used > 0 ? used : paletteWhenUnused ? 256 : bitCount <= 8 ? 1L << bitCount : 0;
            long paletteAt = FileHeaderSize + (long)infoSize;
            if (colours > 256 || paletteAt + 4 * colours > data.Length)
            {
                throw new InvalidDataException($"its {what}'s palette is damaged");
            }

            int pixelOffset = BinaryPrimitives.ReadInt32LittleEndian(data[10..]);
            if (pixelOffset < paletteAt || pixelOffset > data.Length)
            {
                throw new InvalidDataException($"its {what}'s BMP header points past its data");
            }

            return new Bitmap(bmpWidth, (int)bmpHeight, bitCount, pixelOffset, data.Slice((int)paletteAt, (int)(4 * colours)).ToArray());
        }

        /// <summary>A palette entry's red, green and blue, into <paramref name="rgb"/>.</summary>
        public void Colour(byte index, Span<byte> rgb)
        {
            ReadOnlySpan<byte> entry = Entry(index);
            rgb[0] = entry[2];
            rgb[1] = entry[1];
            rgb[2] = entry[0];
        }

        /// <summary>A palette entry's red: a mask value's opacity.</summary>
        public byte Red(byte index) => Entry(index)[2];

        private ReadOnlySpan<byte> Entry(byte index) =>
            index * 4 < Palette.Length
                ? Palette.AsSpan(index * 4, 4)
                : throw new InvalidDataException($"it uses colour {index} of a palette of {Palette.Length / 4}");
    }
}
