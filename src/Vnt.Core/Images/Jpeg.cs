using System.Buffers.Binary;

namespace Vnt.Core.Images;

/// <summary>
/// Reads baseline JPEG files: sequential, Huffman-coded, 8 bits per sample, the kind games' own decoders read (SystemNNN's
/// reads nothing else). Grey or YCbCr pictures, any sampling factors, restart intervals, and the components in one scan
/// or several. Progressive, arithmetic-coded, lossless, 12-bit and CMYK files aren't read. Colours may differ by a step
/// or two from other decoders', which round the inverse DCT differently; chroma is enlarged by repeating samples.
/// </summary>
public static class Jpeg
{
    /// <summary>Whether the data starts like a JPEG file.</summary>
    public static bool IsJpeg(ReadOnlySpan<byte> data) => data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF;

    /// <summary>The picture in a baseline JPEG file, every pixel opaque.</summary>
    /// <exception cref="InvalidDataException">The data isn't a JPEG file vnt can read; the message says why.</exception>
    public static RgbaImage Decode(ReadOnlySpan<byte> data)
    {
        if (!IsJpeg(data))
        {
            throw new InvalidDataException("it isn't a JPEG file");
        }

        try
        {
            return new Decoder(data.ToArray()).Decode();
        }
        catch (IndexOutOfRangeException)
        {
            throw new InvalidDataException("the JPEG file is cut short");
        }
    }

    /// <summary>For each place in the zigzag order a block's values are stored in, its place in rows of 8.</summary>
    private static readonly byte[] ZigZag =
    [
        0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5,
        12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51,
        58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
    ];

    /// <summary>The inverse DCT's weights: <c>[x * 8 + u]</c> is C(u)/2 · cos((2x + 1)uπ/16).</summary>
    private static readonly double[] Cosines = MakeCosines();

    private static double[] MakeCosines()
    {
        var cosines = new double[64];
        for (int x = 0; x < 8; x++)
        {
            for (int u = 0; u < 8; u++)
            {
                double scale = u == 0 ? Math.Sqrt(0.5) : 1;
                cosines[x * 8 + u] = scale / 2 * Math.Cos((2 * x + 1) * u * Math.PI / 16);
            }
        }

        return cosines;
    }

    /// <summary>A Huffman table, as codes of each length (JPEG's canonical layout, ITU T.81 annex C).</summary>
    private sealed class Huffman
    {
        private readonly int[] _maxCode = new int[18];
        private readonly int[] _offset = new int[17];
        private readonly byte[] _values;

        public Huffman(ReadOnlySpan<byte> counts, byte[] values)
        {
            _values = values;
            int code = 0, index = 0;
            for (int length = 1; length <= 16; length++)
            {
                _offset[length] = index - code;
                code += counts[length - 1];
                index += counts[length - 1];
                _maxCode[length] = counts[length - 1] == 0 ? -1 : code - 1;
                if (code > 1 << length)
                {
                    throw new InvalidDataException("the JPEG file has a damaged Huffman table");
                }

                code <<= 1;
            }

            _maxCode[17] = int.MaxValue;
        }

        public byte Decode(ref BitReader bits)
        {
            int code = 0;
            for (int length = 1; length <= 16; length++)
            {
                code = (code << 1) | bits.Bit();
                if (code <= _maxCode[length])
                {
                    return _values[code + _offset[length]];
                }
            }

            throw new InvalidDataException("the JPEG file's picture data is damaged");
        }
    }

    /// <summary>Reads the bits of a scan, MSB first, skipping the 0 stuffed after each 0xFF and stopping at a marker.</summary>
    private struct BitReader(byte[] data, int position)
    {
        private int _bits;
        private int _count;

        public int Position { get; private set; } = position;

        public int Bit()
        {
            if (_count == 0)
            {
                _bits = NextByte();
                _count = 8;
            }

            _count--;
            return (_bits >> _count) & 1;
        }

        public int Bits(int count)
        {
            int value = 0;
            for (int i = 0; i < count; i++)
            {
                value = (value << 1) | Bit();
            }

            return value;
        }

        /// <summary>Drops the bits left in the current byte, for a restart marker or the scan's end.</summary>
        public void Align() => _count = 0;

        private int NextByte()
        {
            if (Position >= data.Length)
            {
                return 0; // Past the end: the scan is cut short, and the rest reads as zeros.
            }

            byte value = data[Position];
            if (value != 0xFF)
            {
                Position++;
                return value;
            }

            byte next = Position + 1 < data.Length ? data[Position + 1] : (byte)0xD9;
            if (next == 0)
            {
                Position += 2;
                return 0xFF;
            }

            return 0; // A marker: the scan's data has run out, so what's left of it reads as zeros.
        }
    }

    private sealed class Component(int id, int horizontal, int vertical, int table)
    {
        public int Id { get; } = id;

