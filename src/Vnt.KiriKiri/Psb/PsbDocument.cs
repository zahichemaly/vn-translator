using System.Buffers.Binary;
using System.IO.Compression;
using Vnt.Core;

namespace Vnt.KiriKiri.Psb;

/// <summary>
/// A PSB file as stored on disk: plain, or wrapped in MDF compression (<c>mdf\0</c>, the uncompressed size, then a
/// zlib stream). Saving keeps the same wrapping.
/// </summary>
public sealed class PsbDocument
{
    private static ReadOnlySpan<byte> MdfSignature => "mdf\0"u8;

    private PsbDocument(PsbFile file, bool compressed)
    {
        File = file;
        IsCompressed = compressed;
    }

    public PsbFile File { get; }

    public bool IsCompressed { get; }

    public static PsbDocument Load(byte[] data)
    {
        bool compressed = data.AsSpan().StartsWith(MdfSignature);
        return new PsbDocument(PsbReader.Read(compressed ? Decompress(data) : data), compressed);
    }

    public byte[] Save()
    {
        byte[] psb = PsbWriter.Write(File);
        return IsCompressed ? Compress(psb) : psb;
    }

    public static byte[] Decompress(byte[] data)
    {
        if (data.Length < 8)
        {
            throw new VntException("The MDF file is truncated.");
        }

        uint size = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4));
        if (size > 1024u * 1024 * 1024)
        {
            throw new VntException("The MDF file has an invalid size.");
        }

        byte[] result = new byte[size];
        try
        {
            using var zlib = new ZLibStream(new MemoryStream(data, 8, data.Length - 8), CompressionMode.Decompress);
            zlib.ReadExactly(result);
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            throw new VntException("The MDF file can't be decompressed.", ex);
        }

        return result;
    }

    public static byte[] Compress(byte[] psb)
    {
        using var output = new MemoryStream();
        output.Write(MdfSignature);
        Span<byte> size = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(size, (uint)psb.Length);
        output.Write(size);
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(psb);
        }

        return output.ToArray();
    }
}
