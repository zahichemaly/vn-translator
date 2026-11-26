using System.Buffers.Binary;
using System.IO.Compression;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Images;

namespace Vnt.Core.Tests;

/// <summary>
/// vnt's own PNG writer and reader (<see cref="Png"/>). The kinds of PNG image editors save are built here from their
/// samples, with the PNG standard's layout, by code independent of the reader.
/// </summary>
[TestClass]
public sealed class PngTests
{
    private static RgbaImage Random(int width, int height, int seed)
    {
        var random = new Random(seed);
        var image = new RgbaImage(width, height);
        random.NextBytes(image.Pixels);
        for (int i = 0; i < image.Pixels.Length; i += 16)
        {
            image.Pixels[i + 3] = 255; // some opaque pixels, and runs of the same colour
        }

        return image;
    }

    [TestMethod]
    public void Encode_ThenDecode_GivesTheSamePixels()
    {
        foreach ((int width, int height) in new[] { (1, 1), (3, 2), (17, 5), (64, 33) })
        {
            RgbaImage image = Random(width, height, width);
            RgbaImage back = Png.Decode(Png.Encode(image));
            Assert.AreEqual(width, back.Width);
            Assert.AreEqual(height, back.Height);
            CollectionAssert.AreEqual(image.Pixels, back.Pixels, $"{width}×{height}");
        }
    }

