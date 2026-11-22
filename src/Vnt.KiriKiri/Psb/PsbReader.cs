using System.Buffers.Binary;
using System.Text;
using Vnt.Core;

namespace Vnt.KiriKiri.Psb;

/// <summary>Reads unencrypted PSB files (versions 2–4).</summary>
public static class PsbReader
{
    private const int MaxDepth = 256;

    public static PsbFile Read(byte[] data)
    {
        if (data.Length < 40 || !data.AsSpan().StartsWith(PsbFormat.Signature))
        {
            throw new VntException("Not a PSB file.");
        }

        ushort version = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4));
        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6));
        if (flags != 0)
        {
            throw new VntException("Encrypted PSB files aren't supported.");
        }

        if (version is < 2 or > 4)
        {
            throw new VntException($"PSB version {version} isn't supported.");
        }

        uint Header(int index) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8 + (index * 4)));
        uint headerLength = Header(0);
        int namesOffset = Offset(data, Header(1));
        int stringOffsetsOffset = Offset(data, Header(2));
        int stringDataOffset = Offset(data, Header(3));
        int resourceOffsetsOffset = Offset(data, Header(4));
        int resourceLengthsOffset = Offset(data, Header(5));
        int resourceDataOffset = Offset(data, Header(6));
        int rootOffset = Offset(data, Header(7));

        var reader = new Reader(data);

        // Names: offsets, tree and tails arrays.
        int position = namesOffset;
        List<ulong> nameOffsets = reader.ReadUIntArray(ref position);
        List<ulong> tree = reader.ReadUIntArray(ref position);
        List<ulong> tails = reader.ReadUIntArray(ref position);
        List<string> names = PsbNameTree.Decode(nameOffsets, tree, tails);
        byte[] namesSection = data[namesOffset..position];

        position = stringOffsetsOffset;
        List<ulong> stringOffsets = reader.ReadUIntArray(ref position);
        reader.Strings = stringOffsets.Select(o => ReadCString(data, stringDataOffset, o)).ToList();
        reader.Names = names;

        IReadOnlyList<byte[]> resources = ReadResources(reader, data, resourceOffsetsOffset, resourceLengthsOffset, resourceDataOffset);
        IReadOnlyList<byte[]> extra = [];
        if (version >= 4)
        {
            extra = ReadResources(reader, data, Offset(data, Header(9)), Offset(data, Header(10)), Offset(data, Header(11)));
        }

        PsbValue root = reader.ReadValue(rootOffset, 0);
        return new PsbFile(root, names)
        {
            Version = version,
            HeaderFlags = flags,
            HeaderLengthField = headerLength,
            NamesSection = namesSection,
            Resources = resources,
            ExtraResources = extra,
        };
    }

    private static List<byte[]> ReadResources(Reader reader, byte[] data, int offsetsAt, int lengthsAt, int dataAt)
    {
        int position = offsetsAt;
        List<ulong> offsets = reader.ReadUIntArray(ref position);
        position = lengthsAt;
        List<ulong> lengths = reader.ReadUIntArray(ref position);
        if (offsets.Count != lengths.Count)
        {
            throw Damaged("its resource tables don't match");
        }

        var resources = new List<byte[]>(offsets.Count);
        for (int i = 0; i < offsets.Count; i++)
        {
            ulong start = (ulong)dataAt + offsets[i];
            if (start + lengths[i] > (ulong)data.Length)
            {
                throw Damaged("a resource points outside the file");
            }

            resources.Add(data.AsSpan((int)start, (int)lengths[i]).ToArray());
        }

        return resources;
    }

    private static string ReadCString(byte[] data, int start, ulong offset)
    {
        if ((ulong)start + offset >= (ulong)data.Length)
        {
            throw Damaged("a string points outside the file");
        }

        int from = start + (int)offset;
        int end = Array.IndexOf(data, (byte)0, from);
        if (end < 0)
        {
            throw Damaged("a string isn't terminated");
        }

        return Encoding.UTF8.GetString(data, from, end - from);
    }

    private static int Offset(byte[] data, uint offset) =>
        offset <= data.Length ? (int)offset : throw Damaged("a header offset points outside the file");

    private static VntException Damaged(string reason) => new($"The PSB file is damaged: {reason}.");

    private sealed class Reader(byte[] data)
    {
        public List<string> Strings { get; set; } = [];

        public List<string> Names { get; set; } = [];

        public List<ulong> ReadUIntArray(ref int position)
        {
            int countWidth = Byte(position) - PsbFormat.IntArrayBase;
            if (countWidth is < 1 or > 8)
            {
                throw Damaged($"expected an integer array at {position}");
            }

            ulong count = PsbFormat.ReadUnsigned(Span(position + 1, countWidth), countWidth);
            position += 1 + countWidth;
            int elementWidth = Byte(position) - PsbFormat.IntArrayBase;
            if (elementWidth is < 1 or > 8)
            {
                throw Damaged($"an integer array at {position} has an invalid element size");
            }

            position++;
            if (count > (ulong)(data.Length - position) / (ulong)elementWidth)
            {
                throw Damaged("an integer array is longer than the file");
            }

            var values = new List<ulong>((int)count);
            for (ulong i = 0; i < count; i++)
            {
                values.Add(PsbFormat.ReadUnsigned(Span(position, elementWidth), elementWidth));
                position += elementWidth;
            }

            return values;
        }

        public PsbValue ReadValue(int position, int depth)
        {
            if (depth > MaxDepth)
            {
                throw Damaged("values are nested too deeply");
            }

            byte type = Byte(position);
            switch (type)
            {
                case PsbFormat.Null:
                    return PsbNull.Instance;
                case PsbFormat.False:
                    return new PsbBool(false);
                case PsbFormat.True:
                    return new PsbBool(true);
                case >= PsbFormat.IntegerBase and <= PsbFormat.IntegerBase + 8:
                {
                    int width = type - PsbFormat.IntegerBase;
                    return new PsbInt(PsbFormat.ReadSigned(Span(position + 1, width), width));
                }

                case > PsbFormat.IntArrayBase and <= PsbFormat.IntArrayBase + 8:
                {
                    int at = position;
                    return new PsbIntArray(ReadUIntArray(ref at).Select(v => (long)v).ToList());
                }

                case > PsbFormat.StringBase and <= PsbFormat.StringBase + 4:
                {
                    int width = type - PsbFormat.StringBase;
                    ulong index = PsbFormat.ReadUnsigned(Span(position + 1, width), width);
                    return index < (ulong)Strings.Count
                        ? new PsbString(Strings[(int)index])
                        : throw Damaged($"string index {index} is out of range");
                }

                case > PsbFormat.ResourceBase and <= PsbFormat.ResourceBase + 4:
                {
                    int width = type - PsbFormat.ResourceBase;
                    return new PsbResource((int)PsbFormat.ReadUnsigned(Span(position + 1, width), width));
                }

                case PsbFormat.Float0:
                    return new PsbFloat(0);
                case PsbFormat.Float:
                    return new PsbFloat(BinaryPrimitives.ReadSingleLittleEndian(Span(position + 1, 4)));
                case PsbFormat.Double:
                    return new PsbDouble(BinaryPrimitives.ReadDoubleLittleEndian(Span(position + 1, 8)));

                case PsbFormat.List:
                {
                    int at = position + 1;
                    List<ulong> offsets = ReadUIntArray(ref at);
                    var items = new List<PsbValue>(offsets.Count);
                    foreach (ulong offset in offsets)
                    {
                        items.Add(ReadValue(Child(at, offset), depth + 1));
                    }

                    return new PsbList(items);
                }

                case PsbFormat.Object:
                {
                    int at = position + 1;
                    List<ulong> keys = ReadUIntArray(ref at);
                    List<ulong> offsets = ReadUIntArray(ref at);
                    if (keys.Count != offsets.Count)
                    {
                        throw Damaged("an object's keys and values don't match");
                    }

                    var entries = new List<KeyValuePair<string, PsbValue>>(keys.Count);
                    for (int i = 0; i < keys.Count; i++)
                    {
                        if (keys[i] >= (ulong)Names.Count)
                        {
                            throw Damaged($"name index {keys[i]} is out of range");
                        }

                        entries.Add(new(Names[(int)keys[i]], ReadValue(Child(at, offsets[i]), depth + 1)));
                    }

                    return new PsbObject(entries);
                }

                case > PsbFormat.ExtraResourceBase and <= PsbFormat.ExtraResourceBase + 4:
                {
                    int width = type - PsbFormat.ExtraResourceBase;
                    return new PsbResource((int)PsbFormat.ReadUnsigned(Span(position + 1, width), width), isExtra: true);
                }

                case >= PsbFormat.CompilerFirst and <= PsbFormat.CompilerLast:
                    return new PsbCompilerMarker(type);

                default:
                    throw Damaged($"unknown value type 0x{type:X2} at {position}");
            }
        }

        private int Child(int dataStart, ulong offset) =>
            (ulong)dataStart + offset < (ulong)data.Length
                ? dataStart + (int)offset
                : throw Damaged("a value points outside the file");

        private byte Byte(int position) =>
            position >= 0 && position < data.Length ? data[position] : throw Damaged("it ends unexpectedly");

        private ReadOnlySpan<byte> Span(int position, int length) =>
            position >= 0 && length >= 0 && position + length <= data.Length
                ? data.AsSpan(position, length)
                : throw Damaged("it ends unexpectedly");
    }
}
