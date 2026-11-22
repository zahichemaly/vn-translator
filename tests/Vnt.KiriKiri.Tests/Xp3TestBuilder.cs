using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Vnt.KiriKiri.Xp3;

namespace Vnt.KiriKiri.Tests;

/// <summary>
/// Builds XP3 archives byte by byte, including layouts our writer never produces (version 2 headers,
/// compressed indexes, multi-segment files, wrong checksums, extra chunks), to test the reader.
/// </summary>
internal sealed class Xp3TestBuilder
{
    private static readonly byte[] Magic = [0x58, 0x50, 0x33, 0x0D, 0x0A, 0x20, 0x0A, 0x1A, 0x8B, 0x67, 0x01];

    private readonly List<TestFile> _files = [];

    public int HeaderVersion { get; init; } = 2;

    public bool CompressIndex { get; init; } = true;

    public List<string> TopLevelChunks { get; } = [];

    /// <param name="segments">One letter per segment: <c>r</c> stored as-is, <c>z</c> zlib-compressed.</param>
    /// <param name="checksum">The stored Adler-32; null stores the correct one.</param>
    public Xp3TestBuilder Add(
        string name, byte[] content, string segments = "r", uint? checksum = null, uint flags = 0, params string[] extraChunks)
    {
        _files.Add(new TestFile(name, content, segments, checksum ?? Adler32.Compute(content), flags, extraChunks));
        return this;
    }

    public byte[] Build()
    {
        using var archive = new MemoryStream();
        int headerLength = HeaderVersion == 2 ? 0x17 + 17 : Magic.Length + 8;
        archive.Write(new byte[headerLength]);

        using var index = new MemoryStream();
        foreach (TestFile file in _files)
        {
            var segmentEntries = new List<byte[]>();
            long packedTotal = 0;
            byte[][] parts = Split(file.Content, file.Segments.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                bool compressed = file.Segments[i] == 'z';
                byte[] stored = compressed ? Zlib(parts[i]) : parts[i];
                long offset = archive.Position;
                archive.Write(stored);
                packedTotal += stored.Length;

                byte[] entry = new byte[28];
                BinaryPrimitives.WriteUInt32LittleEndian(entry, compressed ? 1u : 0u);
                BinaryPrimitives.WriteInt64LittleEndian(entry.AsSpan(4), offset);
                BinaryPrimitives.WriteInt64LittleEndian(entry.AsSpan(12), parts[i].Length);
                BinaryPrimitives.WriteInt64LittleEndian(entry.AsSpan(20), stored.Length);
                segmentEntries.Add(entry);
            }

            byte[] name = Encoding.Unicode.GetBytes(file.Name);
            byte[] info = new byte[22 + name.Length];
            BinaryPrimitives.WriteUInt32LittleEndian(info, file.Flags);
            BinaryPrimitives.WriteInt64LittleEndian(info.AsSpan(4), file.Content.Length);
            BinaryPrimitives.WriteInt64LittleEndian(info.AsSpan(12), packedTotal);
            BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(20), (ushort)file.Name.Length);
            name.CopyTo(info, 22);

            byte[] checksum = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(checksum, file.Checksum);

            using var body = new MemoryStream();
            body.Write(Chunk("info", info));
            body.Write(Chunk("segm", segmentEntries.SelectMany(e => e).ToArray()));
            body.Write(Chunk("adlr", checksum));
            foreach (string extra in file.ExtraChunks)
            {
                body.Write(Chunk(extra, new byte[8]));
            }

            index.Write(Chunk("File", body.ToArray()));
        }

        foreach (string tag in TopLevelChunks)
        {
            index.Write(Chunk(tag, [1, 2, 3, 4]));
        }

        long indexOffset = archive.Position;
        byte[] indexBytes = index.ToArray();
        if (CompressIndex)
        {
            byte[] packed = Zlib(indexBytes);
            archive.WriteByte(1);
            archive.Write(Int64(packed.Length));
            archive.Write(Int64(indexBytes.Length));
            archive.Write(packed);
        }
        else
        {
            archive.WriteByte(0);
            archive.Write(Int64(indexBytes.Length));
            archive.Write(indexBytes);
        }

        byte[] result = archive.ToArray();
        Magic.CopyTo(result, 0);
        if (HeaderVersion == 2)
        {
            BinaryPrimitives.WriteInt64LittleEndian(result.AsSpan(11), 0x17);
            BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(0x13), 1);
            result[0x17] = 0x80;
            BinaryPrimitives.WriteInt64LittleEndian(result.AsSpan(0x17 + 9), indexOffset);
        }
        else
        {
            BinaryPrimitives.WriteInt64LittleEndian(result.AsSpan(11), indexOffset);
        }

        return result;
    }

    public static byte[] Zlib(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    private static byte[][] Split(byte[] content, int count)
    {
        var parts = new byte[count][];
        int size = (content.Length + count - 1) / Math.Max(count, 1);
        for (int i = 0; i < count; i++)
        {
            int start = Math.Min(i * size, content.Length);
            int end = i == count - 1 ? content.Length : Math.Min(start + size, content.Length);
            parts[i] = content[start..end];
        }

        return parts;
    }

    private static byte[] Chunk(string tag, byte[] body) => [.. Encoding.ASCII.GetBytes(tag), .. Int64(body.Length), .. body];

    private static byte[] Int64(long value)
    {
        byte[] bytes = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
        return bytes;
    }

    private sealed record TestFile(string Name, byte[] Content, string Segments, uint Checksum, uint Flags, string[] ExtraChunks);
}