    [TestMethod]
    public void Encode_WritesAnRgbaPng_TheSameEveryTime()
    {
        RgbaImage image = Random(20, 7, 3);
        byte[] png = Png.Encode(image);

        Assert.AreEqual(new ImageInfo("png", 20, 7), ImageInfo.Read(png));
        Assert.AreEqual(6, png[25], "Colour type 6: RGBA.");
        CollectionAssert.AreEqual(png, Png.Encode(image));
        Assert.IsTrue(png.AsSpan(png.Length - 12).StartsWith(new byte[] { 0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D' }));
        Assert.AreEqual(0xAE426082u, BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(png.Length - 4)), "The CRC of IEND.");
    }

    [TestMethod]
    public void Decode_ReadsGrey_AndGreyWithAlpha_AtEveryDepth()
    {
        // 1-bit: black and white; 2-bit: four greys; 16-bit keeps the high byte.
        AssertPixels(Build(0, 1, 3, 1, [[0b1010_0000]]), [(255, 255), (0, 255), (255, 255)]);
        AssertPixels(Build(0, 2, 4, 1, [[0b00_01_10_11]]), [(0, 255), (85, 255), (170, 255), (255, 255)]);
        AssertPixels(Build(0, 4, 2, 1, [[0x0F]]), [(0, 255), (255, 255)]);
        AssertPixels(Build(0, 16, 2, 1, [[0x12, 0x34, 0xAB, 0xCD]]), [(0x12, 255), (0xAB, 255)]);
        AssertPixels(Build(4, 8, 2, 1, [[10, 20, 30, 40]]), [(10, 20), (30, 40)]);

        // tRNS makes one grey value transparent.
        AssertPixels(Build(0, 8, 2, 1, [[7, 9]], transparency: [0, 9]), [(7, 255), (9, 0)]);
    }

    [TestMethod]
    public void Decode_ReadsRgb_AtBothDepths_WithItsTransparentColour()
    {
        RgbaImage rgb = Png.Decode(Build(2, 8, 2, 1, [[1, 2, 3, 4, 5, 6]], transparency: [0, 4, 0, 5, 0, 6]));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 255, 4, 5, 6, 0 }, rgb.Pixels);

        RgbaImage deep = Png.Decode(Build(6, 16, 1, 1, [[1, 0, 2, 0, 3, 0, 4, 0]]));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, deep.Pixels);
    }

    [TestMethod]
    public void Decode_ReadsPalettes_WithTheirAlpha()
    {
        byte[] palette = [255, 0, 0, 0, 255, 0, 0, 0, 255];
        RgbaImage image = Png.Decode(Build(3, 2, 3, 1, [[0b00_01_10_00]], palette: palette, transparency: [255, 128]));
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255, 0, 255, 0, 128, 0, 0, 255, 255 }, image.Pixels);

        Assert.ThrowsExactly<InvalidDataException>(() => Png.Decode(Build(3, 8, 1, 1, [[5]], palette: palette)), "A colour the palette lacks.");
    }

    [TestMethod]
    public void Decode_ReadsEveryRowFilter()
    {
        // The same 3×3 picture with each of the five filters on its rows.
        RgbaImage expected = Random(3, 3, 9);
        for (byte filter = 0; filter <= 4; filter++)
        {
            RgbaImage image = Png.Decode(BuildFiltered(expected, filter));
            CollectionAssert.AreEqual(expected.Pixels, image.Pixels, $"Filter {filter}.");
        }
    }

    [TestMethod]
    public void Decode_ReadsInterlacedPictures()
    {
        RgbaImage expected = Random(11, 9, 4);
        CollectionAssert.AreEqual(expected.Pixels, Png.Decode(BuildInterlaced(expected)).Pixels);

        RgbaImage tiny = Random(1, 1, 5);
        CollectionAssert.AreEqual(tiny.Pixels, Png.Decode(BuildInterlaced(tiny)).Pixels, "Passes with no pixels are empty.");
    }

    [TestMethod]
    public void Decode_ExplainsWhatsWrong()
    {
        byte[] good = Png.Encode(Random(4, 4, 1));
        Assert.AreEqual("it isn't a PNG file", Assert.ThrowsExactly<InvalidDataException>(() => Png.Decode(TestJpeg())).Message);
        Assert.AreEqual("the PNG file is cut short", Assert.ThrowsExactly<InvalidDataException>(() => Png.Decode(good.AsSpan(0, 40))).Message);

        byte[] damaged = (byte[])good.Clone();
        damaged.AsSpan(41, 6).Fill(0xFF);
        Assert.AreEqual("the PNG file's picture data is damaged", Assert.ThrowsExactly<InvalidDataException>(() => Png.Decode(damaged)).Message);

        byte[] wrongDepth = Build(2, 4, 1, 1, [[0]]);
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => Png.Decode(wrongDepth)).Message, "doesn't define");

        Assert.IsTrue(Png.Decode([.. good, 1, 2, 3]).LooksLike(Png.Decode(good)), "Bytes after IEND are ignored.");
    }

    [TestMethod]
    public void LooksLike_IgnoresTheColourOfTransparentPixels()
    {
        var a = new RgbaImage(2, 1, [1, 2, 3, 0, 9, 9, 9, 255]);
        var b = new RgbaImage(2, 1, [7, 7, 7, 0, 9, 9, 9, 255]);
        var c = new RgbaImage(2, 1, [1, 2, 3, 0, 9, 9, 8, 255]);

        Assert.IsTrue(a.LooksLike(b));
        Assert.IsFalse(a.LooksLike(c));
        Assert.IsFalse(a.LooksLike(new RgbaImage(1, 2, a.Pixels)), "Another size.");
    }

    private static void AssertPixels(byte[] png, (byte Grey, byte Alpha)[] expected)
    {
        RgbaImage image = Png.Decode(png);
        Assert.AreEqual(expected.Length, image.Width * image.Height);
        for (int i = 0; i < expected.Length; i++)
        {
            CollectionAssert.AreEqual(
                new byte[] { expected[i].Grey, expected[i].Grey, expected[i].Grey, expected[i].Alpha },
                image.Pixels.AsSpan(i * 4, 4).ToArray(),
                $"Pixel {i}.");
        }
    }

    private static byte[] TestJpeg() => [0xFF, 0xD8, 0xFF, 0xD9];

    /// <summary>A PNG of rows given as samples, each row unfiltered (filter 0).</summary>
    private static byte[] Build(
        byte colorType, byte depth, int width, int height, byte[][] rows, byte[]? palette = null, byte[]? transparency = null, bool interlaced = false)
    {
        var raw = new List<byte>();
        foreach (byte[] row in rows)
        {
            raw.Add(0);
            raw.AddRange(row);
        }

        return Assemble(colorType, depth, width, height, [.. raw], palette, transparency, interlaced);
    }

    /// <summary>An 8-bit RGBA PNG with every row filtered the same way.</summary>
    private static byte[] BuildFiltered(RgbaImage image, byte filter)
    {
        int stride = image.Width * 4;
        var raw = new List<byte>();
        for (int y = 0; y < image.Height; y++)
        {
            raw.Add(filter);
            for (int i = 0; i < stride; i++)
            {
                int x = image.Pixels[(y * stride) + i];
                int a = i >= 4 ? image.Pixels[(y * stride) + i - 4] : 0;
                int b = y > 0 ? image.Pixels[((y - 1) * stride) + i] : 0;
                int c = i >= 4 && y > 0 ? image.Pixels[((y - 1) * stride) + i - 4] : 0;
                int p = a + b - c;
                int paeth = Math.Abs(p - a) <= Math.Abs(p - b) && Math.Abs(p - a) <= Math.Abs(p - c) ? a : Math.Abs(p - b) <= Math.Abs(p - c) ? b : c;
                int predicted = filter switch { 1 => a, 2 => b, 3 => (a + b) / 2, 4 => paeth, _ => 0 };
                raw.Add((byte)(x - predicted));
            }
        }

        return Assemble(6, 8, image.Width, image.Height, [.. raw], null, null, false);
    }

    /// <summary>An 8-bit RGBA PNG interlaced with Adam7, each pass's rows unfiltered.</summary>
    private static byte[] BuildInterlaced(RgbaImage image)
    {
        int[][] passes = [[0, 0, 8, 8], [4, 0, 8, 8], [0, 4, 4, 8], [2, 0, 4, 4], [0, 2, 2, 4], [1, 0, 2, 2], [0, 1, 1, 2]];
        var raw = new List<byte>();
        foreach (int[] pass in passes)
        {
            for (int y = pass[1]; y < image.Height; y += pass[3])
            {
                var row = new List<byte>();
                for (int x = pass[0]; x < image.Width; x += pass[2])
                {
                    row.AddRange(image.Pixels.AsSpan(((y * image.Width) + x) * 4, 4).ToArray());
                }

                if (row.Count > 0)
                {
                    raw.Add(0);
                    raw.AddRange(row);
                }
            }
        }

        return Assemble(6, 8, image.Width, image.Height, [.. raw], null, null, true);
    }

    private static byte[] Assemble(
        byte colorType, byte depth, int width, int height, byte[] raw, byte[]? palette, byte[]? transparency, bool interlaced)
    {
        using var output = new MemoryStream();
        output.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9], header[12]) = (depth, colorType, interlaced ? (byte)1 : (byte)0);
        Chunk(output, "IHDR", header);
        if (palette is not null)
        {
            Chunk(output, "PLTE", palette);
        }

        if (transparency is not null)
        {
            Chunk(output, "tRNS", transparency);
        }

        Chunk(output, "tEXt", "Comment\0made by the test"u8.ToArray());
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        // Split over two IDAT chunks, as some editors do.
        byte[] data = compressed.ToArray();
        Chunk(output, "IDAT", data[..(data.Length / 2)]);
        Chunk(output, "IDAT", data[(data.Length / 2)..]);
        Chunk(output, "IEND", []);
        return output.ToArray();
    }

    /// <summary>A chunk with a zero CRC: vnt doesn't check CRCs.</summary>
    private static void Chunk(Stream output, string type, byte[] body)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, body.Length);
        output.Write(length);
        output.Write(System.Text.Encoding.ASCII.GetBytes(type));
        output.Write(body);
        output.Write(new byte[4]);
    }
}