        public int Horizontal { get; } = horizontal;

        public int Vertical { get; } = vertical;

        public int Table { get; } = table;

        /// <summary>The samples, in rows of <see cref="Stride"/>, padded to whole MCUs.</summary>
        public byte[] Samples { get; set; } = [];

        public int Stride { get; set; }

        /// <summary>The blocks that hold the picture, the padding to whole MCUs left out (a scan of this component alone covers these).</summary>
        public int BlocksAcross { get; set; }

        public int BlocksDown { get; set; }

        public Huffman? Dc { get; set; }

        public Huffman? Ac { get; set; }

        public int Predictor { get; set; }
    }

    private sealed class Decoder(byte[] data)
    {
        private readonly int[]?[] _quantization = new int[4][];
        private readonly Huffman?[] _dc = new Huffman[4];
        private readonly Huffman?[] _ac = new Huffman[4];
        private readonly int[] _block = new int[64];
        private readonly double[] _rows = new double[64];
        private Component[] _components = [];
        private int _width;
        private int _height;
        private int _maxHorizontal;
        private int _maxVertical;
        private int _mcusAcross;
        private int _mcusDown;
        private int _restartInterval;
        private int _adobeTransform = -1;
        private bool _scanned;

        public RgbaImage Decode()
        {
            int at = 2;
            while (true)
            {
                if (at + 2 > data.Length)
                {
                    break; // No end marker: what was read is the picture.
                }

                if (data[at] != 0xFF)
                {
                    throw new InvalidDataException("the JPEG file is damaged: a marker was expected");
                }

                byte marker = data[at + 1];
                at += 2;
                if (marker == 0xFF)
                {
                    at--; // Fill byte.
                    continue;
                }

                if (marker == 0xD9)
                {
                    break;
                }

                if (marker is 0x01 or (>= 0xD0 and <= 0xD7))
                {
                    continue;
                }

                int length = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(at));
                if (length < 2 || at + length > data.Length)
                {
                    throw new InvalidDataException("the JPEG file is cut short");
                }

                ReadOnlySpan<byte> body = data.AsSpan(at + 2, length - 2);
                switch (marker)
                {
                    case 0xC0 or 0xC1:
                        ReadFrame(body);
                        break;
                    case 0xC4:
                        ReadHuffmanTables(body);
                        break;
                    case 0xDB:
                        ReadQuantizationTables(body);
                        break;
                    case 0xDD:
                        _restartInterval = BinaryPrimitives.ReadUInt16BigEndian(body);
                        break;
                    case 0xEE when body.Length >= 12 && body.StartsWith("Adobe"u8):
                        _adobeTransform = body[11];
                        break;
                    case 0xDA:
                        at = ReadScan(body, at + length);
                        continue;
                    case >= 0xC2 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC:
                        throw new InvalidDataException("it's a progressive, lossless or arithmetic-coded JPEG, not a baseline one");
                }

                at += length;
            }

            if (!_scanned)
            {
                throw new InvalidDataException("the JPEG file has no picture data");
            }

            return ToRgba();
        }

        private void ReadFrame(ReadOnlySpan<byte> body)
        {
            if (_components.Length > 0)
            {
                throw new InvalidDataException("the JPEG file has more than one frame");
            }

            if (body[0] != 8)
            {
                throw new InvalidDataException($"it's a {body[0]}-bit JPEG; only 8-bit ones are read");
            }

            _height = BinaryPrimitives.ReadUInt16BigEndian(body[1..]);
            _width = BinaryPrimitives.ReadUInt16BigEndian(body[3..]);
            int count = body[5];
            if (_width == 0 || _height == 0 || (long)_width * _height > RgbaImage.MaxPixels)
            {
                throw new InvalidDataException($"the JPEG file gives its size as {_width}×{_height}");
            }

            if (count is not (1 or 3))
            {
                throw new InvalidDataException($"it's a JPEG of {count} colour components; only grey and colour (YCbCr) ones are read");
            }

            _components = new Component[count];
            for (int i = 0; i < count; i++)
            {
                ReadOnlySpan<byte> component = body.Slice(6 + 3 * i, 3);
                int horizontal = component[1] >> 4, vertical = component[1] & 15;
                if (horizontal is < 1 or > 4 || vertical is < 1 or > 4 || component[2] > 3)
                {
                    throw new InvalidDataException("the JPEG file's frame header is damaged");
                }

                _components[i] = new Component(component[0], horizontal, vertical, component[2]);
            }

            _maxHorizontal = _components.Max(c => c.Horizontal);
            _maxVertical = _components.Max(c => c.Vertical);
            _mcusAcross = (_width + 8 * _maxHorizontal - 1) / (8 * _maxHorizontal);
            _mcusDown = (_height + 8 * _maxVertical - 1) / (8 * _maxVertical);
            foreach (Component component in _components)
            {
                component.Stride = _mcusAcross * component.Horizontal * 8;
                component.Samples = new byte[component.Stride * _mcusDown * component.Vertical * 8];
                component.BlocksAcross = ((_width * component.Horizontal + _maxHorizontal - 1) / _maxHorizontal + 7) / 8;
                component.BlocksDown = ((_height * component.Vertical + _maxVertical - 1) / _maxVertical + 7) / 8;
            }
        }

