namespace Vnt.KiriKiri.Xp3;

/// <summary>The Adler-32 checksum XP3 stores for each file.</summary>
public static class Adler32
{
    public const uint Initial = 1;

    private const uint Modulus = 65521;

    /// <summary>The largest run of bytes that can be summed before the 32-bit sums could overflow.</summary>
    private const int MaxRun = 5552;

    public static uint Update(uint checksum, ReadOnlySpan<byte> data)
    {
        uint a = checksum & 0xFFFF;
        uint b = checksum >> 16;
        while (!data.IsEmpty)
        {
            int run = Math.Min(data.Length, MaxRun);
            foreach (byte value in data[..run])
            {
                a += value;
                b += a;
            }

            a %= Modulus;
            b %= Modulus;
            data = data[run..];
        }

        return (b << 16) | a;
    }

    public static uint Compute(ReadOnlySpan<byte> data) => Update(Initial, data);
}
