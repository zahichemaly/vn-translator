using System.Buffers.Binary;

namespace Vnt.SystemNNN.Gpk;

/// <summary>A picture in a pack: its place in the index, its name, and where its entry (header and data) is in the pack.</summary>
internal sealed record GpkEntry(int Index, string Name, long Offset, long Length);

/// <summary>
/// A SystemNNN picture pack, such as <c>dwq\sys0</c>: an index (<c>.gtb</c>) and the pictures (<c>.gpk</c>), read from
/// the index (dev-docs/games/mindead-blood.md).
/// <list type="bullet">
/// <item><b>The index:</b> the number of pictures, then for each the offset of its name, then for each the offset of
/// its entry in the pack, then the names, NUL-terminated Shift-JIS. MinDeaD BlooD's names are sorted, but not stored
/// in that order.</item>
/// <item><b>The pack:</b> the entries back to back, in the index's order from offset 0, each a 64-byte header
/// (<see cref="GpkHeader"/>) and its data. An entry runs to the next one's offset, or to the end of the pack.</item>
/// </list>
/// Writing keeps the names as they are and every entry it doesn't replace byte for byte, so an unchanged pack comes back
/// the same.
/// </summary>
internal sealed class GpkPack
{
    private readonly byte[] _index;

    private GpkPack(byte[] index, IReadOnlyList<GpkEntry> entries)
    {
        _index = index;
        Entries = entries;
    }

    /// <summary>The pictures, in the index's order, which is also their order in the pack.</summary>
    public IReadOnlyList<GpkEntry> Entries { get; }

    /// <summary>Reads the index (<c>.gtb</c>) of a pack of <paramref name="packLength"/> bytes.</summary>
    /// <exception cref="InvalidDataException">The index is damaged, or doesn't fit the pack; the message says how.</exception>
    public static GpkPack Read(byte[] index, long packLength)
    {
        if (index.Length < 4)
        {
            throw new InvalidDataException("The index is too short");
        }

        long count = BinaryPrimitives.ReadUInt32LittleEndian(index);
        long names = 4 + 8 * count;
        if (names > index.Length)
        {
            throw new InvalidDataException($"The index lists {count} pictures, more than its {index.Length} bytes hold");
        }

        var entries = new List<GpkEntry>((int)count);
        ReadOnlySpan<byte> nameBytes = index.AsSpan((int)names);
        for (int i = 0; i < count; i++)
        {
            long nameOffset = BinaryPrimitives.ReadUInt32LittleEndian(index.AsSpan(4 + 4 * i));
            int end = nameOffset < nameBytes.Length ? nameBytes[(int)nameOffset..].IndexOf((byte)0) : -1;
            if (end <= 0)
            {
                throw new InvalidDataException($"Picture {i}'s name isn't in the index");
            }

            long offset = Offset(index, count, i);
            long next = i + 1 < count ? Offset(index, count, i + 1) : packLength;
            if ((i == 0 && offset != 0) || next - offset < GpkHeader.Size || next > packLength)
            {
                throw new InvalidDataException(
                    $"Picture {i} is at {offset} in the pack, which doesn't follow the one before it or fit a {packLength}-byte pack");
            }

            entries.Add(new GpkEntry(i, NnnText.Decode(nameBytes.Slice((int)nameOffset, end)), offset, next - offset));
        }

        if (count == 0 && packLength != 0)
        {
            throw new InvalidDataException("The index lists no pictures, but the pack isn't empty");
        }

        return new GpkPack(index, entries);
    }

    /// <summary>
    /// Writes the pack to <paramref name="output"/> with the entries in <paramref name="replacements"/> (index →
    /// header and data) in place of the originals, copying the others from <paramref name="original"/> as they are,
    /// and returns the index that goes with it.
    /// </summary>
    /// <exception cref="InvalidDataException">The pack would grow past the 4 GB its index can address.</exception>
    public async Task<byte[]> WriteAsync(
        Stream original, IReadOnlyDictionary<int, byte[]> replacements, Stream output, CancellationToken cancellationToken)
    {
        byte[] index = (byte[])_index.Clone();
        byte[] buffer = new byte[1 << 16];
        long position = 0;
        foreach (GpkEntry entry in Entries)
        {
            if (position > uint.MaxValue)
            {
                throw new InvalidDataException("The pack would be bigger than the 4 GB its index can address");
            }

            BinaryPrimitives.WriteUInt32LittleEndian(index.AsSpan(4 + 4 * (Entries.Count + entry.Index)), (uint)position);
            if (replacements.TryGetValue(entry.Index, out byte[]? replacement))
            {
                await output.WriteAsync(replacement, cancellationToken);
                position += replacement.Length;
                continue;
            }

            original.Position = entry.Offset;
            for (long left = entry.Length; left > 0;)
            {
                int read = await original.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), cancellationToken);
                if (read == 0)
                {
                    throw new InvalidDataException($"The pack ends inside {entry.Name}");
                }

                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                left -= read;
            }

            position += entry.Length;
        }

        return index;
    }

    /// <summary>The header of an entry, read from the pack.</summary>
    /// <exception cref="InvalidDataException">The pack ends before it.</exception>
    public static GpkHeader ReadHeader(Stream pack, GpkEntry entry)
    {
        byte[] header = new byte[GpkHeader.Size];
        pack.Position = entry.Offset;
        try
        {
            pack.ReadExactly(header);
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException($"The pack ends inside {entry.Name}");
        }

        return GpkHeader.Read(header);
    }

    private static long Offset(byte[] index, long count, int i) =>
        BinaryPrimitives.ReadUInt32LittleEndian(index.AsSpan((int)(4 + 4 * count + 4 * i)));
}
