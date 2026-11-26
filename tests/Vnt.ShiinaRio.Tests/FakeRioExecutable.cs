using System.Buffers.Binary;
using System.IO.Compression;
using Vnt.ShiinaRio.Warc;

namespace Vnt.ShiinaRio.Tests;

/// <summary>
/// Builds a small stand-in for a Shiina Rio executable, laid out like the test game's BR.EXE (dev-docs/games/bloody-rondo.md,
/// "The keys inside BR.EXE"): a PE file whose <c>.data</c> section holds the key string; the image, a JPEG followed
/// by a Shift-JIS text, its zero byte and padding to 4 bytes; a 48×48 PNG region; and the five helper numbers, all
/// XORed with a key that repeats every 256 bytes. Everything is generated from a seed; nothing comes from a real game.
/// </summary>
internal static class FakeRioExecutable
{
    private const int DataSize = 0x20000;
    private const int DataOffset = 0x400;
    private const int KeyStringAt = 0x2345;

    /// <summary>Our own text in the place of BR.EXE's notice: "this picture is for tests".</summary>
    public const string Notice = "この画像はテスト用です";

    /// <summary>
    /// Keys made from <paramref name="seed"/>: the image is a JPEG plus <paramref name="notice"/>, if any, and then,
    /// as in version 2.50 (dev-docs/games/libra.md), the notice's zero byte and an extra block of
    /// <paramref name="extra"/> random bytes.
    /// </summary>
    public static WarcScheme Scheme(int seed, int version = 2480, string? notice = Notice, int extra = 0, string executable = "GAME.EXE")
    {
        var random = new Random(seed);
        byte[] image = [.. Jpeg(random), .. RioText.ShiftJis.GetBytes(notice ?? "")];
        if (extra > 0)
        {
            image = [.. image, 0, .. Bytes(random, extra)];
        }

        byte[] region = Bytes(random, WarcScheme.RegionBytes);
        uint[] helper = Enumerable.Range(0, 5).Select(_ => (uint)random.NextInt64(1, uint.MaxValue)).ToArray();
        return new WarcScheme(version, image, region, helper, executable);
    }