        private void ReadHuffmanTables(ReadOnlySpan<byte> body)
        {
            while (body.Length > 0)
            {
                int kind = body[0] >> 4, slot = body[0] & 15;
                if (kind > 1 || slot > 3 || body.Length < 17)
                {
                    throw new InvalidDataException("the JPEG file has a damaged Huffman table");
                }

                ReadOnlySpan<byte> counts = body.Slice(1, 16);
                int total = 0;
                foreach (byte count in counts)
                {
                    total += count;
                }

                var table = new Huffman(counts, body.Slice(17, total).ToArray());
                (kind == 0 ? _dc : _ac)[slot] = table;
                body = body[(17 + total)..];
            }
        }

        private void ReadQuantizationTables(ReadOnlySpan<byte> body)
        {
            while (body.Length > 0)
            {
                bool wide = body[0] >> 4 == 1;
                int slot = body[0] & 15;
                if (body[0] >> 4 > 1 || slot > 3)
                {
                    throw new InvalidDataException("the JPEG file has a damaged quantization table");
                }

                var table = new int[64];
                for (int i = 0; i < 64; i++)
                {
                    table[i] = wide ? BinaryPrimitives.ReadUInt16BigEndian(body[(1 + 2 * i)..]) : body[1 + i];
                }

                _quantization[slot] = table;
                body = body[(wide ? 129 : 65)..];
            }
        }

        /// <summary>Decodes a scan whose header is <paramref name="header"/> and whose data starts at <paramref name="at"/>; returns where its data ends.</summary>
        private int ReadScan(ReadOnlySpan<byte> header, int at)
        {
            if (_components.Length == 0)
            {
                throw new InvalidDataException("the JPEG file's picture data comes before its frame header");
            }

            int count = header[0];
            var scan = new Component[count];
            for (int i = 0; i < count; i++)
            {
                int id = header[1 + 2 * i], tables = header[2 + 2 * i];
                Component component = _components.FirstOrDefault(c => c.Id == id)
                    ?? throw new InvalidDataException("the JPEG file's scan names a component its frame doesn't have");
                component.Dc = _dc[tables >> 4] ?? throw new InvalidDataException("the JPEG file's scan uses a Huffman table it doesn't define");
                component.Ac = _ac[tables & 15] ?? throw new InvalidDataException("the JPEG file's scan uses a Huffman table it doesn't define");
                component.Predictor = 0;
                scan[i] = component;
            }

            var bits = new BitReader(data, at);
            bool single = count == 1;
            int across = single ? scan[0].BlocksAcross : _mcusAcross;
            int down = single ? scan[0].BlocksDown : _mcusDown;
            int units = across * down;
            for (int unit = 0; unit < units; unit++)
            {
                if (_restartInterval > 0 && unit > 0 && unit % _restartInterval == 0)
                {
                    Restart(ref bits, scan);
                }

                int row = unit / across, column = unit % across;
                if (single)
                {
                    DecodeBlock(ref bits, scan[0], row, column);
                    continue;
                }

                foreach (Component component in scan)
                {
                    for (int v = 0; v < component.Vertical; v++)
                    {
                        for (int h = 0; h < component.Horizontal; h++)
                        {
                            DecodeBlock(ref bits, component, row * component.Vertical + v, column * component.Horizontal + h);
                        }
                    }
                }
            }

            _scanned = true;
            bits.Align();
            int end = bits.Position;
            while (end + 1 < data.Length && !(data[end] == 0xFF && data[end + 1] is not 0 and not (>= 0xD0 and <= 0xD7)))
            {
                end++; // Past anything left of the scan, such as a last restart marker.
            }

            return end;
        }

        /// <summary>At a restart marker: the bits start again at a byte, after the marker, and so do the DC predictions.</summary>
        private void Restart(ref BitReader bits, Component[] scan)
        {
            bits.Align();
            int at = bits.Position;
            while (at + 1 < data.Length && !(data[at] == 0xFF && data[at + 1] is not 0 and not 0xFF))
            {
                at++; // Anything left of the interval's data.
            }

            if (at + 1 < data.Length && data[at + 1] is >= 0xD0 and <= 0xD7)
            {
                at += 2; // Another marker means the restart is missing: the rest then reads as zeros.
            }

            bits = new BitReader(data, at);
            foreach (Component component in scan)
            {
                component.Predictor = 0;
            }
        }

