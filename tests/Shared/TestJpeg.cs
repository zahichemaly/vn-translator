using Vnt.Core.Images;

namespace Vnt.Testing;

/// <summary>
/// Writes baseline JPEG files for tests of vnt's decoder: YCbCr or grey, the luma's sampling factors of choice (chroma
/// 1×1), a restart interval, and the components in one scan or a scan each. Its Huffman tables cover every symbol with
/// codes of several lengths. With the default quantization of 1, a picture decodes to within a few steps of the original.
/// </summary>
internal static class TestJpeg
{
    /// <param name="Horizontal">The luma's horizontal sampling factor, 1 to 4; chroma is sampled once per MCU.</param>
    /// <param name="Grey">One component: the picture's luma.</param>
    /// <param name="RestartInterval">MCUs between restart markers; 0 for none.</param>
    /// <param name="ScanPerComponent">A scan for each component instead of one for all.</param>
    /// <param name="Quantization">The one value of every quantization table.</param>
    internal sealed record Options(
        int Horizontal = 1, int Vertical = 1, bool Grey = false, int RestartInterval = 0, bool ScanPerComponent = false, int Quantization = 1);

    private static readonly byte[] ZigZag =
    [
        0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5,
        12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51,
        58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
    ];

    /// <summary>The DC table: how many codes of each length 1 to 16, then the 12 sizes.</summary>
    private static readonly byte[] DcCounts = [0, 1, 3, 4, 3, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    private static readonly byte[] DcSymbols = [.. Enumerable.Range(0, 12).Select(i => (byte)i)];

    /// <summary>The AC table: every run and size, end of block and the run of 16 zeros: 4 codes of 4 bits, 8 of 6, 30 of 8 and 120 of 10.</summary>
    private static readonly byte[] AcCounts = [0, 0, 0, 4, 0, 8, 0, 30, 0, 120, 0, 0, 0, 0, 0, 0];

    private static readonly byte[] AcSymbols =
    [
        0x00, 0x01, 0x02, 0x11, 0xF0,
        .. Enumerable.Range(0, 16).SelectMany(run => Enumerable.Range(1, 10).Select(size => (byte)(run << 4 | size)))
            .Where(s => s is not (0x01 or 0x02 or 0x11)),
    ];

    public static byte[] Write(RgbaImage picture, Options? options = null)
    {
        options ??= new Options();
        int width = picture.Width, height = picture.Height;
        int h = options.Grey ? 1 : options.Horizontal, v = options.Grey ? 1 : options.Vertical;
        int mcusAcross = (width + 8 * h - 1) / (8 * h), mcusDown = (height + 8 * v - 1) / (8 * v);

        // The planes, padded to whole MCUs by repeating the last row and column; chroma averaged over h×v pixels.
        double[][] planes = new double[options.Grey ? 1 : 3][];
        int lumaWidth = mcusAcross * h * 8, lumaHeight = mcusDown * v * 8;
        planes[0] = new double[lumaWidth * lumaHeight];
        double[] cb = new double[lumaWidth * lumaHeight], cr = new double[lumaWidth * lumaHeight];
        for (int y = 0; y < lumaHeight; y++)
        {
            for (int x = 0; x < lumaWidth; x++)
            {
                int at = (Math.Min(y, height - 1) * width + Math.Min(x, width - 1)) * 4;
                double r = picture.Pixels[at], g = picture.Pixels[at + 1], b = picture.Pixels[at + 2];
                planes[0][y * lumaWidth + x] = 0.299 * r + 0.587 * g + 0.114 * b;
                cb[y * lumaWidth + x] = -0.168736 * r - 0.331264 * g + 0.5 * b + 128;
                cr[y * lumaWidth + x] = 0.5 * r - 0.418688 * g - 0.081312 * b + 128;
            }
        }

        int chromaWidth = lumaWidth / h, chromaHeight = lumaHeight / v;
        if (!options.Grey)
        {
            planes[1] = Shrink(cb, lumaWidth, h, v, chromaWidth, chromaHeight);
            planes[2] = Shrink(cr, lumaWidth, h, v, chromaWidth, chromaHeight);
        }

        var output = new MemoryStream();
        Marker(output, 0xD8);
        Segment(output, 0xDB, [0, .. Enumerable.Repeat((byte)options.Quantization, 64)]);
        var frame = new List<byte> { 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, (byte)planes.Length };
        for (int c = 0; c < planes.Length; c++)
        {
            frame.AddRange([(byte)(c + 1), (byte)(c == 0 ? h << 4 | v : 0x11), 0]);
        }

        Segment(output, 0xC0, [.. frame]);
        Segment(output, 0xC4, [0x00, .. DcCounts, .. DcSymbols, 0x10, .. AcCounts, .. AcSymbols]);
        if (options.RestartInterval > 0)
        {
            Segment(output, 0xDD, [(byte)(options.RestartInterval >> 8), (byte)options.RestartInterval]);
        }

        var dc = Codes(DcCounts, DcSymbols);
        var ac = Codes(AcCounts, AcSymbols);
        int[] sizes = [lumaWidth, chromaWidth, chromaWidth];
        if (options.ScanPerComponent || planes.Length == 1)
        {
            for (int c = 0; c < planes.Length; c++)
            {
                // A scan of one component covers the blocks the picture needs, not the padding to whole MCUs.
                int across = ((width * (c == 0 ? h : 1) + h - 1) / h + 7) / 8, down = ((height * (c == 0 ? v : 1) + v - 1) / v + 7) / 8;
                Segment(output, 0xDA, [1, (byte)(c + 1), 0x00, 0, 63, 0]);
                var bits = new BitWriter(output);
                int[] predictor = new int[1];
                for (int unit = 0; unit < across * down; unit++)
                {
                    Restart(bits, options.RestartInterval, unit, predictor);
                    WriteBlock(bits, planes[c], sizes[c], unit / across, unit % across, ref predictor[0], dc, ac, options.Quantization);
                }

                bits.Flush();
            }
        }
        else
        {
            Segment(output, 0xDA, [3, 1, 0x00, 2, 0x00, 3, 0x00, 0, 63, 0]);
            var bits = new BitWriter(output);
            int[] predictors = new int[3];
            for (int unit = 0; unit < mcusAcross * mcusDown; unit++)
            {
                Restart(bits, options.RestartInterval, unit, predictors);
                int row = unit / mcusAcross, column = unit % mcusAcross;
                for (int c = 0; c < 3; c++)
                {
                    int ch = c == 0 ? h : 1, cv = c == 0 ? v : 1;
                    for (int by = 0; by < cv; by++)
                    {
                        for (int bx = 0; bx < ch; bx++)
                        {
                            WriteBlock(bits, planes[c], sizes[c], row * cv + by, column * ch + bx, ref predictors[c], dc, ac, options.Quantization);
                        }
                    }
                }
            }

            bits.Flush();
        }

        Marker(output, 0xD9);
        return output.ToArray();
    }

    private static double[] Shrink(double[] plane, int stride, int h, int v, int width, int height)
    {
        var shrunk = new double[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double sum = 0;
                for (int dy = 0; dy < v; dy++)
                {
                    for (int dx = 0; dx < h; dx++)
                    {
                        sum += plane[(y * v + dy) * stride + x * h + dx];
                    }
                }

                shrunk[y * width + x] = sum / (h * v);
            }
        }

        return shrunk;
    }

