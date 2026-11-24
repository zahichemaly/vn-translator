using System.Buffers.Binary;
using Vnt.Core;

namespace Vnt.ShiinaRio.Warc;

/// <summary>
/// Finds a game's own WARC keys (<see cref="WarcScheme"/>) in its executable on disk (dev-docs/TEST-GAME5.md, "The
/// keys inside BR.EXE"):
/// <list type="number">
/// <item>The executable's loader XORs its <c>.data</c> section with a key that repeats every 256 bytes. <c>.data</c> is
/// mostly zeros, so the most common byte at each of the 256 positions is the key. An executable that isn't
/// encrypted comes out unchanged.</item>
/// <item>In the decrypted <c>.data</c>, after the engine's key string, come the engine's picture (a JPEG and a short
/// text), the region (a PNG) and five helper numbers.</item>
/// <item>The picture's exact length and where the numbers start aren't marked, so each candidate decrypts some of the
/// archive's encrypted entries, and zlib's checksum says which one is right.</item>
/// </list>
/// </summary>
internal static class ExecutableKeys
{
    private const int KeyPeriod = 256;
    private const long LargestExecutable = 64L * 1024 * 1024;

    /// <summary>Entries decrypted to choose between candidates, smallest first.</summary>
    private const int QuickChecks = 4;

    /// <summary>
    /// Entries a candidate must decrypt to be kept. A wrong image length still picks the same image byte for about
    /// half of the entries, so a few aren't enough (4 let 58 candidates through in the test game); 32 leave one.
    /// </summary>
    private const int FullChecks = 32;

    /// <summary>The image ends between its JPEG end marker and the PNG; this caps how far.</summary>
    private const int LongestTail = 4096;

    /// <summary>
    /// The start of the engine's key string. The index uses "Crypt Type 20011002 - …", but BR.EXE holds "Crypt Type
    /// Yoshikun - …", so only the common start marks where the keys begin.
    /// </summary>
    private static ReadOnlySpan<byte> KeyString => "Crypt Type "u8;

    private static ReadOnlySpan<byte> JpegStart => [0xFF, 0xD8, 0xFF];

    /// <summary>
    /// The game's keys, checked by decrypting encrypted entries of <paramref name="archive"/>, or null when no
    /// executable in <paramref name="gameDirectory"/> gives keys that decrypt them.
    /// </summary>
    /// <param name="version">The engine version from RIO.INI (2480 for 2.48); null tries the likely ones.</param>
    public static WarcScheme? Find(string gameDirectory, int? version, WarcReader archive)
    {
        List<(WarcRow Row, byte[] Stored)> samples = archive.WarcEntries
            .Select(e => e.Row)
            .Where(r => r.IsEncrypted && !r.UsesDecodeTable && r.StoredSize > WarcFormat.EntryHeaderSize)
            .OrderBy(r => r.StoredSize)
            .Select(r => (Row: r, Stored: archive.ReadStored(r)))
            .Where(s => WarcFormat.ReadTag(s.Stored) == WarcFormat.TagYpk)
            .Take(FullChecks)
            .ToList();
        if (samples.Count == 0)
        {
            return null;
        }

        // Quick checks use entries long enough for the SHA-1-like step, so the helper numbers are tested too.
        List<(WarcRow, byte[])> quick = samples.Where(s => s.Row.StoredSize > 0x100).Take(QuickChecks).ToList();
        if (quick.Count == 0)
        {
            quick = samples.Take(QuickChecks).ToList();
        }

        int[] versions = version is { } known ? [known] : [2480, 2380, 2300];
        foreach (string executable in Executables(gameDirectory))
        {
            if (FindIn(executable, versions, quick, samples) is { } scheme)
            {
                return scheme;
            }
        }

        return null;
    }

    private static IEnumerable<string> Executables(string gameDirectory) =>
        Directory.Exists(gameDirectory)
            ? Directory.EnumerateFiles(gameDirectory, "*.exe")
                .Select(path => new FileInfo(path))
                .Where(file => file.Length <= LargestExecutable)
                .OrderBy(file => file.Length)
                .Select(file => file.FullName)
            : [];

