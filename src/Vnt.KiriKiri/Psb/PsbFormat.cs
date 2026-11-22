using System.Buffers.Binary;

namespace Vnt.KiriKiri.Psb;

/// <summary>Type codes and small encoding helpers of the PSB format.</summary>
internal static class PsbFormat
{
    public static ReadOnlySpan<byte> Signature => "PSB\0"u8;

    public const byte Null = 0x01;
    public const byte False = 0x02;
    public const byte True = 0x03;

    /// <summary>0x04 + n: a signed integer stored in n bytes (0 ≤ n ≤ 8; n = 0 means zero).</summary>
    public const byte IntegerBase = 0x04;

    /// <summary>0x0C + n: an unsigned integer array with n-byte elements (1 ≤ n ≤ 8).</summary>
    public const byte IntArrayBase = 0x0C;

    /// <summary>0x14 + n: a string index stored in n bytes (1 ≤ n ≤ 4).</summary>
    public const byte StringBase = 0x14;

    /// <summary>0x18 + n: a resource index stored in n bytes (1 ≤ n ≤ 4).</summary>
    public const byte ResourceBase = 0x18;

    public const byte Float0 = 0x1D;
    public const byte Float = 0x1E;
    public const byte Double = 0x1F;
    public const byte List = 0x20;
    public const byte Object = 0x21;

    /// <summary>0x21 + n: an extra-resource index stored in n bytes (1 ≤ n ≤ 4), version 4.</summary>
    public const byte ExtraResourceBase = 0x21;

    public const byte CompilerFirst = 0x80;
    public const byte CompilerLast = 0x86;

    /// <summary>Bytes needed for an unsigned value (at least 1).</summary>
    public static int UnsignedWidth(ulong value)
    {
        int width = 1;
        while (width < 8 && value >> (width * 8) != 0)
        {
            width++;
        }

        return width;
    }

    /// <summary>Bytes needed for a signed value in two's complement (0 for zero).</summary>
    public static int SignedWidth(long value)
    {
        if (value == 0)
        {
            return 0;
        }

        for (int width = 1; width < 8; width++)
        {
            long min = -(1L << ((width * 8) - 1));
            long max = (1L << ((width * 8) - 1)) - 1;
            if (value >= min && value <= max)
            {
                return width;
            }
        }

        return 8;
    }

    public static ulong ReadUnsigned(ReadOnlySpan<byte> data, int width)
    {
        Span<byte> buffer = stackalloc byte[8];
        buffer.Clear();
        data[..width].CopyTo(buffer);
        return BinaryPrimitives.ReadUInt64LittleEndian(buffer);
    }

    public static long ReadSigned(ReadOnlySpan<byte> data, int width)
    {
        if (width == 0)
        {
            return 0;
        }

        Span<byte> buffer = stackalloc byte[8];
        buffer.Fill((data[width - 1] & 0x80) != 0 ? (byte)0xFF : (byte)0);
        data[..width].CopyTo(buffer);
        return BinaryPrimitives.ReadInt64LittleEndian(buffer);
    }

    public static void WriteUnsigned(Stream stream, ulong value, int width)
    {
        Span<byte> buffer = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(buffer, value);
        stream.Write(buffer[..width]);
    }

    public static void WriteSigned(Stream stream, long value, int width)
    {
        Span<byte> buffer = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(buffer, value);
        stream.Write(buffer[..width]);
    }

    /// <summary>An unsigned integer array: type byte with the count's width, the count, element width, elements.</summary>
    public static void WriteUIntArray(Stream stream, IReadOnlyList<ulong> values)
    {
        int countWidth = UnsignedWidth((ulong)values.Count);
        stream.WriteByte((byte)(IntArrayBase + countWidth));
        WriteUnsigned(stream, (ulong)values.Count, countWidth);

        ulong max = 0;
        foreach (ulong value in values)
        {
            max = Math.Max(max, value);
        }

        int elementWidth = UnsignedWidth(max);
        stream.WriteByte((byte)(IntArrayBase + elementWidth));
        foreach (ulong value in values)
        {
            WriteUnsigned(stream, value, elementWidth);
        }
    }
}
