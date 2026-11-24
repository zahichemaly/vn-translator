using System.Buffers.Binary;
using System.Numerics;

namespace Vnt.ShiinaRio.Warc;

/// <summary>
/// The parts of an entry's key that come from the game's own keys (<see cref="WarcScheme"/>), as GARbro describes
/// them (MIT; see dev-docs/PLAN.md, References).
/// </summary>
internal static class WarcEntryKey
{
    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>
    /// Spreads a 32-bit value through single-precision floats: each byte b becomes the float 1.5·b + 0.1, read back as
    /// bits in four different ways.
    /// </summary>
    public static uint Spread(uint value)
    {
        static float Float(uint b) => (float)(1.5 * b + 0.1);

        uint v0 = BinaryPrimitives.ReverseEndianness(BitConverter.SingleToUInt32Bits(Float(value & 0xFF)));
        uint v1 = (uint)Float((value >> 8) & 0xFF);
        uint v2 = unchecked((uint)-BitConverter.SingleToInt32Bits(Float((value >> 16) & 0xFF)));
        uint v3 = ~BitConverter.SingleToUInt32Bits(Float(value >> 24));
        return unchecked((v0 + v1) | (v2 - v3));
    }

    /// <summary>
    /// XORs bytes 0–40 of <paramref name="data"/> with ten words made from bytes 40–104 (which it doesn't change, so
    /// it's its own inverse): a SHA-1-like compression started from the scheme's helper numbers, a date computed from
    /// the result, and a checksum of the region image tinted by bytes 40–47.
    /// </summary>
    public static void Apply(Span<byte> data, WarcScheme scheme)
    {
        Span<uint> buffer = stackalloc uint[0x50];
        for (int i = 0; i < 16; i++)
        {
            buffer[i] = BinaryPrimitives.ReadUInt32BigEndian(data[(40 + 4 * i)..]);
        }

        for (int i = 16; i < 0x50; i++)
        {
            buffer[i] = BitOperations.RotateLeft(buffer[i - 16] ^ buffer[i - 14] ^ buffer[i - 8] ^ buffer[i - 3], 1);
        }

        Span<uint> key = stackalloc uint[10];
        scheme.Helper.AsSpan(0, 5).CopyTo(key);
        uint k0 = key[0], k1 = key[1], k2 = key[2], k3 = key[3], k4 = key[4];
        for (int i = 0; i < 0x50; i++)
        {
            (uint f, uint c) = i switch
            {
                < 0x10 => (k1 ^ k2 ^ k3, 0u),
                < 0x20 => ((k1 & k2) | (k3 & ~k1), 0x5A827999u),
                < 0x30 => (k3 ^ (k1 | ~k2), 0x6ED9EBA1u),
                < 0x40 => ((k1 & k3) | (k2 & ~k3), 0x8F1BBCDCu),
                _ => (k1 ^ (k2 | ~k3), 0xA953FD4Eu),
            };
            uint next = unchecked(buffer[i] + k4 + f + c + BitOperations.RotateLeft(k0, 5));
            uint rotated = BitOperations.RotateRight(k1, 2);
            k1 = k0;
            k4 = k3;
            k3 = k2;
            k2 = rotated;
            k0 = next;
        }

        unchecked
        {
            key[0] += k0;
            key[1] += k1;
            key[2] += k2;
            key[3] += k3;
            key[4] += k4;
        }

        // The engine turns the first two words into a date (Windows FILETIME → SYSTEMTIME) and uses its fields.
        (int year, int month, int hour, int minute, int second, int millisecond) = FileTimeFields(key[0] & 0x7FFFFFFF, key[1]);
        key[5] = (uint)(year | month << 16);
        key[7] = (uint)(hour | minute << 16);
        key[8] = (uint)(second | millisecond << 16);

        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(data[40..]) | 0x80000000;
        uint rgb = buffer[1] >> 8;
        if ((flags & 0x78000000) == 0)
        {
            flags |= 0x98000000;
        }

        key[6] = RegionCrc(scheme.Region, flags, rgb);
        key[9] = (uint)(((long)(int)key[2] * (int)key[3]) >> 8);
        if (scheme.Version >= 2390)
        {
            key[6] = unchecked(key[6] + key[9]);
        }

        for (int i = 0; i < 10; i++)
        {
            Span<byte> word = data.Slice(4 * i, 4);
            BinaryPrimitives.WriteUInt32LittleEndian(word, BinaryPrimitives.ReadUInt32LittleEndian(word) ^ key[i]);
        }
    }