    private static WarcScheme? FindIn(
        string executable, int[] versions, List<(WarcRow Row, byte[] Stored)> quick, List<(WarcRow Row, byte[] Stored)> all)
    {
        if (DecryptedDataSection(executable) is not { } data)
        {
            return null;
        }

        int keyAt = data.AsSpan().IndexOf(KeyString);
        int jpegAt = keyAt < 0 ? -1 : data.AsSpan(keyAt).IndexOf(JpegStart) is int j and >= 0 ? keyAt + j : -1;
        int jpegEnd = jpegAt >= 0 && JpegLength(data, jpegAt) is int length and > 0 ? jpegAt + length : -1;
        if (jpegEnd < 0)
        {
            return null;
        }

        int pngAt = data.AsSpan(jpegEnd, Math.Min(LongestTail, data.Length - jpegEnd)).IndexOf(RegionPng.Signature);
        if (pngAt < 0)
        {
            return null;
        }

        pngAt += jpegEnd;
        int pngLength = RegionPng.Length(data.AsSpan(pngAt));
        byte[]? region = pngLength < 0 ? null : RegionPng.DecodeBgra(data.AsSpan(pngAt, pngLength), WarcScheme.RegionSide, WarcScheme.RegionSide);
        if (region is null)
        {
            return null;
        }

        // Each entry checks only one byte of the image, and a wrong byte still decrypts about one entry in ten, so a
        // length close to the right one can pass every sample. The likeliest ends go first: in BR.EXE the image is
        // the JPEG plus the text after it (a notice in Shift-JIS forbidding use of the picture) up to its zero byte.
        int textEnd = data.AsSpan(jpegEnd, pngAt - jpegEnd).IndexOf((byte)0) is int zero and >= 0 ? jpegEnd + zero : pngAt;
        int[] imageEnds = [.. new[] { textEnd, jpegEnd, pngAt }.Concat(Enumerable.Range(jpegEnd, pngAt - jpegEnd + 1)).Distinct()];

        int helperAt = pngAt + pngLength;
        foreach (int version in versions)
        {
            foreach (int imageEnd in imageEnds)
            {
                for (int skip = 0; skip < 32 && helperAt + skip + 20 <= data.Length; skip += 4)
                {
                    uint[] helper = new uint[5];
                    for (int i = 0; i < 5; i++)
                    {
                        helper[i] = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(helperAt + skip + 4 * i));
                    }

                    var scheme = new WarcScheme(version, data[jpegAt..imageEnd], region, helper, Path.GetFileName(executable));
                    if (DecryptsAll(scheme, quick) && DecryptsAll(scheme, all))
                    {
                        return scheme;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Whether every sample decrypts to a zlib stream that unpacks to its stated size.</summary>
    private static bool DecryptsAll(WarcScheme scheme, List<(WarcRow Row, byte[] Stored)> samples)
    {
        foreach ((WarcRow row, byte[] stored) in samples)
        {
            byte[] copy = stored.ToArray();
            WarcKeyCipher.DecryptEntry(copy.AsSpan(WarcFormat.EntryHeaderSize), scheme);
            try
            {
                Ypk.Unpack(copy, row.UnpackedSize, row.Name);
            }
            catch (VntException)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The executable's <c>.data</c> section, decrypted with the key its zeros give away; null if it has none.</summary>
    internal static byte[]? DecryptedDataSection(string executable)
    {
        byte[] file;
        try
        {
            file = File.ReadAllBytes(executable);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        if (FindSection(file, ".data"u8) is not (int offset, int length))
        {
            return null;
        }

        byte[] data = file.AsSpan(offset, length).ToArray();
        Span<int> counts = stackalloc int[256];
        Span<byte> key = stackalloc byte[KeyPeriod];
        for (int p = 0; p < KeyPeriod; p++)
        {
            counts.Clear();
            for (int i = p; i < data.Length; i += KeyPeriod)
            {
                counts[data[i]]++;
            }

            int best = 0;
            for (int b = 1; b < 256; b++)
            {
                if (counts[b] > counts[best])
                {
                    best = b;
                }
            }

            key[p] = (byte)best;
        }

        for (int i = 0; i < data.Length; i++)
        {
            data[i] ^= key[i % KeyPeriod];
        }

        return data;
    }

    /// <summary>Where a PE section's bytes are in the file, by name.</summary>
    private static (int Offset, int Length)? FindSection(byte[] file, ReadOnlySpan<byte> name)
    {
        if (file.Length < 0x40 || file[0] != 'M' || file[1] != 'Z')
        {
            return null;
        }

        int pe = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(0x3C));
        if (pe < 0 || pe + 24 > file.Length || !file.AsSpan(pe, 4).SequenceEqual("PE\0\0"u8))
        {
            return null;
        }

        int count = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(pe + 6));
        int optional = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(pe + 20));
        for (int i = 0; i < count; i++)
        {
            int at = pe + 24 + optional + 40 * i;
            if (at + 40 > file.Length)
            {
                return null;
            }

            ReadOnlySpan<byte> header = file.AsSpan(at, 40);
            int nameLength = header[..8].IndexOf((byte)0) is int zero and >= 0 ? zero : 8;
            if (!header[..nameLength].SequenceEqual(name))
            {
                continue;
            }

            int virtualSize = BinaryPrimitives.ReadInt32LittleEndian(header[8..]);
            int rawSize = BinaryPrimitives.ReadInt32LittleEndian(header[16..]);
            int rawOffset = BinaryPrimitives.ReadInt32LittleEndian(header[20..]);
            int length = Math.Min(virtualSize > 0 ? virtualSize : rawSize, rawSize);
            return rawOffset >= 0 && length > 0 && rawOffset + (long)length <= file.Length ? (rawOffset, length) : null;
        }

        return null;
    }

    /// <summary>
    /// The length of the JPEG starting at <paramref name="start"/>, through its end marker: marker segments up to the
    /// start of a scan, then entropy-coded data up to the next marker. -1 when it isn't a JPEG.
    /// </summary>
    internal static int JpegLength(byte[] data, int start)
    {
        int at = start + 2;
        while (at + 4 <= data.Length)
        {
            if (data[at] != 0xFF)
            {
                return -1;
            }

            byte marker = data[at + 1];
            if (marker == 0xD9)
            {
                return at + 2 - start;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(at + 2));
            at += 2 + length;
            if (marker == 0xDA)
            {
                while (at + 1 < data.Length && !(data[at] == 0xFF && data[at + 1] != 0x00 && data[at + 1] is < 0xD0 or > 0xD7))
                {
                    at++;
                }
            }
        }

        return -1;
    }
}