        private void DecodeBlock(ref BitReader bits, Component component, int blockRow, int blockColumn)
        {
            Span<int> block = _block;
            block.Clear();
            int size = component.Dc!.Decode(ref bits);
            if (size > 16)
            {
                throw new InvalidDataException("the JPEG file's picture data is damaged");
            }

            component.Predictor += Extend(bits.Bits(size), size);
            block[0] = component.Predictor;
            for (int k = 1; k < 64;)
            {
                byte symbol = component.Ac!.Decode(ref bits);
                int run = symbol >> 4, length = symbol & 15;
                if (length == 0)
                {
                    if (run != 15)
                    {
                        break; // End of block.
                    }

                    k += 16;
                    continue;
                }

                k += run;
                if (k > 63)
                {
                    throw new InvalidDataException("the JPEG file's picture data is damaged");
                }

                block[ZigZag[k]] = Extend(bits.Bits(length), length);
                k++;
            }

            int[] quantization = _quantization[component.Table]
                ?? throw new InvalidDataException("the JPEG file uses a quantization table it doesn't define");
            for (int k = 0; k < 64; k++)
            {
                block[ZigZag[k]] *= quantization[k];
            }

            Inverse(block, component.Samples.AsSpan(blockRow * 8 * component.Stride + blockColumn * 8), component.Stride);
        }

        private static int Extend(int value, int size) =>
            size == 0 ? 0 : value < 1 << (size - 1) ? value - (1 << size) + 1 : value;

        /// <summary>The inverse DCT of a block (values in rows of 8), shifted to 0–255 and written in rows of <paramref name="stride"/>.</summary>
        private void Inverse(Span<int> block, Span<byte> output, int stride)
        {
            bool flat = true;
            for (int i = 1; i < 64 && flat; i++)
            {
                flat = block[i] == 0;
            }

            if (flat)
            {
                byte value = Clamp(block[0] / 8.0 + 128);
                for (int y = 0; y < 8; y++)
                {
                    output.Slice(y * stride, 8).Fill(value);
                }

                return;
            }

            // Rows first: _rows[v * 8 + x] = Σu C(u)/2 cos(...) F(v, u).
            for (int v = 0; v < 8; v++)
            {
                for (int x = 0; x < 8; x++)
                {
                    double sum = 0;
                    for (int u = 0; u < 8; u++)
                    {
                        sum += Cosines[x * 8 + u] * block[v * 8 + u];
                    }

                    _rows[v * 8 + x] = sum;
                }
            }

            for (int x = 0; x < 8; x++)
            {
                for (int y = 0; y < 8; y++)
                {
                    double sum = 0;
                    for (int v = 0; v < 8; v++)
                    {
                        sum += Cosines[y * 8 + v] * _rows[v * 8 + x];
                    }

                    output[y * stride + x] = Clamp(sum + 128);
                }
            }
        }

        private static byte Clamp(double value) => value <= 0 ? (byte)0 : value >= 255 ? (byte)255 : (byte)Math.Round(value, MidpointRounding.AwayFromZero);

        private RgbaImage ToRgba()
        {
            var pixels = new byte[_width * _height * 4];
            Component first = _components[0];
            // Colour is YCbCr, unless an Adobe marker says it isn't transformed or the components are named R, G and B.
            bool rgb = _components.Length == 3
                && (_adobeTransform == 0 || (_adobeTransform < 0 && _components[0].Id == 'R' && _components[1].Id == 'G' && _components[2].Id == 'B'));
            for (int y = 0; y < _height; y++)
            {
                for (int x = 0; x < _width; x++)
                {
                    int at = (y * _width + x) * 4;
                    double luma = Sample(first, x, y);
                    if (_components.Length == 1)
                    {
                        pixels[at] = pixels[at + 1] = pixels[at + 2] = (byte)luma;
                    }
                    else if (rgb)
                    {
                        pixels[at] = (byte)luma;
                        pixels[at + 1] = Sample(_components[1], x, y);
                        pixels[at + 2] = Sample(_components[2], x, y);
                    }
                    else
                    {
                        double blue = Sample(_components[1], x, y) - 128.0, red = Sample(_components[2], x, y) - 128.0;
                        pixels[at] = Clamp(luma + 1.402 * red);
                        pixels[at + 1] = Clamp(luma - 0.344136 * blue - 0.714136 * red);
                        pixels[at + 2] = Clamp(luma + 1.772 * blue);
                    }

                    pixels[at + 3] = 255;
                }
            }

            return new RgbaImage(_width, _height, pixels);
        }

        /// <summary>A component's sample at a pixel of the picture: its own, or the nearest when it has fewer.</summary>
        private byte Sample(Component component, int x, int y) =>
            component.Samples[y * component.Vertical / _maxVertical * component.Stride + x * component.Horizontal / _maxHorizontal];
    }
}
