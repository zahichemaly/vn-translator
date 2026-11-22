using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Vnt.Core;

namespace Vnt.KiriKiri.Text;

/// <summary>A script file's text and how it was stored.</summary>
public sealed record DecodedText(string Text, string Encoding);

/// <summary>
/// Reads KiriKiri text files (.ks, .tjs, .csv, …) in every form the engine accepts, and writes them back as
/// UTF-16 with a byte order mark, which KiriKiri reads and which can hold any character.
/// </summary>
public static class KiriKiriText
{
    static KiriKiriText()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        ShiftJis = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }

    /// <summary>Microsoft's Shift-JIS (code page 932), failing on invalid bytes instead of guessing.</summary>
    public static Encoding ShiftJis { get; }

    /// <summary>
    /// Decodes, in this order: scrambled files (<c>FE FE mode FF FE</c>), UTF-8 with BOM, UTF-16 with BOM,
    /// otherwise Shift-JIS, which is what KiriKiri assumes for files without a BOM.
    /// </summary>
    public static DecodedText Decode(byte[] data)
    {
        ReadOnlySpan<byte> bytes = data;
        if (bytes.Length >= 5 && bytes[0] == 0xFE && bytes[1] == 0xFE && bytes[3] == 0xFF && bytes[4] == 0xFE)
        {
            int mode = bytes[2];
            return new DecodedText(Encoding.Unicode.GetString(Descramble(mode, bytes[5..])), $"scrambled (mode {mode})");
        }

        try
        {
            if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
            {
                return new DecodedText(StrictUtf8.GetString(bytes[3..]), "UTF-8");
            }

            if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]))
            {
                return new DecodedText(StrictUtf16.GetString(bytes[2..]), "UTF-16");
            }

            if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
            {
                return new DecodedText(StrictUtf16BigEndian.GetString(bytes[2..]), "UTF-16 big-endian");
            }

            return new DecodedText(ShiftJis.GetString(bytes), "Shift-JIS");
        }
        catch (DecoderFallbackException ex)
        {
            throw new VntException("The file isn't valid Shift-JIS, UTF-8 or UTF-16 text. It may be encrypted.", ex);
        }
    }

    /// <summary>UTF-16 little-endian with a byte order mark.</summary>
    public static byte[] Encode(string text)
    {
        byte[] bytes = new byte[2 + Encoding.Unicode.GetByteCount(text)];
        bytes[0] = 0xFF;
        bytes[1] = 0xFE;
        Encoding.Unicode.GetBytes(text, bytes.AsSpan(2));
        return bytes;
    }

    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);
    private static readonly Encoding StrictUtf16 = new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true);
    private static readonly Encoding StrictUtf16BigEndian = new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true);

    /// <summary>Turns the body of a scrambled file (after its 5-byte header) into UTF-16 little-endian bytes.</summary>
    private static byte[] Descramble(int mode, ReadOnlySpan<byte> body)
    {
        switch (mode)
        {
            case 0:
            {
                byte[] data = body[..(body.Length & ~1)].ToArray();
                for (int i = 0; i < data.Length; i += 2)
                {
                    // Control characters below 0x20 are left as they are.
                    if (data[i + 1] == 0 && data[i] < 0x20)
                    {
                        continue;
                    }

                    data[i + 1] ^= (byte)(data[i] & 0xFE);
                    data[i] ^= 1;
                }

                return data;
            }

            case 1:
            {
                byte[] data = body[..(body.Length & ~1)].ToArray();
                for (int i = 0; i < data.Length; i += 2)
                {
                    int c = data[i] | (data[i + 1] << 8);
                    c = ((c & 0xAAAA) >> 1) | ((c & 0x5555) << 1);
                    data[i] = (byte)c;
                    data[i + 1] = (byte)(c >> 8);
                }

                return data;
            }

            case 2:
            {
                // 8-byte compressed size, 8-byte uncompressed size, then a zlib stream.
                if (body.Length < 16)
                {
                    throw new VntException("The compressed text file is truncated.");
                }

                long size = BinaryPrimitives.ReadInt64LittleEndian(body[8..]);
                if (size < 0 || size > 512L * 1024 * 1024)
                {
                    throw new VntException("The compressed text file has an invalid size.");
                }

                byte[] data = new byte[size];
                try
                {
                    using var zlib = new ZLibStream(new MemoryStream(body[16..].ToArray()), CompressionMode.Decompress);
                    zlib.ReadExactly(data);
                }
                catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
                {
                    throw new VntException("The compressed text file can't be decompressed.", ex);
                }

                return data;
            }

            default:
                throw new VntException($"The text file uses an unknown scrambling mode ({mode}).");
        }
    }
}
