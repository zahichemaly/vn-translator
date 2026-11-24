namespace Vnt.ShiinaRio.Warc;

/// <summary>
/// The cipher keyed by the engine's built-in string, which WARC 1.3 and later use for the archive index. It covers
/// the first 1 KB of a block. Its starting point comes from a sine-integral and a gamma variate computed in
/// doubles from the block's first two bytes and length, and from a 32-bit linear congruential generator.
/// Bytes 0 and 1 are never changed, so both directions start from the same values.
/// </summary>
/// <remarks>
/// Written from GARbro's description of the format (MIT; see dev-docs/PLAN.md, References). Entry contents add the
/// game's own keys (<see cref="WarcScheme"/>): one byte of an image, chosen by the length, changes the starting point,
/// and a SHA-1-like step over bytes 44–108 hides bytes 4–44 (<see cref="WarcEntryKey"/>).
/// </remarks>
internal static class WarcKeyCipher
{
    private const int CoveredLength = 1024;

    /// <summary>Entries longer than this get the SHA-1-like step; the stream cipher then starts this far in.</summary>
    internal const int HelperLength = 0x80;

    /// <summary>"Crypt Type 20011002 - Copyright(C) 2000 Y.Yamada/STUDIO " and よしくん, in Shift-JIS.</summary>
    private static readonly byte[] Key = BuildKey();

    /// <summary>Decrypts <paramref name="data"/> in place.</summary>
    /// <param name="seedLength">
    /// The length the engine decrypts: for the index, the size of its fixed index buffer, which can be longer than
    /// the bytes stored in the file. Only the first 1 KB is changed, and no byte depends on later ones.
    /// </param>
    public static void Decrypt(Span<byte> data, uint seedLength) => Apply(data, seedLength, encrypt: false, scheme: null);

    /// <summary>The inverse of <see cref="Decrypt"/>.</summary>
    public static void Encrypt(Span<byte> data, uint seedLength) => Apply(data, seedLength, encrypt: true, scheme: null);

    /// <summary>Decrypts an entry's stored bytes after its 8-byte tag, in place, with the game's own keys.</summary>
    public static void DecryptEntry(Span<byte> payload, WarcScheme scheme) => Apply(payload, (uint)payload.Length, encrypt: false, scheme);

    /// <summary>The inverse of <see cref="DecryptEntry"/>.</summary>
    public static void EncryptEntry(Span<byte> payload, WarcScheme scheme) => Apply(payload, (uint)payload.Length, encrypt: true, scheme);

    /// <summary>The generator's first value for an entry whose payload is <paramref name="payloadLength"/> bytes.</summary>
    internal static uint FirstRandom(uint payloadLength) => new Lcg(payloadLength).Next();

    /// <summary>
    /// The image byte an entry's cipher uses: where <paramref name="random"/>, the generator's first value, points
    /// in an image of <paramref name="imageLength"/> bytes. The key search uses it to try image lengths.
    /// </summary>
    internal static int ImageIndex(uint random, int imageLength) => (int)(random * (imageLength / 4294967296.0));

    private static void Apply(Span<byte> data, uint seedLength, bool encrypt, WarcScheme? scheme)
    {
        if (seedLength < 3 || data.Length < 3)
        {
            return;
        }

        int end = (int)Math.Min(Math.Min(seedLength, CoveredLength), (uint)data.Length);
        var random = new Lcg(seedLength);
        int a = unchecked((sbyte)data[0] ^ (sbyte)seedLength);
        int b = unchecked((sbyte)data[1] ^ (sbyte)(seedLength / 2));

        uint factor = 0;
        int start = 0;
        if (scheme is not null)
        {
            // One byte of the image, at a place chosen by the generator, moves the starting point.
            int index = ImageIndex(random.Next(), scheme.Image.Length);
            factor = WarcEntryKey.Spread(unchecked(random.State + scheme.Image[index])) & 0xFFFFFFF;
            if (end > HelperLength && scheme.Version > 2350)
            {
                WarcEntryKey.Apply(data[4..], scheme); // its own inverse: it reads bytes it doesn't change
                start = HelperLength;
                end -= HelperLength;
            }
        }

        // The engine (MSVC) converts a negative double to a 32-bit integer with wrap-around. .NET saturates
        // out-of-range conversions, so go through int: the value always fits (|Si(x)| < 2).
        random.State ^= unchecked((uint)(int)(SineIntegral(a) * 100000000.0));

        double angle = 0.0;
        if ((a | b) != 0)
        {
            angle = Math.Acos(a / Math.Sqrt(a * a + b * b)) / Math.PI * 180.0;
        }

        if (b < 0)
        {
            angle = 360.0 - angle;
        }

        int x = (int)(unchecked(factor + (byte)GammaVariate(random, angle)) % (uint)Key.Length);
        int n = 0;
        for (int i = 2; i < end; i++)
        {
            byte k = (byte)(Key[n] ^ Key[x]);
            byte d = data[start + i];
            if (encrypt)
            {
                x = d % Key.Length;
                d ^= k;
                d = (byte)((d << 1) | (d >> 7));
                d ^= random.NextByte();
            }
            else
            {
                d ^= random.NextByte();
                d = (byte)((d >> 1) | (d << 7));
                d ^= k;
                x = d % Key.Length;
            }

            data[start + i] = d;
            if (++n >= Key.Length)
            {
                n = 0;
            }
        }
    }

