using System.Buffers.Binary;
using System.Text;
using Vnt.Core;
using Vnt.KiriKiri.Xp3;

namespace Vnt.KiriKiri.Psb;

/// <summary>
/// Writes PSB files: header, name table, value tree, string table, then resources. Numbers and indexes use the
/// smallest width, strings are stored once each in the order they're first used, and identical items in the
/// same list or object share their storage, like the original tool does. The output is the same for the same
/// input, but isn't laid out byte for byte like the original files.
/// </summary>
public static class PsbWriter
{
    public static byte[] Write(PsbFile file)
    {
        if (file.HeaderFlags != 0)
        {
            throw new VntException("Writing encrypted PSB files isn't supported.");
        }

        var nameIndexes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < file.Names.Count; i++)
        {
            nameIndexes.TryAdd(file.Names[i], i);
        }

        byte[] names = file.NamesSection ?? EncodeNames(file.Names);
        var strings = new StringTable();
        byte[] tree = new Encoder(nameIndexes, strings).Encode(file.Root, 0);

        int headerLength = file.Version switch { 2 => 40, 3 => 44, _ => 56 };
        using var output = new MemoryStream();
        output.Write(new byte[headerLength]);

        uint namesOffset = Position(output);
        output.Write(names);

        uint rootOffset = Position(output);
        output.Write(tree);

        uint stringOffsetsOffset = Position(output);
        var stringOffsets = new List<ulong>(strings.Values.Count);
        ulong next = 0;
        foreach (string value in strings.Values)
        {
            stringOffsets.Add(next);
            next += (ulong)Encoding.UTF8.GetByteCount(value) + 1;
        }

        PsbFormat.WriteUIntArray(output, stringOffsets);
        uint stringDataOffset = Position(output);
        foreach (string value in strings.Values)
        {
            output.Write(Encoding.UTF8.GetBytes(value));
            output.WriteByte(0);
        }

        (uint Offsets, uint Lengths, uint Data)? extra = null;
        if (file.Version >= 4)
        {
            extra = WriteResources(output, file.ExtraResources);
        }

        (uint resourceOffsets, uint resourceLengths, uint resourceData) = WriteResources(output, file.Resources);

        byte[] result = output.ToArray();
        Span<byte> header = result.AsSpan(0, headerLength);
        PsbFormat.Signature.CopyTo(header);
        BinaryPrimitives.WriteUInt16LittleEndian(header[4..], file.Version);
        BinaryPrimitives.WriteUInt16LittleEndian(header[6..], file.HeaderFlags);

