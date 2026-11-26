using System.Buffers.Binary;
using Vnt.Core.Images;

namespace Vnt.ShiinaRio.S25;

/// <summary>
/// Writes frames of an <c>.S25</c> image (see <see cref="S25Image"/>), never incremental, laid out as the game's own
/// files are (dev-docs/games/libra.md, "Interface pictures"):
/// <list type="bullet">
/// <item><b>Frames</b> start at offsets divisible by 4.</item>
/// <item><b>Rows</b> start at even offsets, so they need no padding byte; identical rows of a frame are stored once.</item>
/// <item><b>Packets:</b> transparent runs (method 0), opaque pixels as a list (2) or a repeat (3), and pixels with
/// partial alpha as a list (4) or a repeat (5). The data of methods 3, 4 and 5 starts at an offset divisible by 4,
/// which the game's files always have, through the packet's padding bits.</item>
/// </list>
/// </summary>
internal static class S25Writer
{
    private const int MaxCount = 0x7FF;

    /// <summary>The shortest run of the same pixel written as a repeat instead of a list.</summary>
    private const int ShortestRepeat = 3;

    /// <summary>
    /// A new S25 file with <paramref name="slots"/> slots and these frames (slot → picture and where the game draws it);
    /// the other slots are empty.
    /// </summary>
    public static byte[] Create(int slots, IReadOnlyDictionary<int, (RgbaImage Picture, int X, int Y)> frames)
    {
        using var output = new MemoryStream();
        output.Write("S25\0"u8);
        WriteInt(output, slots);
        output.Write(new byte[4 * slots]);
        var offsets = new int[slots];
        foreach ((int slot, (RgbaImage picture, int x, int y)) in frames.OrderBy(f => f.Key))
        {
            offsets[slot] = AppendFrame(output, picture, x, y);
        }

        byte[] data = output.ToArray();
        for (int slot = 0; slot < slots; slot++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8 + (4 * slot)), offsets[slot]);
        }

        return data;
    }

    /// <summary>Appends a frame at the end of <paramref name="output"/> and returns its offset.</summary>
    public static int AppendFrame(MemoryStream output, RgbaImage picture, int x, int y)
    {
        output.Position = output.Length;
        Pad(output, 4);
        int frame = checked((int)output.Position);
        WriteInt(output, picture.Width);
        WriteInt(output, picture.Height);
        WriteInt(output, x);
        WriteInt(output, y);
        WriteInt(output, 0);
        int table = checked((int)output.Position);
        output.Write(new byte[4 * picture.Height]);

        var rowOffsets = new int[picture.Height];
        var written = new Dictionary<int, List<int>>();
        int stride = picture.Width * 4;
        for (int row = 0; row < picture.Height; row++)
        {
            ReadOnlySpan<byte> pixels = picture.Pixels.AsSpan(row * stride, stride);
            int hash = Hash(pixels);
            if (!written.TryGetValue(hash, out List<int>? candidates))
            {
                written[hash] = candidates = [];
            }

            int earlier = candidates.FindIndex(r => SameRow(picture, r, row));
            if (earlier >= 0)
            {
                rowOffsets[row] = rowOffsets[candidates[earlier]];
                continue;
            }

            rowOffsets[row] = AppendRow(output, pixels);
            candidates.Add(row);
        }

        byte[] buffer = output.GetBuffer();
        for (int row = 0; row < picture.Height; row++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(table + (4 * row)), rowOffsets[row]);
        }

        return frame;
    }

    /// <summary>Appends one row's length and packets at an even offset and returns that offset.</summary>
    private static int AppendRow(MemoryStream output, ReadOnlySpan<byte> pixels)
    {
        Pad(output, 2);
        int start = checked((int)output.Position);
        output.Write(stackalloc byte[2]);
        int width = pixels.Length / 4;
        var runs = new int[width];
        for (int i = width - 1; i >= 0; i--)
        {
            runs[i] = i + 1 < width && SamePixel(pixels, i, i + 1) ? runs[i + 1] + 1 : 1;
        }

        int x = 0;
        while (x < width)
        {
            byte alpha = pixels[(x * 4) + 3];
            int end = x + 1;
            if (alpha == 0)
            {
                while (end < width && pixels[(end * 4) + 3] == 0)
                {
                    end++;
                }

                WritePackets(output, 0, end - x, pixels, x);
            }
            else if (runs[x] >= ShortestRepeat)
            {
                end = x + runs[x];
                WritePackets(output, alpha == 255 ? 3 : 5, end - x, pixels, x);
            }
            else
            {
                bool opaque = alpha == 255;
                while (end < width && pixels[(end * 4) + 3] != 0 && (pixels[(end * 4) + 3] == 255) == opaque && runs[end] < ShortestRepeat)
                {
                    end++;
                }

                WritePackets(output, opaque ? 2 : 4, end - x, pixels, x);
            }

            x = end;
        }

        long length = output.Position - start - 2;
        if (length > ushort.MaxValue)
        {
            throw new InvalidDataException($"a picture {width} pixels wide is too wide for an S25 image");
        }

        byte[] buffer = output.GetBuffer();
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(start), (ushort)length);
        return start;
    }

    /// <summary>Packets of one method for <paramref name="count"/> pixels from <paramref name="x"/>, at most 2,047 each.</summary>
    private static void WritePackets(MemoryStream output, int method, int count, ReadOnlySpan<byte> pixels, int x)
    {
        Span<byte> header = stackalloc byte[2];
        while (count > 0)
        {
            int n = Math.Min(count, MaxCount);
            int skip = method is 3 or 4 or 5 ? (int)((4 - ((output.Position + 2) % 4)) % 4) : 0;
            BinaryPrimitives.WriteUInt16LittleEndian(header, (ushort)((method << 13) | (skip << 11) | n));
            output.Write(header);
            output.Write(new byte[skip]);
            int pixelCount = method switch { 2 or 4 => n, 3 or 5 => 1, _ => 0 };
            for (int i = 0; i < pixelCount; i++)
            {
                ReadOnlySpan<byte> p = pixels.Slice((x + i) * 4, 4);
                if (method is 4 or 5)
                {
                    output.WriteByte(p[3]);
                }

                output.WriteByte(p[2]);
                output.WriteByte(p[1]);
                output.WriteByte(p[0]);
            }

            Pad(output, 2);
            x += n;
            count -= n;
        }
    }

    /// <summary>Whether two pixels of a row look the same: equal, or both fully transparent.</summary>
    private static bool SamePixel(ReadOnlySpan<byte> pixels, int a, int b) => SamePixel(pixels.Slice(a * 4, 4), pixels.Slice(b * 4, 4));

    private static bool SamePixel(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b) => a.SequenceEqual(b) || (a[3] == 0 && b[3] == 0);

    /// <summary>Whether two rows of the picture look the same.</summary>
    private static bool SameRow(RgbaImage picture, int a, int b)
    {
        int stride = picture.Width * 4;
        ReadOnlySpan<byte> first = picture.Pixels.AsSpan(a * stride, stride);
        ReadOnlySpan<byte> second = picture.Pixels.AsSpan(b * stride, stride);
        for (int i = 0; i < stride; i += 4)
        {
            if (!SamePixel(first.Slice(i, 4), second.Slice(i, 4)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A hash of a row that ignores the colour of fully transparent pixels.</summary>
    private static int Hash(ReadOnlySpan<byte> pixels)
    {
        var hash = new HashCode();
        for (int i = 0; i < pixels.Length; i += 4)
        {
            hash.Add(pixels[i + 3] == 0 ? 0 : BinaryPrimitives.ReadInt32LittleEndian(pixels[i..]));
        }

        return hash.ToHashCode();
    }

    private static void Pad(MemoryStream output, int multiple)
    {
        while (output.Position % multiple != 0)
        {
            output.WriteByte(0);
        }
    }

    private static void WriteInt(Stream output, int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        output.Write(bytes);
    }
}