    private static byte[] BuildKey()
    {
        ReadOnlySpan<byte> text = "Crypt Type 20011002 - Copyright(C) 2000 Y.Yamada/STUDIO "u8;
        ReadOnlySpan<byte> yoshikun = [0x82, 0xE6, 0x82, 0xB5, 0x82, 0xAD, 0x82, 0xF1];
        var key = new byte[text.Length + yoshikun.Length];
        text.CopyTo(key);
        yoshikun.CopyTo(key.AsSpan(text.Length));
        return key;
    }

    /// <summary>The sine integral Si(a): a series below 18, the asymptotic expansion above.</summary>
    private static double SineIntegral(double a)
    {
        if (a < 0)
        {
            return -SineIntegral(-a);
        }

        if (a < 18.0)
        {
            double sum = a, term = a, square = -(a * a);
            for (int j = 3; j < 1000; j += 2)
            {
                term *= square / (j * (j - 1));
                sum += term / j;
                if (sum == square)
                {
                    break;
                }
            }

            return sum;
        }

        int flags = 0;
        double v0 = 0, v1 = 0, v0Low = 0, v1Low = 0, v0High = 2.0, v1High = 2.0;
        double div = 1 / a;
        int i = 0;
        do
        {
            v0 += div;
            div *= ++i / a;
            if (v0 < v0High) { v0High = v0; } else { flags |= 1; }

            v1 += div;
            div *= ++i / a;
            if (v1 < v1High) { v1High = v1; } else { flags |= 2; }

            v0 -= div;
            div *= ++i / a;
            if (v0 > v0Low) { v0Low = v0; } else { flags |= 4; }

            v1 -= div;
            div *= ++i / a;
            if (v1 > v1Low) { v1Low = v1; } else { flags |= 8; }
        }
        while (flags != 0xF);

        return ((Math.PI - Math.Cos(a) * (v0Low + v0High)) - (Math.Sin(a) * (v1Low + v1High))) / 2.0;
    }

    /// <summary>A gamma-distributed number with shape <paramref name="a"/>, drawn from the generator, times 256.</summary>
    private static uint GammaVariate(Lcg random, double a)
    {
        double v1, v2, v3;
        if (a > 1.0)
        {
            double v0 = Math.Sqrt(a * 2 - 1);
            while (true)
            {
                v1 = 1 - random.NextUnit();
                v2 = 2.0 * random.NextUnit() - 1.0;
                if (v1 * v1 + v2 * v2 > 1.0)
                {
                    continue;
                }

                v2 /= v1;
                v3 = v2 * v0 + a - 1.0;
                if (v3 <= 0)
                {
                    continue;
                }

                v1 = (a - 1.0) * Math.Log(v3 / (a - 1.0)) - v2 * v0;
                if (v1 < -50.0)
                {
                    continue;
                }

                if (random.NextUnit() <= Math.Exp(v1) * (v2 * v2 + 1.0))
                {
                    break;
                }
            }
        }
        else
        {
            double v0 = Math.Exp(1.0) / (a + Math.Exp(1.0));
            do
            {
                v1 = random.NextUnit();
                v2 = random.NextUnit();
                if (v1 < v0)
                {
                    v3 = Math.Pow(v2, 1.0 / a);
                    v1 = Math.Exp(-v3);
                }
                else
                {
                    v3 = 1.0 - Math.Log(v2);
                    v1 = Math.Pow(v3, a - 1.0);
                }
            }
            while (random.NextUnit() >= v1);
        }

        return (uint)(v3 * 256.0);
    }

    /// <summary>The engine's linear congruential generator.</summary>
    private sealed class Lcg(uint seed)
    {
        public uint State { get; set; } = seed;

        public uint Next()
        {
            State = unchecked(1566083941u * State + 1u);
            return State;
        }

        /// <summary>The next value as a fraction in [0, 1).</summary>
        public double NextUnit() => Next() / 4294967296.0;

        /// <summary>The next value's top byte, as the engine computes it (value / 2^24, truncated).</summary>
        public byte NextByte() => (byte)(Next() / 16777216.0);
    }
}
