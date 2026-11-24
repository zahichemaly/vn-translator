using System.Buffers.Binary;

namespace Vnt.Testing;

/// <summary>
/// Image files just real enough for vnt, which reads only their headers: a PNG signature and IHDR chunk, or a JPEG
/// start-of-frame segment, followed by a few bytes that make each picture different.
/// </summary>
internal static class TestImages
{
    public static byte[] Png(int width, int height, byte content = 0)
    {
        byte[] data = new byte[8 + 25 + 4];
        ReadOnlySpan<byte> signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(data);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(8), 13);
        "IHDR"u8.CopyTo(data.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(20), height);
        data[24] = 8; // Bit depth.
        data[25] = 6; // RGBA.
        data[^1] = content;
        return data;
    }

    public static byte[] Jpeg(int width, int height)
    {
        // Start of image, an APP0 segment to skip, then a baseline start of frame.
        byte[] data = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0, 0, 0, 0, 0x03, 0xFF, 0xD9];
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(13), (ushort)height);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(15), (ushort)width);
        return data;
    }
}
