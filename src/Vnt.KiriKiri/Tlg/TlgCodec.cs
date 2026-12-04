using System.Buffers.Binary;
using Vnt.Core.Images;

namespace Vnt.KiriKiri.Tlg;

/// <summary>
/// KiriKiri's TLG pictures. vnt reads and writes TLG5, the lossless format of the layers in a <c>.pimg</c>
/// (<see cref="Pimg.PimgImage"/>):
/// <list type="bullet">
/// <item><b>Header:</b> <c>TLG5.0\0raw\x1A</c>, the number of channels (3, or 4 with alpha), width, height, the rows
/// per block, then each block's size.</item>
/// <item><b>Blocks:</b> each holds its rows' blue, green, red and alpha planes one after another, each with a mark (0
/// when it's compressed) and its size.</item>
/// <item><b>Values:</b> every channel is stored as its difference from the pixel above, then from the pixel to the
/// left; blue and red also less green.</item>
/// <item><b>Compression:</b> an LZSS whose 4 KiB window starts as zeros and runs on from plane to plane through the
/// whole picture.</item>
/// </list>
/// A TLG5 may come wrapped in TLG0 (<c>TLG0.0\0sds\x1A</c>), which adds tags after it; a picture written in place of
/// such a one keeps the wrapper and its tags. TLG6 isn't read.
/// </summary>
internal static class TlgCodec
{
    private const int WindowSize = 4096;

    /// <summary>The rows per block KiriKiri writes.</summary>
    private const int BlockHeight = 4;

    private static ReadOnlySpan<byte> Tlg5Magic => "TLG5.0\0raw\u001a"u8;

    private static ReadOnlySpan<byte> Tlg6Magic => "TLG6.0\0raw\u001a"u8;

    private static ReadOnlySpan<byte> Tlg0Magic => "TLG0.0\0sds\u001a"u8;

    /// <summary>The picture in a TLG5 file, or a TLG0 file wrapping one.</summary>
    /// <exception cref="InvalidDataException">It isn't a TLG5 picture, or it's damaged; the message says why.</exception>
    public static RgbaImage Decode(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith(Tlg0Magic))
        {
            data = Unwrap(data, out _);
        }

        if (data.StartsWith(Tlg5Magic))
        {
            return DecodeTlg5(data);
        }

