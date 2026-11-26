using System.Buffers.Binary;

namespace Vnt.ShiinaRio.Warc;

/// <summary>
/// One game's extra encryption steps, engine 2.49 and later (dev-docs/games/libra.md). GARbro names the variants and
/// describes them (its "ExtraCrypt" classes; MIT, see THIRD-PARTY-NOTICES.md):
/// <list type="bullet">
/// <item>Before unpacking, entries whose stored data is <see cref="MinLength"/> bytes or more, encrypted or not, get
/// their first bytes XORed: with table bytes a generator picks, or with a checksum.</item>
/// <item>After unpacking, files of <see cref="MinLength"/> bytes or more get 4 bytes at <see cref="PostOffset"/>
/// XORed with <see cref="Seed"/>.</item>
/// </list>
/// Both are XORs, so each is its own inverse. <c>UshimitsuCrypt</c> has only a second step: the first 0x100 bytes of
/// a file that unpacks to 0x100 bytes or more are XORed, word by word, with <see cref="Seed"/> (GARbro's
/// <c>m_key</c>). Other variants are custom code vnt doesn't have yet.
/// </summary>
/// <param name="Variant">GARbro's name for it, such as <c>YuruPlusCrypt</c>.</param>
/// <param name="Table">The table the first step picks bytes from: a picture's file bytes.</param>
internal sealed record WarcExtraStep(string Variant, uint Seed, byte[]? Table, int EncryptedSize, int MinLength, int PostOffset)
{
    public const int DefaultEncryptedSize = 0xFF;
    public const int DefaultMinLength = 0x400;
    public const int DefaultPostOffset = 0x200;

    /// <summary>Whether vnt has this variant's code.</summary>
    public bool IsSupported => Variant switch
    {
        "ShojoMamaCrypt" or "YuruPlusCrypt" or "TestamentCrypt" or "MakiFesCrypt" => Table is { Length: > 0 },
        "KeyAdlerCrypt" or "UshimitsuCrypt" => true,
        _ => false,
    };

    /// <summary>The first step, on an entry's stored data after its 8-byte tag.</summary>
    public void BeforeUnpacking(Span<byte> payload)
    {
        if (payload.Length < MinLength || Variant == "UshimitsuCrypt")
        {
            return;
        }

        switch (Variant)
        {
            case "ShojoMamaCrypt":
                XorShift(payload, 1, 4, 2, 3);
                break;
            case "YuruPlusCrypt":
                XorShift(payload, 4, 3, 2, 1);
                break;
            case "TestamentCrypt":
                XorShift(payload, 3, 2, 1, 0);
                break;
            case "MakiFesCrypt":
                LibraryRandom(payload);
                break;
            case "KeyAdlerCrypt":
                XorWord(payload, 0x204, Adler32(payload[..0x100]));
                break;
            default:
                throw new InvalidOperationException($"vnt has no code for {Variant}.");
        }
    }

    /// <summary>The second step, on the unpacked file.</summary>
    public void AfterUnpacking(Span<byte> data)
    {
        if (Variant == "UshimitsuCrypt")
        {
            if (data.Length >= UshimitsuLength)
            {
                for (int at = 0; at < UshimitsuLength; at += 4)
                {
                    XorWord(data, at, Seed);
                }
            }
        }
        else if (data.Length >= MinLength)
        {
            XorWord(data, PostOffset, Seed);
        }
    }

    /// <summary>The bytes <c>UshimitsuCrypt</c> changes, and the smallest file it changes.</summary>
    private const int UshimitsuLength = 0x100;

    /// <summary>A xorshift generator started from the seed plus four offsets; each step's result picks a table byte.</summary>
    private void XorShift(Span<byte> data, uint a, uint b, uint c, uint d)
    {
        byte[] table = Table!;
        uint[] k = [unchecked(Seed + a), unchecked(Seed + b), unchecked(Seed + c), unchecked(Seed + d)];
        for (int i = 0; i < EncryptedSize; i++)
        {
            uint t = k[3] ^ (k[3] << 11);
            uint j = t ^ k[0] ^ ((t ^ (k[0] >> 11)) >> 8);
            (k[3], k[2], k[1], k[0]) = (k[2], k[1], k[0], j);
            data[i] ^= table[j % (uint)table.Length];
        }
    }

    /// <summary>The C library's rand(), seeded with <see cref="Seed"/>; each value picks a table byte.</summary>
    private void LibraryRandom(Span<byte> data)
    {
        byte[] table = Table!;
        uint k = Seed;
        for (int i = 0; i < 0x100; i++)
        {
            k = unchecked(0x343FDu * k + 0x269EC3u);
            data[i] ^= table[(int)((k >> 16) & 0x7FFF) % table.Length];
        }
    }

    private static void XorWord(Span<byte> data, int at, uint value)
    {
        Span<byte> word = data.Slice(at, 4);
        BinaryPrimitives.WriteUInt32LittleEndian(word, BinaryPrimitives.ReadUInt32LittleEndian(word) ^ value);
    }

    private static uint Adler32(ReadOnlySpan<byte> data)
    {
        uint a = 1, b = 0;
        foreach (byte x in data)
        {
            a = (a + x) % 65521;
            b = (b + a) % 65521;
        }

        return (b << 16) | a;
    }
}

/// <summary>
/// The decode table step: entries flagged <c>0x20000000</c> (before unpacking) or <c>0x40000000</c> (after) of
/// 0x400 bytes or more get bytes 0x200–0x2FF XORed, 4 at a time, with a word of an 8 KB table picked by the word at
/// 0x100 + i, XOR a CRC of bytes 0–0xFF (MSB first, polynomial 0x04C11DB7, start 0xFFFFFFFF, no final XOR). Its own
/// inverse, since it reads only bytes it doesn't change.
/// </summary>
internal static class WarcDecodeTable
{
    private const int MinLength = 0x400;
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static void Apply(Span<byte> data, byte[] table)
    {
        if (data.Length < MinLength)
        {
            return;
        }

        uint crc = 0xFFFFFFFF;
        foreach (byte b in data[..0x100])
        {
            crc = (crc << 8) ^ CrcTable[(crc >> 24) ^ b];
        }

        for (int i = 0; i < 0x40; i++)
        {
            int index = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data[(0x100 + 4 * i)..]) & 0x1FFC);
            uint key = BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(index)) ^ crc;
            Span<byte> word = data.Slice(0x200 + 4 * i, 4);
            BinaryPrimitives.WriteUInt32LittleEndian(word, BinaryPrimitives.ReadUInt32LittleEndian(word) ^ key);
        }
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i << 24;
            for (int j = 0; j < 8; j++)
            {
                c = (c & 0x80000000) != 0 ? (c << 1) ^ 0x04C11DB7 : c << 1;
            }

            table[i] = c;
        }

        return table;
    }
}
