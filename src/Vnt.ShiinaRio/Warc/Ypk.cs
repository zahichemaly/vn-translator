using System.Buffers.Binary;
using System.IO.Compression;
using Vnt.Core;

namespace Vnt.ShiinaRio.Warc;

/// <summary>
/// YPK, the zlib compression of WARC entries: the 8-byte tag, then zlib data. When byte 3 of the tag is set, the
/// data is masked: XORed with <c>~"KMKM"</c> per 32-bit word, and its last bytes with the mask's low byte.
/// </summary>
internal static class Ypk
{
    private const uint Mask = ~0x4B4D4B4Du;

    public static byte[] Unpack(ReadOnlySpan<byte> stored, uint unpackedSize, string name)
    {
        byte[] data = stored.ToArray();
        if (data[3] != 0)
        {
            ApplyMask(data);
        }

        var output = new byte[unpackedSize];
        try
        {
            using var input = new MemoryStream(data, WarcFormat.EntryHeaderSize, data.Length - WarcFormat.EntryHeaderSize);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            zlib.ReadExactly(output);

            // Reading on to the stream's end makes zlib check its checksum, which tells wrong keys apart.
            if (zlib.ReadByte() >= 0)
            {
                throw new VntException($"{name} unpacks to more than its stated {unpackedSize} bytes, so it is damaged.");
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            throw new VntException($"{name} can't be unpacked: its zlib data is damaged.", ex);
        }

        return output;
    }

    /// <summary>Compresses <paramref name="plain"/> into a stored YPK entry, masked or not.</summary>
    public static byte[] Pack(ReadOnlySpan<byte> plain, bool masked)
    {
        using var output = new MemoryStream();
        Span<byte> header = stackalloc byte[WarcFormat.EntryHeaderSize];
        uint size = (uint)plain.Length;
        uint tag = (WarcFormat.TagYpk ^ (size ^ WarcFormat.TagKey)) & 0xFFFFFF;
        BinaryPrimitives.WriteUInt32LittleEndian(header, tag | (masked ? 1u << 24 : 0));
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], size);
        output.Write(header);
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(plain);
        }

        byte[] stored = output.ToArray();
        if (masked)
        {
            ApplyMask(stored);
        }

        return stored;
    }

    /// <summary>The mask is its own inverse: words from byte 8 on, then the bytes after the last whole word.</summary>
    private static void ApplyMask(Span<byte> data)
    {
        int words = data.Length / 4;
        for (int i = 2; i < words; i++)
        {
            Span<byte> word = data.Slice(i * 4, 4);
            BinaryPrimitives.WriteUInt32LittleEndian(word, BinaryPrimitives.ReadUInt32LittleEndian(word) ^ Mask);
        }

        for (int i = Math.Max(words, 2) * 4; i < data.Length; i++)
        {
            data[i] ^= unchecked((byte)Mask);
        }
    }
}
