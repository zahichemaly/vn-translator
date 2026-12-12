using System.Buffers.Binary;
using System.Text;
using Vnt.Core.Images;

namespace Vnt.SystemNNN.Tests;

/// <summary>
/// Builds small picture packs (<c>.gtb</c> index and <c>.gpk</c> pack) laid out like MinDeaD BlooD's
/// (dev-docs/games/mindead-blood.md): the entries back to back in the order they're added, each with a 64-byte header,
/// and the names stored in the index in reverse order, as the game's aren't stored in their order either.
/// </summary>
internal sealed class GpkBuilder
{
    private readonly List<(string Name, byte[] Entry)> _pictures = [];

    /// <summary>A small PNG, as the pack stores it.</summary>
    public static byte[] PngFile(int width = 3, int height = 2, byte red = 200) =>
        Core.Images.Png.Encode(new RgbaImage(width, height, [.. Enumerable.Range(0, width * height).SelectMany(_ => new byte[] { red, 10, 20, 255 })]));

    /// <summary>The start of a JPEG file: enough for its size to be read.</summary>
    public static byte[] JpegFile(int width = 16, int height = 8) =>
        [0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x0B, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 1, 1, 0x11, 0, 0xFF, 0xD9];

    /// <summary>A 1×1 BMP, 24 bits.</summary>
    public static byte[] BmpFile()
    {
        byte[] bmp = new byte[58];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(2), bmp.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(28), 24);
        bmp[54] = 0x40;
        return bmp;
    }

    /// <summary>The 64-byte header the game gives a picture of this type.</summary>
    public static byte[] Header(string type, string packType, int dataSize, int width, int height)
    {
        byte[] header = Encoding.ASCII.GetBytes(type.PadRight(16) + new string('\0', 16) + "    " + "        " + "    " + ("PACKTYPE=" + packType).PadRight(16));
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x20), dataSize);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x24), width);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x28), height);
        return header;
    }

    /// <summary>A BMP's header with the game's note over its first 0x30 bytes, and no size.</summary>
    public static byte[] BmpNoteHeader() =>
        Encoding.ASCII.GetBytes("IF PACKTYPE==0  CUT THIS 64 BYTETHEN REMAKE BMP PACKTYPE=0      ");

    public GpkBuilder Png(string name, byte[] png)
    {
        ImageInfo info = ImageInfo.Read(png)!;
        return Add(name, [.. Header("PNG", "8A", png.Length, info.Width, info.Height), .. png]);
    }

    public GpkBuilder Jpeg(string name, byte[] jpeg) =>
        Add(name, [.. Header("JPEG", "5", jpeg.Length, 16, 8), .. jpeg]);

    /// <summary>
    /// The header of a BMP without the note, like <c>spfont24</c>'s and <c>area_effect01</c>'s: <c>BMP</c>, spaces, then
    /// spaces for the size and the width and height.
    /// </summary>
    public static byte[] BmpHeader(int width, int height)
    {
        byte[] header = Encoding.ASCII.GetBytes("BMP".PadRight(48) + "PACKTYPE=0".PadRight(16));
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x24), width);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x28), height);
        return header;
    }

    /// <summary>A BMP entry (<c>PACKTYPE=0</c>) with the game's note as its header.</summary>
    public GpkBuilder Bmp(string name, byte[] bmp) => Add(name, [.. BmpNoteHeader(), .. bmp]);

    /// <summary>
    /// A BMP file as the game's plain BMPs are, like <c>old</c>: 8 bits with a palette (blue first, as in any BMP) or 24
    /// bits with each pixel red, green, blue, the reverse of an ordinary BMP; a positive height, but rows top first.
    /// </summary>
    public static byte[] PlainBmpFile(RgbaImage picture, int bitCount = 8)
    {
        if (bitCount == 24)
        {
            byte[] rgb = RgbRows(picture);
            return [.. BitmapHeaders(picture.Width, picture.Height, 24, [], rgb.Length), .. rgb];
        }

        (byte[] palette, byte[] indices) = Indexed(picture);
        int stride = (picture.Width + 3) & ~3;
        var rows = new byte[stride * picture.Height];
        for (int y = 0; y < picture.Height; y++)
        {
            indices.AsSpan(y * picture.Width, picture.Width).CopyTo(rows.AsSpan(y * stride));
        }

        return [.. BitmapHeaders(picture.Width, picture.Height, 8, palette, rows.Length), .. rows];
    }

    /// <summary>24-bit rows as the engine reads them: top first, each pixel red, green, blue, each row padded to 4 bytes.</summary>
    public static byte[] RgbRows(RgbaImage picture)
    {
        int stride = (picture.Width * 3 + 3) & ~3;
        var rows = new byte[stride * picture.Height];
        for (int y = 0; y < picture.Height; y++)
        {
            for (int x = 0; x < picture.Width; x++)
            {
                int from = (y * picture.Width + x) * 4, to = y * stride + x * 3;
                (rows[to], rows[to + 1], rows[to + 2]) = (picture.Pixels[from], picture.Pixels[from + 1], picture.Pixels[from + 2]);
            }
        }

        return rows;
    }

    /// <summary>A small picture of three colours with transparent, half and opaque pixels, for the masked kinds.</summary>
    public static RgbaImage MaskedPicture()
    {
        (byte R, byte G, byte B)[] colours = [(200, 30, 40), (10, 220, 90), (0, 0, 0)];
        byte[] alphas = [0, 0, 128, 255, 255, 255, 64];
        var picture = new RgbaImage(7, 3);
        for (int i = 0; i < 21; i++)
        {
            (byte r, byte g, byte b) = colours[i * 5 % 7 % 3];
            (picture.Pixels[4 * i], picture.Pixels[4 * i + 1], picture.Pixels[4 * i + 2], picture.Pixels[4 * i + 3]) = (r, g, b, alphas[(i + i / 7) % 7]);
        }

        return picture;
    }

    /// <summary>A packed BMP with its mask after it (<c>PACKTYPE=3A</c>), like <c>ta_title_bt01</c>: rows top first.</summary>
    /// <param name="positiveHeight">Whether its BMP headers give the height as positive, as some of the game's do, though the rows are still top first.</param>
    public GpkBuilder PackedBmpWithMask(string name, RgbaImage picture, bool positiveHeight = false)
    {
        (byte[] palette, byte[] indices) = Indexed(picture);
        int height = positiveHeight ? picture.Height : -picture.Height;
        byte[] data = [.. BitmapHeaders(picture.Width, height, 8, palette, 0), .. PackRows(indices, picture.Width)];
        return Add(name, [.. Header("PACKBMP+MASK", "3A", data.Length, picture.Width, picture.Height), .. data, .. Mask(picture, height)]);
    }

    /// <summary>
    /// A 24-bit BMP with its mask after it (<c>PACKTYPE=2A</c>), like <c>ta_bgm_bt01a</c>: a positive height, but rows top
    /// first, and each pixel red, green, blue, the reverse of an ordinary BMP, as the engine reads them.
    /// </summary>
    public GpkBuilder BmpWithMask(string name, RgbaImage picture)
    {
        byte[] rows = RgbRows(picture);
        byte[] data = [.. BitmapHeaders(picture.Width, picture.Height, 24, [], rows.Length), .. rows];
        return Add(name, [.. Header("BMP+MASK", "2A", data.Length, picture.Width, picture.Height), .. data, .. Mask(picture, picture.Height)]);
    }

    /// <summary>A JPEG with the picture's alpha as its mask after it (<c>PACKTYPE=7A</c>), like the ending messages in <c>ta0</c>.</summary>
    public GpkBuilder JpegWithMask(string name, byte[] jpeg, RgbaImage picture) =>
        Add(name, [.. Header("JPEG+MASK", "7A", jpeg.Length, picture.Width, picture.Height), .. jpeg, .. Mask(picture, picture.Height)]);

    /// <summary>A packed BMP with its mask, the picture of <see cref="MaskedPicture"/>.</summary>
    public GpkBuilder Masked(string name) => PackedBmpWithMask(name, MaskedPicture());

    /// <summary>
    /// The mask of a picture as the game stores it: BMP headers, a palette of the alphas used (red the alpha, green and
    /// blue other values, which the engine ignores), and the packed rows.
    /// </summary>
    public static byte[] Mask(RgbaImage picture, int height)
    {
        byte[] alphas = [.. Enumerable.Range(0, picture.Width * picture.Height).Select(i => picture.Pixels[4 * i + 3]).Distinct().Order()];
        byte[] palette = [.. alphas.SelectMany(a => new byte[] { (byte)(255 - a), 7, a, 0 })];
        byte[] values = [.. Enumerable.Range(0, picture.Width * picture.Height).Select(i => (byte)Array.IndexOf(alphas, picture.Pixels[4 * i + 3]))];
        return [.. BitmapHeaders(picture.Width, height, 8, palette, values.Length), .. PackRows(values, picture.Width)];
    }

    /// <summary>The picture as palette indices, with its palette (blue, green, red, unused), at most 256 colours.</summary>
    public static (byte[] Palette, byte[] Indices) Indexed(RgbaImage picture)
    {
        var colours = new List<(byte, byte, byte)>();
        var indices = new byte[picture.Width * picture.Height];
        for (int i = 0; i < indices.Length; i++)
        {
            (byte, byte, byte) colour = (picture.Pixels[4 * i], picture.Pixels[4 * i + 1], picture.Pixels[4 * i + 2]);
            int index = colours.IndexOf(colour);
            if (index < 0)
            {
                index = colours.Count;
                colours.Add(colour);
            }

            indices[i] = (byte)index;
        }

        // A palette of 256 with biClrUsed 0, as the packed pictures have.
        byte[] palette = new byte[256 * 4];
        for (int i = 0; i < colours.Count; i++)
        {
            (palette[4 * i + 2], palette[4 * i + 1], palette[4 * i]) = colours[i];
        }

        return (palette, indices);
    }

    /// <summary>
    /// Rows packed as the engine reads them: each XORed with the row above it, then a byte per value other than 0 and a 0
    /// and a count for each run of 0s, which ends at the row's end.
    /// </summary>
    public static byte[] PackRows(byte[] values, int width)
    {
        var packed = new List<byte>();
        for (int y = 0; y < values.Length / width; y++)
        {
            for (int x = 0; x < width;)
            {
                byte value = (byte)(values[y * width + x] ^ (y > 0 ? values[(y - 1) * width + x] : 0));
                if (value != 0)
                {
                    packed.Add(value);
                    x++;
                    continue;
                }

                int run = 1;
                while (x + run < width && run < 255 && (values[y * width + x + run] ^ (y > 0 ? values[(y - 1) * width + x + run] : 0)) == 0)
                {
                    run++;
                }

                packed.AddRange([0, (byte)run]);
                x += run;
            }
        }

        return [.. packed];
    }

    /// <summary>
    /// A BMP file header and info header, and the palette after them (a multiple of 4 bytes; empty for 24 bits), for a
    /// picture of this size whose pixels follow. <c>biClrUsed</c> is 0 for a palette of 256, as the game's are.
    /// </summary>
    public static byte[] BitmapHeaders(int width, int height, int bitCount, byte[] palette, int imageSize)
    {
        byte[] headers = new byte[54];
        headers[0] = (byte)'B';
        headers[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(headers.AsSpan(2), 54 + palette.Length + imageSize);
        BinaryPrimitives.WriteInt32LittleEndian(headers.AsSpan(10), 54 + palette.Length);
        BinaryPrimitives.WriteInt32LittleEndian(headers.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(headers.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(headers.AsSpan(22), height);
        BinaryPrimitives.WriteInt16LittleEndian(headers.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(headers.AsSpan(28), (short)bitCount);
        BinaryPrimitives.WriteInt32LittleEndian(headers.AsSpan(34), imageSize);
        BinaryPrimitives.WriteInt32LittleEndian(headers.AsSpan(46), palette.Length == 1024 ? 0 : palette.Length / 4);
        return [.. headers, .. palette];
    }

    public GpkBuilder Add(string name, byte[] entry)
    {
        _pictures.Add((name, entry));
        return this;
    }

    /// <summary>The index and the pack.</summary>
    public (byte[] Index, byte[] Pack) Build()
    {
        int count = _pictures.Count;
        var names = new List<byte>();
        var nameOffsets = new int[count];
        for (int i = count - 1; i >= 0; i--)
        {
            nameOffsets[i] = names.Count;
            names.AddRange(Encoding.ASCII.GetBytes(_pictures[i].Name));
            names.Add(0);
        }

        byte[] index = new byte[4 + 8 * count + names.Count];
        BinaryPrimitives.WriteInt32LittleEndian(index, count);
        int offset = 0;
        for (int i = 0; i < count; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(index.AsSpan(4 + 4 * i), nameOffsets[i]);
            BinaryPrimitives.WriteInt32LittleEndian(index.AsSpan(4 + 4 * (count + i)), offset);
            offset += _pictures[i].Entry.Length;
        }

        names.CopyTo(index, 4 + 8 * count);
        return (index, [.. _pictures.SelectMany(p => p.Entry)]);
    }

    /// <summary>Writes the pack into a game folder's <c>dwq</c> as <c>NAME.gtb</c> and <c>NAME.gpk</c>.</summary>
    public void WriteTo(string gameDirectory, string name)
    {
        (byte[] index, byte[] pack) = Build();
        string folder = Path.Combine(gameDirectory, "dwq");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, name + ".gtb"), index);
        File.WriteAllBytes(Path.Combine(folder, name + ".gpk"), pack);
    }
}
