using System.Buffers.Binary;
using System.IO.Compression;

namespace Vnt.ShiinaRio.Warc;

/// <summary>
/// Reads the region image the game's executable holds as a PNG: 8-bit RGBA, not interlaced, with the five PNG
/// row filters. Only what this one image needs; anything else gives null.
/// </summary>
internal static class RegionPng
{
    public static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The length of the PNG starting at <paramref name="png"/>'s first byte (through IEND), or -1.</summary>
    public static int Length(ReadOnlySpan<byte> png)
    {
        if (!png.StartsWith(Signature))
        {
            return -1;
        }

        int at = Signature.Length;
        while (at + 12 <= png.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png[at..]);
            if (length < 0 || at + 12L + length > png.Length)
            {
                return -1;
            }

            bool end = png.Slice(at + 4, 4).SequenceEqual("IEND"u8);
            at += 12 + length;
            if (end)
            {
                return at;
            }
        }

        return -1;
    }

    /// <summary>The pixels as blue, green, red, alpha, row by row from the top; null for other kinds of PNG.</summary>
    public static byte[]? DecodeBgra(ReadOnlySpan<byte> png, int width, int height)
    {
        int total = Length(png);
        if (total < 0)
        {
            return null;
        }

        using var compressed = new MemoryStream();
        bool header = false;
        for (int at = Signature.Length; at < total;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png[at..]);
            ReadOnlySpan<byte> type = png.Slice(at + 4, 4);
            ReadOnlySpan<byte> body = png.Slice(at + 8, length);
            if (type.SequenceEqual("IHDR"u8))
            {
                header = BinaryPrimitives.ReadInt32BigEndian(body) == width
                    && BinaryPrimitives.ReadInt32BigEndian(body[4..]) == height
                    && body[8] == 8 && body[9] == 6 && body[12] == 0; // 8-bit RGBA, not interlaced
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                compressed.Write(body);
            }

            at += 12 + length;
        }

        if (!header)
        {
            return null;
        }

        const int bytesPerPixel = 4;
        int stride = width * bytesPerPixel;
        var filtered = new byte[(stride + 1) * height];
        try
        {
            compressed.Position = 0;
            using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
            zlib.ReadExactly(filtered);
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            return null;
        }

        var pixels = new byte[stride * height];
        for (int y = 0; y < height; y++)
        {
            byte filter = filtered[y * (stride + 1)];
            ReadOnlySpan<byte> row = filtered.AsSpan(y * (stride + 1) + 1, stride);
            Span<byte> output = pixels.AsSpan(y * stride, stride);
            ReadOnlySpan<byte> above = y > 0 ? pixels.AsSpan((y - 1) * stride, stride) : new byte[stride];
            for (int i = 0; i < stride; i++)
            {
                int left = i >= bytesPerPixel ? output[i - bytesPerPixel] : 0;
                int up = above[i];
                int upLeft = i >= bytesPerPixel ? above[i - bytesPerPixel] : 0;
                int predicted = filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => up,
                    3 => (left + up) >> 1,
                    4 => Paeth(left, up, upLeft),
                    _ => -1,
                };
                if (predicted < 0)
                {
                    return null;
                }

                output[i] = (byte)(row[i] + predicted);
            }
        }

        for (int i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]); // RGBA → BGRA
        }

        return pixels;
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
