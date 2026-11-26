using System.Buffers.Binary;
using Vnt.Core.Images;

namespace Vnt.ShiinaRio.S25;

/// <summary>
/// One frame of an <c>.S25</c> file: where its header is, its size, where the game draws it, and the file offset of
/// each of its rows. Rows may be shared with other frames, and repeated within one.
/// </summary>
internal sealed record S25Frame(int Offset, int Width, int Height, int X, int Y, uint Flags, int[] Rows)
{
    /// <summary>The frame's rows are delta-coded (see <see cref="S25Image"/>).</summary>
    public bool Incremental => (Flags & S25Image.IncrementalFlag) != 0;
}

/// <summary>
/// Shiina Rio's <c>.S25</c> image file, which holds the frames of one screen or animation: a background, buttons and
/// their highlighted versions, captions, numbers. Read with our own code from the layout described in
/// dev-docs/games/libra.md ("Interface pictures"), checked against the three test games.
/// <list type="bullet">
/// <item><b>File:</b> <c>S25\0</c>, the number of slots, then one 4-byte file offset per slot, 0 for an empty slot.
/// The game refers to frames by slot number.</item>
/// <item><b>Frame:</b> width, height, x, y (where the game draws it) and flags, 4 bytes each, then one file offset per
/// row.</item>
/// <item><b>Row:</b> its length in 2 bytes, a padding byte when that leaves an odd offset, then packets. Each packet
/// starts at an even offset with 2 bytes: the method in the top 3 bits, then 2 bits of padding to skip before its data,
/// then the pixel count (0 means a 4-byte count follows). Method 2 lists blue-green-red pixels, 3 repeats one, 4 lists
/// alpha-blue-green-red pixels, 5 repeats one, and the others leave pixels transparent. Alpha is straight.</item>
/// <item><b>Incremental frames</b> (flags bit 31, from engine 2.50): in methods 2 and 4 each byte is stored as the
/// difference from the same byte of the pixel before. The engine undoes the difference once for every reference to a
/// row in the whole file, so a row that several frames share is stored differenced that many times. Decoding it once
/// gives a garbled picture (checked on the sixth test game's title screen).</item>
/// </list>
/// Writing never changes a frame in place: <see cref="Replace"/> appends the new frames and points their slots at
/// them, leaving the old data unused, so every other frame keeps its bytes.
/// </summary>
internal sealed class S25Image : IImageContainer
{
    public const uint IncrementalFlag = 0x80000000;

    private const int HeaderSize = 8;
    private const int FrameHeaderSize = 20;
    private const int MaxSlots = 0xFFFFF;

    private static ReadOnlySpan<byte> Magic => "S25\0"u8;

    private readonly byte[] _data;
    private readonly int[] _slots;
    private readonly Dictionary<int, S25Frame> _frames = [];
    private readonly Dictionary<string, int> _pictures = new(StringComparer.Ordinal);

    /// <summary>How often each row offset is referenced, over every slot: how many times the engine undoes the difference.</summary>
    private readonly Dictionary<int, int> _rowReferences = [];

    /// <summary>Rows already decoded, as RGBA, by offset, width and whether they're incremental.</summary>
    private readonly Dictionary<(int Row, int Width, bool Incremental), byte[]> _decodedRows = [];

    private S25Image(byte[] data)
    {
        _data = data;
        if (data.Length < HeaderSize || !data.AsSpan().StartsWith(Magic))
        {
            throw new InvalidDataException("it isn't an S25 image");
        }

        int count = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
        if (count < 0 || count > MaxSlots || HeaderSize + (4L * count) > data.Length)
        {
            throw new InvalidDataException("its list of frames is damaged");
        }

        _slots = new int[count];
        var names = new List<string>();
        for (int slot = 0; slot < count; slot++)
        {
            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(HeaderSize + (4 * slot)));
            if (offset == 0)
            {
                continue;
            }

            if (offset > int.MaxValue)
            {
                throw new InvalidDataException($"frame {slot} lies outside the file");
            }

            _slots[slot] = (int)offset;
            if (!_frames.ContainsKey((int)offset))
            {
                S25Frame frame = ReadFrame(data, (int)offset, slot);
                _frames[(int)offset] = frame;
                if (frame.Width > 0)
                {
                    string name = PictureName(slot);
                    _pictures[name] = slot;
                    names.Add(name);
                }
            }

            foreach (int row in _frames[(int)offset].Rows)
            {
                _rowReferences[row] = _rowReferences.GetValueOrDefault(row) + 1;
            }
        }

