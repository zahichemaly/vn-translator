using System.Buffers.Binary;
using System.IO.Compression;

namespace Vnt.Core.Images;

/// <summary>
/// Writes and reads PNG files, for pictures vnt converts from a game's own format so they can be edited in any image
/// editor. Writing gives 8-bit RGBA. Reading takes what image editors save: every colour type and bit depth of the
/// PNG standard, with or without interlacing. Only the picture is kept; colour profiles, gamma and text are ignored.
/// </summary>
public static class Png
{
    private static ReadOnlySpan<byte> Signature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Whether the data starts like a PNG file.</summary>
    public static bool IsPng(ReadOnlySpan<byte> data) => data.StartsWith(Signature);

    /// <summary>The picture as an 8-bit RGBA PNG, without interlacing. The same picture always gives the same bytes.</summary>
    public static byte[] Encode(RgbaImage image)
    {
        using var output = new MemoryStream();
        output.Write(Signature);

        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, image.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], image.Height);
        header[8] = 8; // bits per sample
        header[9] = 6; // RGBA
        WriteChunk(output, "IHDR"u8, header);

        using (var compressed = new MemoryStream())
        {
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                WriteFiltered(zlib, image);
            }

            WriteChunk(output, "IDAT"u8, compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
        }

        WriteChunk(output, "IEND"u8, []);
        return output.ToArray();
    }

    /// <summary>The picture in a PNG file.</summary>
    /// <exception cref="InvalidDataException">The data isn't a PNG file vnt can read; the message says why.</exception>
    public static RgbaImage Decode(ReadOnlySpan<byte> data)
    {
        if (!IsPng(data))
        {
            throw new InvalidDataException("it isn't a PNG file");
        }

        Header? header = null;
        byte[]? palette = null;
        byte[]? transparency = null;
        using var compressed = new MemoryStream();
        int at = Signature.Length;
        bool ended = false;
        while (!ended)
        {
            if (at + 12 > data.Length)
            {
                throw new InvalidDataException("the PNG file is cut short");
            }

            int length = BinaryPrimitives.ReadInt32BigEndian(data[at..]);
            if (length < 0 || at + 12L + length > data.Length)
            {
                throw new InvalidDataException("the PNG file is cut short");
            }

            ReadOnlySpan<byte> type = data.Slice(at + 4, 4);
            ReadOnlySpan<byte> body = data.Slice(at + 8, length);
            if (type.SequenceEqual("IHDR"u8))
            {
                header = Header.Read(body);
            }
            else if (type.SequenceEqual("PLTE"u8))
            {
                palette = body.ToArray();
            }
            else if (type.SequenceEqual("tRNS"u8))
            {
                transparency = body.ToArray();
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                compressed.Write(body);
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                ended = true;
            }

            at += 12 + length;
        }

        if (header is null)
        {
            throw new InvalidDataException("the PNG file has no header");
        }

        if (header.ColorType == 3 && palette is null)
        {
            throw new InvalidDataException("the PNG file has no palette");
        }

        byte[] filtered = Inflate(compressed, header.FilteredLength());
        return header.ToRgba(filtered, palette, transparency);
    }

    private static byte[] Inflate(MemoryStream compressed, long length)
    {
        if (length > int.MaxValue)
        {
            throw new InvalidDataException("the picture is too large");
        }

        var filtered = new byte[length];
        try
        {
            compressed.Position = 0;
            using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
            zlib.ReadExactly(filtered);
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            throw new InvalidDataException("the PNG file's picture data is damaged");
        }

        return filtered;
    }

    /// <summary>The rows, each with the filter that gives the smallest sum of differences, the usual PNG heuristic.</summary>
    private static void WriteFiltered(Stream output, RgbaImage image)
    {
        int stride = image.Width * 4;
        var previous = new byte[stride];
        var best = new byte[stride + 1];
        var trial = new byte[stride + 1];
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.Pixels.AsSpan(y * stride, stride);
            long bestSum = long.MaxValue;
            for (byte filter = 0; filter <= 4; filter++)
            {
                trial[0] = filter;
                long sum = 0;
                for (int i = 0; i < stride; i++)
                {
                    int left = i >= 4 ? row[i - 4] : 0;
                    int upLeft = i >= 4 ? previous[i - 4] : 0;
                    byte value = (byte)(row[i] - Predict(filter, left, previous[i], upLeft));
                    trial[i + 1] = value;
                    sum += value < 128 ? value : 256 - value;
                }

                if (sum < bestSum)
                {
                    bestSum = sum;
                    trial.CopyTo(best, 0);
                }
            }

            output.Write(best);
            row.CopyTo(previous);
        }
    }

    private static int Predict(int filter, int left, int up, int upLeft) => filter switch
    {
        1 => left,
        2 => up,
        3 => (left + up) >> 1,
        4 => Paeth(left, up, upLeft),
        _ => 0,
    };

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> body)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, body.Length);
        output.Write(number);
        output.Write(type);
        output.Write(body);
        uint crc = Crc32.Update(Crc32.Update(0xFFFFFFFFu, type), body) ^ 0xFFFFFFFFu;
        BinaryPrimitives.WriteUInt32BigEndian(number, crc);
        output.Write(number);
    }

    /// <summary>The PNG header and how to turn its rows into RGBA.</summary>
    private sealed record Header(int Width, int Height, int BitDepth, int ColorType, bool Interlaced)
    {
        /// <summary>The seven passes of Adam7 interlacing: first column and row, then the steps between them.</summary>
        private static readonly (int X, int Y, int StepX, int StepY)[] Passes =
            [(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)];

        public static Header Read(ReadOnlySpan<byte> body)
        {
            if (body.Length < 13)
            {
                throw new InvalidDataException("the PNG file's header is damaged");
            }

            var header = new Header(
                BinaryPrimitives.ReadInt32BigEndian(body), BinaryPrimitives.ReadInt32BigEndian(body[4..]), body[8], body[9], body[12] == 1);
            bool depthFits = header.ColorType switch
            {
                0 => header.BitDepth is 1 or 2 or 4 or 8 or 16,
                3 => header.BitDepth is 1 or 2 or 4 or 8,
                2 or 4 or 6 => header.BitDepth is 8 or 16,
                _ => false,
            };
            if (!depthFits || body[10] != 0 || body[11] != 0 || body[12] > 1)
            {
                throw new InvalidDataException("the PNG file uses a kind of picture the PNG standard doesn't define");
            }

            if (header.Width <= 0 || header.Height <= 0 || (long)header.Width * header.Height > RgbaImage.MaxPixels)
            {
                throw new InvalidDataException($"the picture's size, {header.Width}×{header.Height}, is too large or empty");
            }

            return header;
        }

        private int Channels => ColorType switch { 0 or 3 => 1, 2 => 3, 4 => 2, _ => 4 };

        /// <summary>Bytes per pixel for filtering, at least 1.</summary>
        private int FilterStep => Math.Max(1, Channels * BitDepth / 8);

        private long RowBytes(int width) => (width * (long)Channels * BitDepth + 7) / 8;

        /// <summary>The length of the filtered data: every row of every pass, each with its filter byte.</summary>
        public long FilteredLength()
        {
            if (!Interlaced)
            {
                return Height * (1 + RowBytes(Width));
            }

            long total = 0;
            foreach ((int width, int height) in PassSizes())
            {
                total += width == 0 ? 0 : height * (1 + RowBytes(width));
            }

            return total;
        }

        private IEnumerable<(int Width, int Height)> PassSizes() =>
            Passes.Select(p => ((Width - p.X + p.StepX - 1) / p.StepX, (Height - p.Y + p.StepY - 1) / p.StepY))
                .Select(s => s.Item1 <= 0 || s.Item2 <= 0 ? (0, 0) : s);

        public RgbaImage ToRgba(byte[] filtered, byte[]? palette, byte[]? transparency)
        {
            var image = new RgbaImage(Width, Height);
            if (!Interlaced)
            {
                Unfilter(filtered, 0, Width, Height, (x, y) => (x, y), image, palette, transparency);
                return image;
            }

            int at = 0;
            int pass = 0;
            foreach ((int width, int height) in PassSizes())
            {
                (int x0, int y0, int stepX, int stepY) = Passes[pass++];
                if (width == 0)
                {
                    continue;
                }

                at = Unfilter(filtered, at, width, height, (x, y) => (x0 + x * stepX, y0 + y * stepY), image, palette, transparency);
            }

            return image;
        }

        /// <summary>Unfilters one pass (the whole picture without interlacing) into the image; returns where it ended.</summary>
        private int Unfilter(
            byte[] filtered, int at, int width, int height, Func<int, int, (int X, int Y)> place, RgbaImage image, byte[]? palette, byte[]? transparency)
        {
            int stride = (int)RowBytes(width);
            int step = FilterStep;
            var previous = new byte[stride];
            var row = new byte[stride];
            for (int y = 0; y < height; y++)
            {
                byte filter = filtered[at];
                if (filter > 4)
                {
                    throw new InvalidDataException("the PNG file's picture data is damaged");
                }

                ReadOnlySpan<byte> source = filtered.AsSpan(at + 1, stride);
                for (int i = 0; i < stride; i++)
                {
                    int left = i >= step ? row[i - step] : 0;
                    int upLeft = i >= step ? previous[i - step] : 0;
                    row[i] = (byte)(source[i] + Predict(filter, left, previous[i], upLeft));
                }

                for (int x = 0; x < width; x++)
                {
                    (int px, int py) = place(x, y);
                    WritePixel(row, x, image.Pixels.AsSpan((py * Width + px) * 4, 4), palette, transparency);
                }

                (previous, row) = (row, previous);
                at += 1 + stride;
            }

            return at;
        }

        /// <summary>A sample of <see cref="BitDepth"/> bits: the <paramref name="index"/>th of the row.</summary>
        private int Sample(ReadOnlySpan<byte> row, int index) => BitDepth switch
        {
            8 => row[index],
            16 => (row[index * 2] << 8) | row[(index * 2) + 1],
            _ => (row[index * BitDepth / 8] >> (8 - BitDepth - (index * BitDepth % 8))) & ((1 << BitDepth) - 1),
        };

        /// <summary>A sample scaled to 8 bits: 16-bit samples keep their high byte, small ones are spread over 0–255.</summary>
        private byte Scaled(int sample) => BitDepth switch
        {
            16 => (byte)(sample >> 8),
            8 => (byte)sample,
            _ => (byte)(sample * 255 / ((1 << BitDepth) - 1)),
        };

        private void WritePixel(ReadOnlySpan<byte> row, int x, Span<byte> pixel, byte[]? palette, byte[]? transparency)
        {
            int first = x * Channels;
            switch (ColorType)
            {
                case 0:
                {
                    int gray = Sample(row, first);
                    pixel[0] = pixel[1] = pixel[2] = Scaled(gray);
                    pixel[3] = transparency is { Length: >= 2 } && gray == BinaryPrimitives.ReadUInt16BigEndian(transparency) ? (byte)0 : (byte)255;
                    break;
                }

                case 2:
                {
                    int r = Sample(row, first), g = Sample(row, first + 1), b = Sample(row, first + 2);
                    (pixel[0], pixel[1], pixel[2]) = (Scaled(r), Scaled(g), Scaled(b));
                    bool clear = transparency is { Length: >= 6 }
                        && r == BinaryPrimitives.ReadUInt16BigEndian(transparency)
                        && g == BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(2))
                        && b == BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(4));
                    pixel[3] = clear ? (byte)0 : (byte)255;
                    break;
                }

                case 3:
                {
                    int index = Sample(row, first);
                    if ((index * 3) + 2 >= palette!.Length)
                    {
                        throw new InvalidDataException("the PNG file uses a colour its palette doesn't have");
                    }

                    (pixel[0], pixel[1], pixel[2]) = (palette[index * 3], palette[(index * 3) + 1], palette[(index * 3) + 2]);
                    pixel[3] = transparency is not null && index < transparency.Length ? transparency[index] : (byte)255;
                    break;
                }

                case 4:
                    pixel[0] = pixel[1] = pixel[2] = Scaled(Sample(row, first));
                    pixel[3] = Scaled(Sample(row, first + 1));
                    break;

                default:
                    for (int c = 0; c < 4; c++)
                    {
                        pixel[c] = Scaled(Sample(row, first + c));
                    }

                    break;
            }
        }
    }

    /// <summary>The CRC-32 PNG chunks end with (the ZIP polynomial).</summary>
    private static class Crc32
    {
        private static readonly uint[] Table = Build();

        public static uint Update(uint crc, ReadOnlySpan<byte> data)
        {
            foreach (byte b in data)
            {
                crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
            }

            return crc;
        }

        private static uint[] Build()
        {
            var table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                }

                table[n] = c;
            }

            return table;
        }
    }
}