    /// <summary>
    /// A checksum of the region image blended with a colour, as the engine draws it: <paramref name="flags"/> holds
    /// the source and destination alpha and whether to flip it.
    /// </summary>
    private static uint RegionCrc(ReadOnlySpan<byte> region, uint flags, uint rgb)
    {
        int sourceAlpha = (int)(flags & 0x1FF);
        int destinationAlpha = (int)((flags >> 12) & 0x1FF);
        flags >>= 24;
        if ((flags & 0x10) == 0)
        {
            destinationAlpha = 0;
        }

        if ((flags & 8) == 0)
        {
            sourceAlpha = 0x100;
        }

        const int width = WarcScheme.RegionSide;
        int yStep = 0, xStep = 4, position = 0;
        if ((flags & 0x40) != 0) // horizontal flip
        {
            yStep += width;
            position += (width - 1) * 4;
            xStep = -xStep;
        }

        if ((flags & 0x20) != 0) // vertical flip
        {
            yStep -= width;
            position += width * (width - 1) * 4;
        }

        yStep <<= 3;
        uint checksum = 0;
        for (int y = 0; y < width; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int alpha = (region[position + 3] * sourceAlpha) >> 8;
                uint color = rgb;
                for (int i = 0; i < 3; i++)
                {
                    int value = region[position + i];
                    int c = (int)(color & 0xFF) - value;
                    c = (c * destinationAlpha) >> 8;
                    c = (c + value) & 0xFF;
                    c = (c * alpha) >> 8;
                    checksum = (checksum >> 8) ^ CrcTable[(c ^ checksum) & 0xFF];
                    color >>= 8;
                }

                position += xStep;
            }

            position += yStep;
        }

        return checksum;
    }

    /// <summary>
    /// The calendar fields of a Windows file time (100 ns units since 1601), as FileTimeToSystemTime gives them. Our
    /// own arithmetic, because the years here go far past what .NET's DateTime holds (9999).
    /// </summary>
    internal static (int Year, int Month, int Hour, int Minute, int Second, int Millisecond) FileTimeFields(uint high, uint low)
    {
        ulong ticks = ((ulong)high << 32) | low;
        ulong milliseconds = ticks / 10000;
        long days = (long)(milliseconds / 86400000);
        long ofDay = (long)(milliseconds % 86400000);
        (long year, int month, _) = CivilFromDays(days - 134774); // 1601-01-01 is 134,774 days before 1970-01-01
        return ((int)year, month, (int)(ofDay / 3600000), (int)(ofDay / 60000 % 60), (int)(ofDay / 1000 % 60), (int)(ofDay % 1000));
    }

    /// <summary>Days since 1970-01-01 to a proleptic Gregorian date (Howard Hinnant's algorithm).</summary>
    private static (long Year, int Month, int Day) CivilFromDays(long days)
    {
        long z = days + 719468;
        long era = (z >= 0 ? z : z - 146096) / 146097;
        long dayOfEra = z - era * 146097;
        long yearOfEra = (dayOfEra - dayOfEra / 1460 + dayOfEra / 36524 - dayOfEra / 146096) / 365;
        long year = yearOfEra + era * 400;
        long dayOfYear = dayOfEra - (365 * yearOfEra + yearOfEra / 4 - yearOfEra / 100);
        long mp = (5 * dayOfYear + 2) / 153;
        int day = (int)(dayOfYear - (153 * mp + 2) / 5 + 1);
        int month = (int)(mp < 10 ? mp + 3 : mp - 9);
        return (month <= 2 ? year + 1 : year, month, day);
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint poly = i;
            for (int j = 0; j < 8; j++)
            {
                uint bit = poly & 1;
                poly = BitOperations.RotateRight(poly, 1);
                if (bit == 0)
                {
                    poly ^= 0x6DB88320;
                }
            }

            table[i] = poly;
        }

        return table;
    }
}