        Pictures = names;
    }

    /// <summary>
    /// The non-empty slots, each named by its number with at least 4 digits, such as <c>0011</c>. A frame several slots
    /// point at is one picture, named after the first.
    /// </summary>
    public IReadOnlyList<string> Pictures { get; }

    /// <summary>The frames, by the offset of their header.</summary>
    internal IReadOnlyDictionary<int, S25Frame> Frames => _frames;

    public static bool IsS25(ReadOnlySpan<byte> data) => data.StartsWith(Magic);

    /// <summary>Reads the file's frame list and frame headers.</summary>
    /// <exception cref="InvalidDataException">It isn't an S25 file, or its frames are damaged.</exception>
    public static S25Image Open(byte[] data) => new(data);

    public static string PictureName(int slot) => slot.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The frame in a slot, or null for an empty one.</summary>
    public S25Frame? Frame(int slot) => slot >= 0 && slot < _slots.Length && _slots[slot] != 0 ? _frames[_slots[slot]] : null;

    public RgbaImage Decode(string name) =>
        _pictures.TryGetValue(name, out int slot)
            ? Decode(_frames[_slots[slot]])
            : throw new InvalidDataException($"it has no frame '{name}'");

    private RgbaImage Decode(S25Frame frame)
    {
        var image = new RgbaImage(frame.Width, frame.Height);
        int stride = frame.Width * 4;
        for (int y = 0; y < frame.Height; y++)
        {
            // Rows repeat within frames and are shared between them; an incremental row shared by many frames takes as
            // many passes to decode, so each is decoded once.
            var key = (frame.Rows[y], frame.Width, frame.Incremental);
            if (!_decodedRows.TryGetValue(key, out byte[]? row))
            {
                row = DecodeRow(frame, frame.Rows[y]);
                _decodedRows[key] = row;
            }

            row.CopyTo(image.Pixels, y * stride);
        }

        return image;
    }

    /// <summary>One row as RGBA, undoing an incremental frame's differences as often as the engine does.</summary>
    private byte[] DecodeRow(S25Frame frame, int rowOffset)
    {
        byte[] packets = RowData(rowOffset);
        if (frame.Incremental)
        {
            int times = _rowReferences.GetValueOrDefault(rowOffset, 1);
            foreach (Packet packet in Packets(packets, frame.Width))
            {
                int size = packet.Method switch { 2 => 3, 4 => 4, _ => 0 };
                int end = Math.Min(packets.Length, packet.Data + (packet.Count * size));
                for (int t = 0; size > 0 && t < times; t++)
                {
                    for (int i = packet.Data + size; i < end; i++)
                    {
                        packets[i] += packets[i - size];
                    }
                }
            }
        }

        var pixels = new byte[frame.Width * 4];
        int x = 0;
        foreach (Packet packet in Packets(packets, frame.Width))
        {
            ReadOnlySpan<byte> data = packets.AsSpan(Math.Min(packet.Data, packets.Length));
            for (int i = 0; i < packet.Count; i++, x++)
            {
                Span<byte> pixel = pixels.AsSpan(x * 4, 4);
                switch (packet.Method)
                {
                    case 2 when data.Length >= (i * 3) + 3:
                        (pixel[0], pixel[1], pixel[2], pixel[3]) = (data[(i * 3) + 2], data[(i * 3) + 1], data[i * 3], 255);
                        break;
                    case 3 when data.Length >= 3:
                        (pixel[0], pixel[1], pixel[2], pixel[3]) = (data[2], data[1], data[0], 255);
                        break;
                    case 4 when data.Length >= (i * 4) + 4:
                        (pixel[0], pixel[1], pixel[2], pixel[3]) = (data[(i * 4) + 3], data[(i * 4) + 2], data[(i * 4) + 1], data[i * 4]);
                        break;
                    case 5 when data.Length >= 4:
                        (pixel[0], pixel[1], pixel[2], pixel[3]) = (data[3], data[2], data[1], data[0]);
                        break;
                }
            }
        }

        return pixels;
    }

    /// <summary>A row's packets, after its length and padding, as a copy (decoding changes incremental rows).</summary>
    private byte[] RowData(int rowOffset)
    {
        int length = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(rowOffset));
        int start = rowOffset + 2;
        if ((start & 1) != 0)
        {
            start++;
            length--;
        }

        length = Math.Clamp(length, 0, _data.Length - start);
        return _data.AsSpan(start, length).ToArray();
    }

    /// <param name="Data">Where the packet's pixels start in the row's data.</param>
    private readonly record struct Packet(int Method, int Count, int Data);

    /// <summary>The packets of a row of <paramref name="width"/> pixels; counts past the row's end are cut to fit.</summary>
    private static IEnumerable<Packet> Packets(byte[] row, int width)
    {
        int at = 0;
        int left = width;
        while (left > 0 && at + 2 <= row.Length)
        {
            ushort header = BinaryPrimitives.ReadUInt16LittleEndian(row.AsSpan(at));
            at += 2 + ((header >> 11) & 3);
            int count = header & 0x7FF;
            if (count == 0)
            {
                if (at + 4 > row.Length)
                {
                    yield break;
                }

                count = BinaryPrimitives.ReadInt32LittleEndian(row.AsSpan(at));
                at += 4;
            }

            count = count < 0 || count > left ? left : count;
            int method = header >> 13;
            yield return new Packet(method, count, at);
            left -= count;
            at += method switch { 2 => count * 3, 3 => 3, 4 => count * 4, 5 => 4, _ => 0 };
            at += at & 1;
        }
    }

    private static S25Frame ReadFrame(byte[] data, int offset, int slot)
    {
        if (offset < HeaderSize || offset + (long)FrameHeaderSize > data.Length)
        {
            throw new InvalidDataException($"frame {slot} lies outside the file");
        }

        ReadOnlySpan<byte> header = data.AsSpan(offset, FrameHeaderSize);
        int width = BinaryPrimitives.ReadInt32LittleEndian(header);
        int height = BinaryPrimitives.ReadInt32LittleEndian(header[4..]);
        if (width == 0 || height == 0)
        {
            // A frame with nothing to draw, which the games have too.
            return new S25Frame(offset, 0, 0, 0, 0, BinaryPrimitives.ReadUInt32LittleEndian(header[16..]), []);
        }

        if (width < 0 || height < 0 || (long)width * height > RgbaImage.MaxPixels || offset + FrameHeaderSize + (4L * height) > data.Length)
        {
            throw new InvalidDataException($"frame {slot}'s size, {width}×{height}, is damaged");
        }

        var rows = new int[height];
        for (int y = 0; y < height; y++)
        {
            uint row = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + FrameHeaderSize + (4 * y)));
            if (row < HeaderSize || row + 2L > data.Length)
            {
                throw new InvalidDataException($"a row of frame {slot} lies outside the file");
            }

            rows[y] = (int)row;
        }

        return new S25Frame(
            offset, width, height, BinaryPrimitives.ReadInt32LittleEndian(header[8..]), BinaryPrimitives.ReadInt32LittleEndian(header[12..]),
            BinaryPrimitives.ReadUInt32LittleEndian(header[16..]), rows);
    }

    /// <summary>
    /// The file with new pictures for some frames. The new frames are appended, not incremental, and their slots point
    /// at them; nothing else moves. Taking a frame's references away from rows it shares would change how often the
    /// engine undoes their differences, so when an incremental frame shares rows with a replaced one, directly or
    /// through other frames, all those frames are written again, as they looked before.
    /// </summary>
    public byte[] Replace(IReadOnlyDictionary<string, RgbaImage> pictures)
    {
        var replaced = new Dictionary<int, RgbaImage>();
        foreach ((string name, RgbaImage picture) in pictures)
        {
            replaced[_slots[_pictures.TryGetValue(name, out int slot) ? slot : throw new InvalidDataException($"it has no frame '{name}'")]] = picture;
        }

        if (replaced.Count == 0)
        {
            return _data;
        }

        foreach (int offset in FramesToRewrite(replaced.Keys))
        {
            replaced.TryAdd(offset, Decode(_frames[offset]));
        }

        using var output = new MemoryStream(_data.Length + (1 << 16));
        output.Write(_data);
        var moved = new Dictionary<int, int>();
        foreach ((int offset, RgbaImage picture) in replaced.OrderBy(r => r.Key))
        {
            S25Frame frame = _frames[offset];
            moved[offset] = S25Writer.AppendFrame(output, picture, frame.X, frame.Y);
        }

        byte[] result = output.ToArray();
        for (int slot = 0; slot < _slots.Length; slot++)
        {
            if (_slots[slot] != 0 && moved.TryGetValue(_slots[slot], out int to))
            {
                BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(HeaderSize + (4 * slot)), to);
            }
        }

        return result;
    }

    /// <summary>
    /// The frames sharing rows with <paramref name="replaced"/>, directly or through other frames, when any of them is
    /// incremental; the shared rows' reference counts change once the replaced frames stop using them.
    /// </summary>
    internal IReadOnlyCollection<int> FramesToRewrite(IEnumerable<int> replaced)
    {
        var rowUsers = new Dictionary<int, List<int>>();
        foreach (S25Frame frame in _frames.Values)
        {
            foreach (int row in frame.Rows.Distinct())
            {
                (rowUsers.TryGetValue(row, out List<int>? users) ? users : rowUsers[row] = []).Add(frame.Offset);
            }
        }

        var group = new HashSet<int>();
        var pending = new Stack<int>(replaced);
        while (pending.Count > 0)
        {
            int offset = pending.Pop();
            if (!group.Add(offset))
            {
                continue;
            }

            foreach (int row in _frames[offset].Rows.Distinct())
            {
                foreach (int other in rowUsers[row])
                {
                    if (!group.Contains(other))
                    {
                        pending.Push(other);
                    }
                }
            }
        }

        return group.Any(offset => _frames[offset].Incremental) ? group : [];
    }
}