        throw new InvalidDataException(data.StartsWith(Tlg6Magic)
            ? "it's a TLG6 picture, which this version of vnt can't read"
            : "it isn't a TLG picture");
    }

    /// <summary>
    /// The picture as a TLG5 file with alpha, wrapped like <paramref name="original"/> when that is a TLG0 file, so
    /// its tags are kept.
    /// </summary>
    public static byte[] Encode(RgbaImage picture, ReadOnlySpan<byte> original = default)
    {
        byte[] tlg5 = EncodeTlg5(picture);
        if (!original.StartsWith(Tlg0Magic))
        {
            return tlg5;
        }

        Unwrap(original, out ReadOnlySpan<byte> tags);
        byte[] wrapped = new byte[Tlg0Magic.Length + 4 + tlg5.Length + tags.Length];
        Tlg0Magic.CopyTo(wrapped);
        BinaryPrimitives.WriteUInt32LittleEndian(wrapped.AsSpan(Tlg0Magic.Length), (uint)tlg5.Length);
        tlg5.CopyTo(wrapped.AsSpan(Tlg0Magic.Length + 4));
        tags.CopyTo(wrapped.AsSpan(Tlg0Magic.Length + 4 + tlg5.Length));
        return wrapped;
    }

    /// <summary>The TLG file inside a TLG0 wrapper, and the tags after it.</summary>
    private static ReadOnlySpan<byte> Unwrap(ReadOnlySpan<byte> data, out ReadOnlySpan<byte> tags)
    {
        int start = Tlg0Magic.Length + 4;
        if (data.Length < start)
        {
            throw Damaged();
        }

        uint length = BinaryPrimitives.ReadUInt32LittleEndian(data[Tlg0Magic.Length..]);
        if (length > (uint)(data.Length - start))
        {
            throw Damaged();
        }

        tags = data[(start + (int)length)..];
        return data.Slice(start, (int)length);
    }

    private static RgbaImage DecodeTlg5(ReadOnlySpan<byte> data)
    {
        if (data.Length < 24)
        {
            throw Damaged();
        }

        int colors = data[11];
        uint width = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        uint height = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
        uint blockHeight = BinaryPrimitives.ReadUInt32LittleEndian(data[20..]);
        if (colors is not (3 or 4))
        {
            throw new InvalidDataException($"its TLG5 picture has {colors} channels");
        }

        if (width == 0 || height == 0 || (ulong)width * height > RgbaImage.MaxPixels || blockHeight == 0)
        {
            throw new InvalidDataException($"its TLG5 picture's size, {width}×{height}, is damaged");
        }

        int w = (int)width, h = (int)height, rowsPerBlock = (int)Math.Min(blockHeight, height);
        long position = 24 + (((h - 1) / rowsPerBlock) + 1) * 4L; // After the block sizes, which aren't needed.
        byte[][] planes = new byte[colors][];
        for (int c = 0; c < colors; c++)
        {
            planes[c] = new byte[w * rowsPerBlock];
        }

        byte[] window = new byte[WindowSize];
        int windowPosition = 0;
        byte[] pixels = new byte[w * h * 4];
        for (int top = 0; top < h; top += rowsPerBlock)
        {
            int rows = Math.Min(rowsPerBlock, h - top);
            for (int c = 0; c < colors; c++)
            {
                if (position + 5 > data.Length)
                {
                    throw Damaged();
                }

                byte mark = data[(int)position];
                uint size = BinaryPrimitives.ReadUInt32LittleEndian(data[((int)position + 1)..]);
                position += 5;
                if (size > data.Length - position)
                {
                    throw Damaged();
                }

                ReadOnlySpan<byte> stored = data.Slice((int)position, (int)size);
                position += size;
                if (mark == 0)
                {
                    windowPosition = Unslide(stored, planes[c].AsSpan(0, rows * w), window, windowPosition);
                }
                else if (size <= planes[c].Length)
                {
                    stored.CopyTo(planes[c]);
                }
                else
                {
                    throw Damaged();
                }
            }

            Compose(planes, colors, w, top, rows, pixels);
        }

        return new RgbaImage(w, h, pixels);
    }

    /// <summary>Turns a block's planes of differences into its rows of pixels, from the rows above.</summary>
    private static void Compose(byte[][] planes, int colors, int width, int top, int rows, byte[] pixels)
    {
        byte[] blue = planes[0], green = planes[1], red = planes[2];
        byte[]? alpha = colors == 4 ? planes[3] : null;
        for (int row = 0; row < rows; row++)
        {
            int y = top + row;
            int line = y * width * 4;
            int above = line - (width * 4);
            byte b = 0, g = 0, r = 0, a = 0;
            for (int x = 0, at = row * width; x < width; x++, at++)
            {
                b += (byte)(blue[at] + green[at]);
                g += green[at];
                r += (byte)(red[at] + green[at]);
                int o = line + (x * 4);
                if (y == 0)
                {
                    pixels[o] = r;
                    pixels[o + 1] = g;
                    pixels[o + 2] = b;
                }
                else
                {
                    pixels[o] = (byte)(r + pixels[above + (x * 4)]);
                    pixels[o + 1] = (byte)(g + pixels[above + (x * 4) + 1]);
                    pixels[o + 2] = (byte)(b + pixels[above + (x * 4) + 2]);
                }

                if (alpha is null)
                {
                    pixels[o + 3] = 255;
                }
                else
                {
                    a += alpha[at];
                    pixels[o + 3] = y == 0 ? a : (byte)(a + pixels[above + (x * 4) + 3]);
                }
            }
        }
    }

    /// <summary>
    /// Decompresses one plane. Flags come in a byte before every 8 items, lowest bit first: 0 for a byte as it is, 1
    /// for a copy from the window, 2 bytes giving its position (12 bits) and length less 3 (4 bits; 15 means 18 plus
    /// the next byte). Returns the window's position for the next plane.
    /// </summary>
    private static int Unslide(ReadOnlySpan<byte> input, Span<byte> output, byte[] window, int r)
    {
        int i = 0, o = 0, flags = 0;
        while (i < input.Length)
        {
            flags >>= 1;
            if ((flags & 0x100) == 0)
            {
                flags = input[i++] | 0xFF00;
                if (i == input.Length)
                {
                    break;
                }
            }

            if ((flags & 1) == 0)
            {
                if (o >= output.Length)
                {
                    throw Damaged();
                }

                output[o++] = window[r] = input[i++];
                r = (r + 1) & (WindowSize - 1);
                continue;
            }

            if (i + 2 > input.Length)
            {
                throw Damaged();
            }

            int from = input[i] | ((input[i + 1] & 0x0F) << 8);
            int length = (input[i + 1] >> 4) + 3;
            i += 2;
            if (length == 18)
            {
                if (i >= input.Length)
                {
                    throw Damaged();
                }

                length += input[i++];
            }

            if (length > output.Length - o)
            {
                throw Damaged();
            }

            for (int k = 0; k < length; k++)
            {
                output[o++] = window[r] = window[from];
                from = (from + 1) & (WindowSize - 1);
                r = (r + 1) & (WindowSize - 1);
            }
        }

        return o == output.Length ? r : throw Damaged();
    }

    private static byte[] EncodeTlg5(RgbaImage picture)
    {
        int w = picture.Width, h = picture.Height;
        int blocks = ((h - 1) / BlockHeight) + 1;

        // Every plane of every block, in the order they're stored, after the window's starting zeros.
        byte[] stream = new byte[WindowSize + ((long)w * h * 4 <= int.MaxValue - WindowSize
            ? w * h * 4
            : throw new InvalidDataException($"a {w}×{h} picture is too large for TLG5"))];
        var planes = new List<(int Start, int Length)>(blocks * 4);
        byte[] pixels = picture.Pixels;
        int next = WindowSize;
        for (int top = 0; top < h; top += BlockHeight)
        {
            int rows = Math.Min(BlockHeight, h - top), length = rows * w;
            int blue = next, green = blue + length, red = green + length, alpha = red + length;
            for (int row = 0; row < rows; row++)
            {
                int y = top + row, line = y * w * 4, above = line - (w * 4);
                byte leftR = 0, leftG = 0, leftB = 0, leftA = 0;
                for (int x = 0; x < w; x++)
                {
                    int o = line + (x * 4);
                    byte r = (byte)(pixels[o] - (y == 0 ? 0 : pixels[above + (x * 4)]));
                    byte g = (byte)(pixels[o + 1] - (y == 0 ? 0 : pixels[above + (x * 4) + 1]));
                    byte b = (byte)(pixels[o + 2] - (y == 0 ? 0 : pixels[above + (x * 4) + 2]));
                    byte a = (byte)(pixels[o + 3] - (y == 0 ? 0 : pixels[above + (x * 4) + 3]));
                    byte dg = (byte)(g - leftG);
                    int at = (row * w) + x;
                    stream[blue + at] = (byte)((byte)(b - leftB) - dg);
                    stream[green + at] = dg;
                    stream[red + at] = (byte)((byte)(r - leftR) - dg);
                    stream[alpha + at] = (byte)(a - leftA);
                    (leftR, leftG, leftB, leftA) = (r, g, b, a);
                }
            }

            planes.AddRange([(blue, length), (green, length), (red, length), (alpha, length)]);
            next += length * 4;
        }

        using var output = new MemoryStream();
        output.Write(Tlg5Magic);
        Span<byte> number = stackalloc byte[4];
        output.WriteByte(4);
        foreach (int value in new[] { w, h, BlockHeight })
        {
            BinaryPrimitives.WriteInt32LittleEndian(number, value);
            output.Write(number);
        }

        long sizesAt = output.Position;
        output.Write(new byte[blocks * 4]);
        var compressor = new SlideCompressor(stream);
        var blockSizes = new int[blocks];
        for (int i = 0; i < planes.Count; i++)
        {
            byte[] packed = compressor.Compress(planes[i].Start, planes[i].Length);
            output.WriteByte(0);
            BinaryPrimitives.WriteInt32LittleEndian(number, packed.Length);
            output.Write(number);
            output.Write(packed);
            blockSizes[i / 4] += 5 + packed.Length;
        }

        byte[] result = output.ToArray();
        for (int i = 0; i < blocks; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan((int)sizesAt + (i * 4)), blockSizes[i]);
        }

        return result;
    }

    private static InvalidDataException Damaged() => new("its TLG picture is damaged");

    /// <summary>
    /// TLG5's LZSS, compressing the planes of one stream in turn: a plane may copy from anything in the 4 KiB before
    /// it, the window's starting zeros included. Greedy, with hash chains.
    /// </summary>
    private sealed class SlideCompressor(byte[] stream)
    {
        private const int MaxDistance = WindowSize - 1;
        private const int MinLength = 3;
        private const int MaxLength = 18 + 255;
        private const int HashBits = 16;
        private const int MaxChain = 48;

        private readonly int[] _head = CreateHeads();
        private readonly int[] _previous = new int[WindowSize];
        private int _inserted = 1;

        /// <summary>Compresses <c>stream[start..start + length]</c>; the window holds everything before it.</summary>
        public byte[] Compress(int start, int length)
        {
            using var output = new MemoryStream((length / 8) + 16);
            int end = start + length;
            long flagsAt = -1;
            int flag = 8, flags = 0;
            byte[] item = new byte[3];
            for (int p = start; p < end;)
            {
                if (flag == 8)
                {
                    if (flagsAt >= 0)
                    {
                        Patch(output, flagsAt, flags);
                    }

                    flagsAt = output.Position;
                    output.WriteByte(0);
                    flag = 0;
                    flags = 0;
                }

                Insert(p);
                (int matchLength, int matchFrom) = FindMatch(p, Math.Min(MaxLength, end - p));
                if (matchLength >= MinLength)
                {
                    flags |= 1 << flag;
                    int from = matchFrom & (WindowSize - 1);
                    item[0] = (byte)from;
                    if (matchLength >= 18)
                    {
                        item[1] = (byte)((from >> 8) | 0xF0);
                        item[2] = (byte)(matchLength - 18);
                        output.Write(item, 0, 3);
                    }
                    else
                    {
                        item[1] = (byte)((from >> 8) | ((matchLength - MinLength) << 4));
                        output.Write(item, 0, 2);
                    }

                    p += matchLength;
                }
                else
                {
                    output.WriteByte(stream[p]);
                    p++;
                }

                flag++;
            }

            if (flagsAt >= 0)
            {
                Patch(output, flagsAt, flags);
            }

            return output.ToArray();
        }

        private static int[] CreateHeads()
        {
            int[] heads = new int[1 << HashBits];
            Array.Fill(heads, -1);
            return heads;
        }

        private static void Patch(MemoryStream output, long at, int flags)
        {
            output.GetBuffer()[at] = (byte)flags;
        }

        private int Hash(int p) => ((stream[p] << 8) ^ (stream[p + 1] << 4) ^ stream[p + 2] ^ (stream[p + 2] << 11)) & ((1 << HashBits) - 1);

        /// <summary>Adds every position before <paramref name="upTo"/> to the hash chains.</summary>
        private void Insert(int upTo)
        {
            for (; _inserted < upTo && _inserted + 2 < stream.Length; _inserted++)
            {
                int hash = Hash(_inserted);
                _previous[_inserted & (WindowSize - 1)] = _head[hash];
                _head[hash] = _inserted;
            }

            _inserted = Math.Max(_inserted, upTo);
        }

        private (int Length, int From) FindMatch(int p, int maxLength)
        {
            if (maxLength < MinLength)
            {
                return (0, 0);
            }

            int bestLength = 0, bestFrom = 0;
            ReadOnlySpan<byte> wanted = stream.AsSpan(p, maxLength);
            int candidate = _head[Hash(p)];
            for (int chain = 0; candidate >= 0 && p - candidate <= MaxDistance && chain < MaxChain; chain++)
            {
                int length = stream.AsSpan(candidate, maxLength).CommonPrefixLength(wanted);
                if (length > bestLength)
                {
                    (bestLength, bestFrom) = (length, candidate);
                    if (length == maxLength)
                    {
                        break;
                    }
                }

                candidate = _previous[candidate & (WindowSize - 1)];
            }

            return (bestLength, bestFrom);
        }
    }
}
