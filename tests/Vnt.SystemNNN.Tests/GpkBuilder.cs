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

    public GpkBuilder Bmp(string name, byte[] bmp) => Add(name, [.. BmpNoteHeader(), .. bmp]);

    /// <summary>A packed BMP with its mask after it, which vnt can't read yet.</summary>
    public GpkBuilder Masked(string name) =>
        Add(name, [.. Header("PACKBMP+MASK", "3A", 4, 2, 2), 1, 2, 3, 4, 9, 9, 9]);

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