    private static void Restart(BitWriter bits, int interval, int unit, int[] predictors)
    {
        if (interval > 0 && unit > 0 && unit % interval == 0)
        {
            bits.Flush();
            bits.Marker((byte)(0xD0 + (unit / interval - 1) % 8));
            Array.Clear(predictors);
        }
    }

    private static void WriteBlock(
        BitWriter bits, double[] plane, int stride, int blockRow, int blockColumn, ref int predictor,
        Dictionary<byte, (int Code, int Length)> dc, Dictionary<byte, (int Code, int Length)> ac, int quantization)
    {
        var coefficients = new int[64];
        for (int v = 0; v < 8; v++)
        {
            for (int u = 0; u < 8; u++)
            {
                double sum = 0;
                for (int y = 0; y < 8; y++)
                {
                    for (int x = 0; x < 8; x++)
                    {
                        sum += (plane[(blockRow * 8 + y) * stride + blockColumn * 8 + x] - 128)
                            * Math.Cos((2 * x + 1) * u * Math.PI / 16) * Math.Cos((2 * y + 1) * v * Math.PI / 16);
                    }
                }

                double scale = (u == 0 ? Math.Sqrt(0.5) : 1) * (v == 0 ? Math.Sqrt(0.5) : 1) / 4;
                coefficients[v * 8 + u] = (int)Math.Round(sum * scale / quantization);
            }
        }

        int difference = coefficients[0] - predictor;
        predictor = coefficients[0];
        int size = Size(difference);
        bits.Write(dc[(byte)size]);
        bits.Write(Magnitude(difference, size), size);
        int run = 0;
        for (int k = 1; k < 64; k++)
        {
            int value = coefficients[ZigZag[k]];
            if (value == 0)
            {
                run++;
                continue;
            }

            for (; run > 15; run -= 16)
            {
                bits.Write(ac[0xF0]);
            }

            size = Size(value);
            if (size > 10)
            {
                throw new InvalidOperationException("A coefficient is too large for a baseline JPEG: use a larger quantization for this picture.");
            }

            bits.Write(ac[(byte)(run << 4 | size)]);
            bits.Write(Magnitude(value, size), size);
            run = 0;
        }

        if (run > 0)
        {
            bits.Write(ac[0x00]);
        }
    }