    /// <summary>
    /// Writes the executable holding <paramref name="scheme"/>'s keys, with <paramref name="helperSkip"/> bytes between
    /// the PNG and the helper numbers (the test games have 0 and 4; the search tries up to 28). Without
    /// <paramref name="filler"/>, the image is followed by a zero byte and padding, as in BR.EXE; with it, by that
    /// many random bytes, as the v2.50 game's extra block is.
    /// </summary>
    public static void Write(string path, WarcScheme scheme, int helperSkip = 0, int seed = 1, int filler = 0)
    {
        var data = new byte[DataSize];
        int at = KeyStringAt;
        at += Copy("Crypt Type Yoshikun - Copyright(C) 2000 Y.Yamada/STUDIO "u8, data, at);
        at += Copy([0x82, 0xE6, 0x82, 0xB5, 0x82, 0xAD, 0x82, 0xF1], data, at); // よしくん
        at += 0x40;
        at += Copy(scheme.Image, data, at);
        if (filler > 0)
        {
            at += Copy(Bytes(new Random(seed + 1), filler), data, at);
        }
        else
        {
            at = (at + 1 + 3) & ~3; // the text's zero byte, then padding
        }

        at += Copy(Png(scheme.Region), data, at);
        at += Copy(Enumerable.Repeat((byte)0xCC, helperSkip).ToArray(), data, at);
        foreach (uint word in scheme.Helper)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), word);
            at += 4;
        }

        byte[] key = Bytes(new Random(seed), 256);
        for (int i = 0; i < data.Length; i++)
        {
            data[i] ^= key[i % key.Length];
        }

        File.WriteAllBytes(path, Pe(data));
    }

    /// <summary>A PE file with a <c>.text</c> section and the given <c>.data</c> section.</summary>
    public static byte[] Pe(byte[] data)
    {
        const int pe = 0x80, optionalSize = 0xE0;
        var file = new byte[DataOffset + data.Length];
        file[0] = (byte)'M';
        file[1] = (byte)'Z';
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(0x3C), pe);
        "PE\0\0"u8.CopyTo(file.AsSpan(pe));
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(pe + 4), 0x14C);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(pe + 6), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(pe + 20), optionalSize);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(pe + 24), 0x10B);
        Section(file, pe + 24 + optionalSize, ".text"u8, virtualSize: 0, rawSize: 0, rawOffset: 0);

        // Like BR.EXE, the section is larger in memory than in the file; only the file's part is read.
        Section(file, pe + 24 + optionalSize + 40, ".data"u8, virtualSize: 0x900000, rawSize: data.Length, rawOffset: DataOffset);
        data.CopyTo(file, DataOffset);
        return file;
    }

    private static void Section(byte[] file, int at, ReadOnlySpan<byte> name, int virtualSize, int rawSize, int rawOffset)
    {
        name.CopyTo(file.AsSpan(at));
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(at + 8), virtualSize);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(at + 16), rawSize);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(at + 20), rawOffset);
    }

    /// <summary>
    /// A JPEG's markers around random entropy-coded data: an APP0 segment, a scan header, data with a stuffed 0xFF
    /// byte and a restart marker, and the end marker.
    /// </summary>
    public static byte[] Jpeg(Random random)
    {
        var jpeg = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
        jpeg.AddRange("JFIF\0"u8.ToArray());
        jpeg.AddRange(Bytes(random, 9));
        jpeg.AddRange([0xFF, 0xDA, 0x00, 0x08, 1, 1, 0, 0, 0x3F, 0]);
        for (int i = 0; i < 3; i++)
        {
            jpeg.AddRange(Bytes(random, 300).Select(b => b == 0xFF ? (byte)0xFE : b));
            jpeg.AddRange(i == 1 ? [0xFF, 0xD3] : [0xFF, 0x00]);
        }

        jpeg.AddRange([0xFF, 0xD9]);
        return [.. jpeg];
    }

    /// <summary>
    /// The region as a 48×48 8-bit RGBA PNG, each row with a different one of the five filters. The checksums are
    /// left as zeros: vnt doesn't read them.
    /// </summary>
    public static byte[] Png(byte[] bgra)
    {
        const int side = WarcScheme.RegionSide, stride = side * 4;
        byte[] rgba = bgra.ToArray();
        for (int i = 0; i < rgba.Length; i += 4)
        {
            (rgba[i], rgba[i + 2]) = (rgba[i + 2], rgba[i]);
        }

        var filtered = new byte[(stride + 1) * side];
        for (int y = 0; y < side; y++)
        {
            int filter = y % 5;
            filtered[y * (stride + 1)] = (byte)filter;
            for (int i = 0; i < stride; i++)
            {
                int left = i >= 4 ? rgba[y * stride + i - 4] : 0;
                int up = y > 0 ? rgba[(y - 1) * stride + i] : 0;
                int upLeft = y > 0 && i >= 4 ? rgba[(y - 1) * stride + i - 4] : 0;
                int predicted = filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => up,
                    3 => (left + up) >> 1,
                    _ => Paeth(left, up, upLeft),
                };
                filtered[y * (stride + 1) + 1 + i] = (byte)(rgba[y * stride + i] - predicted);
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(filtered);
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, side);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), side);
        header[8] = 8; // bits per channel
        header[9] = 6; // RGBA

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(png, "IHDR"u8, header);
        Chunk(png, "IDAT"u8, compressed.ToArray());
        Chunk(png, "IEND"u8, []);
        return png.ToArray();
    }

    private static void Chunk(Stream png, ReadOnlySpan<byte> type, byte[] body)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, body.Length);
        png.Write(length);
        png.Write(type);
        png.Write(body);
        png.Write(new byte[4]);
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static int Copy(ReadOnlySpan<byte> source, byte[] destination, int at)
    {
        source.CopyTo(destination.AsSpan(at));
        return source.Length;
    }

    private static byte[] Bytes(Random random, int count)
    {
        var bytes = new byte[count];
        random.NextBytes(bytes);
        return bytes;
    }
}