        uint[] fields =
        [
            file.HeaderLengthField, namesOffset, stringOffsetsOffset, stringDataOffset,
            resourceOffsets, resourceLengths, resourceData, rootOffset,
        ];
        for (int i = 0; i < fields.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header[(8 + (i * 4))..], fields[i]);
        }

        if (file.Version >= 3)
        {
            // Adler-32 of the header length and the offsets, including the extra-resource offsets in version 4.
            var checksummed = new List<uint>(fields);
            if (extra is { } e)
            {
                checksummed.AddRange([e.Offsets, e.Lengths, e.Data]);
            }

            byte[] bytes = new byte[checksummed.Count * 4];
            for (int i = 0; i < checksummed.Count; i++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), checksummed[i]);
            }

            BinaryPrimitives.WriteUInt32LittleEndian(header[40..], Adler32.Compute(bytes));
        }

        if (extra is { } x)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header[44..], x.Offsets);
            BinaryPrimitives.WriteUInt32LittleEndian(header[48..], x.Lengths);
            BinaryPrimitives.WriteUInt32LittleEndian(header[52..], x.Data);
        }

        return result;
    }

    /// <summary>A name table for a list of names, in the PSB trie layout.</summary>
    public static byte[] EncodeNames(IReadOnlyList<string> names)
    {
        (List<ulong> offsets, List<ulong> tree, List<ulong> tails) = PsbNameTree.Encode(names);
        using var output = new MemoryStream();
        PsbFormat.WriteUIntArray(output, offsets);
        PsbFormat.WriteUIntArray(output, tree);
        PsbFormat.WriteUIntArray(output, tails);
        return output.ToArray();
    }

    /// <summary>
    /// The resources' offsets, lengths and data. Each resource starts 4 bytes aligned from the first, with zeros
    /// between them, as in the original tool's <c>.pimg</c> files.
    /// </summary>
    private static (uint Offsets, uint Lengths, uint Data) WriteResources(MemoryStream output, IReadOnlyList<byte[]> resources)
    {
        var offsets = new List<ulong>(resources.Count);
        var lengths = new List<ulong>(resources.Count);
        ulong next = 0;
        foreach (byte[] resource in resources)
        {
            offsets.Add(next);
            lengths.Add((ulong)resource.Length);
            next = (next + (ulong)resource.Length + 3) & ~3UL;
        }

        uint offsetsAt = Position(output);
        PsbFormat.WriteUIntArray(output, offsets);
        uint lengthsAt = Position(output);
        PsbFormat.WriteUIntArray(output, lengths);
        uint dataAt = Position(output);
        for (int i = 0; i < resources.Count; i++)
        {
            output.Write(resources[i]);
            if (i < resources.Count - 1)
            {
                output.Write(new byte[(int)(offsets[i + 1] - offsets[i]) - resources[i].Length]);
            }
        }

        return (offsetsAt, lengthsAt, dataAt);
    }

    private static uint Position(MemoryStream stream) =>
        stream.Position <= uint.MaxValue ? (uint)stream.Position : throw new VntException("The PSB file would be larger than 4 GB.");

    private sealed class StringTable
    {
        private readonly Dictionary<string, int> _indexes = new(StringComparer.Ordinal);

        public List<string> Values { get; } = [];

        public int IndexOf(string value)
        {
            if (!_indexes.TryGetValue(value, out int index))
            {
                index = Values.Count;
                Values.Add(value);
                _indexes[value] = index;
            }

            return index;
        }
    }

    private sealed class Encoder(Dictionary<string, int> nameIndexes, StringTable strings)
    {
        private const int MaxDepth = 256;

        public byte[] Encode(PsbValue value, int depth)
        {
            if (depth > MaxDepth)
            {
                throw new VntException("PSB values are nested too deeply.");
            }

            using var output = new MemoryStream();
            switch (value)
            {
                case PsbNull:
                    output.WriteByte(PsbFormat.Null);
                    break;
                case PsbBool b:
                    output.WriteByte(b.Value ? PsbFormat.True : PsbFormat.False);
                    break;
                case PsbInt i:
                {
                    int width = PsbFormat.SignedWidth(i.Value);
                    output.WriteByte((byte)(PsbFormat.IntegerBase + width));
                    PsbFormat.WriteSigned(output, i.Value, width);
                    break;
                }

                case PsbFloat f when BitConverter.SingleToInt32Bits(f.Value) == 0:
                    output.WriteByte(PsbFormat.Float0);
                    break;
                case PsbFloat f:
                {
                    output.WriteByte(PsbFormat.Float);
                    Span<byte> bytes = stackalloc byte[4];
                    BinaryPrimitives.WriteSingleLittleEndian(bytes, f.Value);
                    output.Write(bytes);
                    break;
                }

                case PsbDouble d:
                {
                    output.WriteByte(PsbFormat.Double);
                    Span<byte> bytes = stackalloc byte[8];
                    BinaryPrimitives.WriteDoubleLittleEndian(bytes, d.Value);
                    output.Write(bytes);
                    break;
                }

                case PsbString s:
                    WriteIndexed(output, PsbFormat.StringBase, (ulong)strings.IndexOf(s.Value));
                    break;
                case PsbIntArray array:
                    PsbFormat.WriteUIntArray(output, array.Values.Select(v => (ulong)v).ToList());
                    break;
                case PsbResource { IsExtra: false } resource:
                    WriteIndexed(output, PsbFormat.ResourceBase, (ulong)resource.Index);
                    break;
                case PsbResource resource:
                    WriteIndexed(output, PsbFormat.ExtraResourceBase, (ulong)resource.Index);
                    break;
                case PsbCompilerMarker marker:
                    output.WriteByte(marker.Type);
                    break;
                case PsbList list:
                    output.WriteByte(PsbFormat.List);
                    WriteChildren(output, list.Items, depth);
                    break;
                case PsbObject obj:
                {
                    output.WriteByte(PsbFormat.Object);
                    var keys = new List<ulong>(obj.Entries.Count);
                    foreach (KeyValuePair<string, PsbValue> entry in obj.Entries)
                    {
                        keys.Add(nameIndexes.TryGetValue(entry.Key, out int index)
                            ? (ulong)index
                            : throw new VntException($"The PSB key '{entry.Key}' isn't in the file's name table."));
                    }

                    PsbFormat.WriteUIntArray(output, keys);
                    WriteChildren(output, obj.Entries.Select(e => e.Value).ToList(), depth);
                    break;
                }

                default:
                    throw new VntException($"Unknown PSB value {value.GetType().Name}.");
            }

            return output.ToArray();
        }

        private static void WriteIndexed(MemoryStream output, byte typeBase, ulong index)
        {
            int width = PsbFormat.UnsignedWidth(index);
            if (width > 4)
            {
                throw new VntException("A PSB index doesn't fit in 4 bytes.");
            }

            output.WriteByte((byte)(typeBase + width));
            PsbFormat.WriteUnsigned(output, index, width);
        }

        /// <summary>An offset array followed by the children's data; identical children are stored once.</summary>
        private void WriteChildren(MemoryStream output, List<PsbValue> children, int depth)
        {
            var offsets = new List<ulong>(children.Count);
            using var data = new MemoryStream();
            var stored = new Dictionary<string, ulong>(StringComparer.Ordinal);
            foreach (PsbValue child in children)
            {
                byte[] encoded = Encode(child, depth + 1);
                string key = Convert.ToBase64String(encoded);
                if (!stored.TryGetValue(key, out ulong offset))
                {
                    offset = (ulong)data.Length;
                    data.Write(encoded);
                    stored[key] = offset;
                }

                offsets.Add(offset);
            }

            PsbFormat.WriteUIntArray(output, offsets);
            data.Position = 0;
            data.CopyTo(output);
        }
    }
}