    private static int Size(int value)
    {
        int size = 0;
        for (int magnitude = Math.Abs(value); magnitude > 0; magnitude >>= 1)
        {
            size++;
        }

        return size;
    }

    private static int Magnitude(int value, int size) => value >= 0 ? value : value + (1 << size) - 1;

    private static Dictionary<byte, (int Code, int Length)> Codes(byte[] counts, byte[] symbols)
    {
        var codes = new Dictionary<byte, (int, int)>();
        int code = 0, index = 0;
        for (int length = 1; length <= 16; length++)
        {
            for (int i = 0; i < counts[length - 1]; i++)
            {
                codes[symbols[index++]] = (code++, length);
            }

            code <<= 1;
        }

        return codes;
    }

    private static void Marker(Stream output, byte marker)
    {
        output.WriteByte(0xFF);
        output.WriteByte(marker);
    }

    private static void Segment(Stream output, byte marker, byte[] body)
    {
        Marker(output, marker);
        output.WriteByte((byte)((body.Length + 2) >> 8));
        output.WriteByte((byte)(body.Length + 2));
        output.Write(body);
    }

    /// <summary>Writes bits MSB first, stuffing a 0 after each 0xFF, and pads the last byte with 1s.</summary>
    private sealed class BitWriter(Stream output)
    {
        private int _bits;
        private int _count;

        public void Write((int Code, int Length) code) => Write(code.Code, code.Length);

        public void Write(int value, int count)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                _bits = (_bits << 1) | ((value >> i) & 1);
                if (++_count == 8)
                {
                    Emit();
                }
            }
        }

        public void Flush()
        {
            while (_count != 0)
            {
                Write(1, 1);
            }
        }

        public void Marker(byte marker)
        {
            output.WriteByte(0xFF);
            output.WriteByte(marker);
        }

        private void Emit()
        {
            output.WriteByte((byte)_bits);
            if (_bits == 0xFF)
            {
                output.WriteByte(0);
            }

            _bits = 0;
            _count = 0;
        }
    }
}
