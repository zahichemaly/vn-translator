using System.Buffers.Binary;
using Vnt.Core;

namespace Vnt.ShiinaRio.Warc;

/// <summary>
/// Finds a game's own WARC keys (<see cref="WarcScheme"/>) in its executable on disk (dev-docs/games/bloody-rondo.md, "The
/// keys inside BR.EXE", and dev-docs/games/libra.md):
/// <list type="number">
/// <item>The executable's loader may XOR its <c>.data</c> section with a key that repeats every 256 bytes. <c>.data</c>
/// is mostly zeros, so the most common byte at each of the 256 positions is the key. An executable that isn't
/// encrypted comes out unchanged.</item>
/// <item>In the decrypted <c>.data</c>, after the engine's key string, come the engine's picture (a JPEG, a short text
/// and, from version 2.50, an extra block), the region (a PNG) and five helper numbers.</item>
/// <item>Where the picture ends and where the numbers start aren't marked. Encrypted entries of the game's archives
/// settle both: zlib's checksum says whether an entry decrypts.</item>
/// </list>
/// </summary>
internal static class ExecutableKeys
{
    private const int KeyPeriod = 256;
    private const long LargestExecutable = 64L * 1024 * 1024;

    /// <summary>
    /// Entries the keys must decrypt, the smallest of all the game's archives. They settle the version and the helper
    /// numbers, and most of the picture's length.
    /// </summary>
    private const int SampleCount = 32;

    /// <summary>
    /// Entries added, one at a time, while more than one picture length fits. An entry tells little about the
    /// picture: its byte only picks one of a few starting points of the cipher, so a wrong byte often still decrypts
    /// it. Thirty entries left a wrong length among 13,000 in a unit test.
    /// </summary>
    private const int MostSamples = 256;

    /// <summary>
    /// From version 2.49, larger entries that settle a tie between picture lengths, once vnt's list of known games
    /// says what the game's extra steps are. NUKITASHI's small entries leave two lengths (dev-docs/games/nukitashi.md).
    /// </summary>
    private const int TieBreakers = 32;

    /// <summary>The helper numbers start right after the PNG or up to this many bytes later, in steps of 4.</summary>
    private const int LongestHelperSkip = 28;

    /// <summary>
    /// The start of the engine's key string. The index uses "Crypt Type 20011002 - …", but the executables hold
    /// "Crypt Type Yoshikun - …", so only the common start marks where the keys begin.
    /// </summary>
    private static ReadOnlySpan<byte> KeyString => "Crypt Type "u8;

    private static ReadOnlySpan<byte> JpegStart => [0xFF, 0xD8, 0xFF];

    /// <summary>
    /// The game's keys, checked by decrypting encrypted entries of <paramref name="archives"/>, or null when no
    /// executable in <paramref name="gameDirectory"/> gives keys that decrypt them.
    /// </summary>
    /// <param name="version">The engine version from RIO.INI (2480 for 2.48); null tries the likely ones.</param>
    /// <param name="archives">The game's archives: all share the keys, so the samples come from all of them.</param>
    public static WarcScheme? Find(string gameDirectory, int? version, IReadOnlyList<WarcReader> archives)
    {
        List<Sample> samples = ChooseSamples(archives, version);
        if (samples.Count == 0)
        {
            return null;
        }

        int[] versions = version is { } known ? [known] : [2480, 2380, 2300];
        var tieBreakers = new Lazy<List<Sample>>(() => ChooseTieBreakers(archives));
        foreach (string executable in Executables(gameDirectory))
        {
            if (FindIn(executable, versions, samples, tieBreakers) is { } scheme)
            {
                return scheme;
            }
        }

        return null;
    }

    /// <summary>An encrypted zlib entry as stored, and the generator's first value, which picks its picture byte.</summary>
    private sealed record Sample(WarcRow Row, byte[] Stored)
    {
        public uint Random { get; } = WarcKeyCipher.FirstRandom((uint)(Stored.Length - WarcFormat.EntryHeaderSize));

        /// <summary>Whether the entry is long enough for the step that uses the helper numbers.</summary>
        public bool ChecksHelper => Stored.Length - WarcFormat.EntryHeaderSize > WarcKeyCipher.HelperLength;
    }

    /// <summary>
    /// The smallest encrypted zlib entries, up to <see cref="MostSamples"/>. From version 2.49 they must be shorter
    /// than the extra steps' reach, which vnt can't undo before it knows the game. Entries with the decode table after
    /// unpacking are fine: that step doesn't change the zlib data. Among the first <see cref="SampleCount"/>, those that
    /// check the helper numbers come first, so wrong numbers fail at once.
    /// </summary>
    private static List<Sample> ChooseSamples(IReadOnlyList<WarcReader> archives, int? version)
    {
        bool extraSteps = version >= WarcFormat.ExtraStepsVersion;
        List<Sample> samples = ReadSamples(
            archives, size => size > 2 && (!extraSteps || size < WarcFormat.ExtraStepLength), MostSamples);
        return [.. samples.Take(SampleCount).OrderByDescending(s => s.ChecksHelper), .. samples.Skip(SampleCount)];
    }

    /// <summary>The smallest encrypted zlib entries the extra steps of engine 2.49 and later change.</summary>
    private static List<Sample> ChooseTieBreakers(IReadOnlyList<WarcReader> archives) =>
        ReadSamples(archives, size => size >= WarcFormat.ExtraStepLength, TieBreakers);

    /// <summary>
    /// Up to <paramref name="count"/> encrypted zlib entries whose stored size after the tag <paramref name="fits"/>,
    /// smallest first, without the decode table before unpacking.
    /// </summary>
    private static List<Sample> ReadSamples(IReadOnlyList<WarcReader> archives, Func<long, bool> fits, int count)
    {
        var candidates = archives
            .SelectMany(archive => archive.WarcEntries.Select(entry => (Archive: archive, entry.Row)))
            .Where(c => (c.Row.Flags & WarcFormat.EncryptedFlag) != 0 && (c.Row.Flags & WarcFormat.DecodeBeforeUnpacking) == 0)
            .Where(c => fits((long)c.Row.StoredSize - WarcFormat.EntryHeaderSize))
            .OrderBy(c => c.Row.StoredSize);

        var samples = new List<Sample>();
        foreach ((WarcReader archive, WarcRow row) in candidates)
        {
            byte[] stored;
            try
            {
                stored = archive.ReadStored(row);
            }
            catch (Exception ex) when (ex is VntException or IOException)
            {
                continue;
            }

            if (WarcFormat.ReadTag(stored) == WarcFormat.TagYpk)
            {
                samples.Add(new Sample(row, stored));
                if (samples.Count == count)
                {
                    break;
                }
            }
        }

        return samples;
    }

    private static IEnumerable<string> Executables(string gameDirectory) =>
        Directory.Exists(gameDirectory)
            ? Directory.EnumerateFiles(gameDirectory, "*.exe")
                .Select(path => new FileInfo(path))
                .Where(file => file.Length <= LargestExecutable)
                .OrderBy(file => file.Length)
                .Select(file => file.FullName)
            : [];

    private static WarcScheme? FindIn(string executable, int[] versions, List<Sample> samples, Lazy<List<Sample>> tieBreakers)
    {
        if (DecryptedDataSection(executable) is not { } data)
        {
            return null;
        }

        int keyAt = data.AsSpan().IndexOf(KeyString);
        int jpegAt = keyAt < 0 ? -1 : data.AsSpan(keyAt).IndexOf(JpegStart) is int j and >= 0 ? keyAt + j : -1;
        int jpegEnd = jpegAt >= 0 && JpegLength(data, jpegAt) is int length and > 0 ? jpegAt + length : -1;
        if (jpegEnd < 0 || data.AsSpan(jpegEnd).IndexOf(RegionPng.Signature) is not (int pngOffset and >= 0))
        {
            return null;
        }

        int pngAt = jpegEnd + pngOffset;
        int pngLength = RegionPng.Length(data.AsSpan(pngAt));
        byte[]? region = pngLength < 0 ? null : RegionPng.DecodeBgra(data.AsSpan(pngAt, pngLength), WarcScheme.RegionSide, WarcScheme.RegionSide);
        if (region is null)
        {
            return null;
        }

        // The picture runs from the JPEG's start to somewhere before the PNG. The likeliest ends go first: in BR.EXE it
        // is the JPEG plus the text after it (a notice in Shift-JIS forbidding use of the picture) up to its zero
        // byte; in 2.50 an extra block follows that zero.
        int textEnd = data.AsSpan(jpegEnd, pngAt - jpegEnd).IndexOf((byte)0) is int zero and >= 0 ? jpegEnd + zero : pngAt;
        int[] likelyEnds = [textEnd, jpegEnd, pngAt];

        int helperAt = pngAt + pngLength;
        foreach (int version in versions)
        {
            for (int skip = 0; skip <= LongestHelperSkip && helperAt + skip + 20 <= data.Length; skip += 4)
            {
                uint[] helper = new uint[5];
                for (int i = 0; i < 5; i++)
                {
                    helper[i] = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(helperAt + skip + 4 * i));
                }

                var scheme = new WarcScheme(version, [0], region, helper, Path.GetFileName(executable));
                List<Sample> first = samples[..Math.Min(SampleCount, samples.Count)];
                if (AllowedPictureBytes(scheme, first) is not { } allowed)
                {
                    continue;
                }

                // Every end at which each sample's picture byte is one that lets it decrypt, likeliest first.
                List<int> ends = [.. likelyEnds.Concat(Enumerable.Range(jpegEnd, pngAt - jpegEnd + 1)).Distinct()
                    .Where(end => Fits(data, jpegAt, end, first, allowed))];
                for (int next = first.Count; ends.Count > 1 && next < samples.Count; next++)
                {
                    // An entry no byte decrypts says nothing about the length; the first samples vouch for the rest.
                    if (AllowedPictureBytes(scheme, [samples[next]]) is [bool[] more])
                    {
                        ends.RemoveAll(end => !Fits(data, jpegAt, end, [samples[next]], [more]));
                    }
                }

                // From 2.49, the small entries may leave a tie. Once the helper numbers name a known game whose extra
                // steps vnt can undo, the entries those steps change settle it.
                if (ends.Count > 1 && version >= WarcFormat.ExtraStepsVersion
                    && KnownSchemes.Find(helper, Path.GetFileName(executable), version) is { Extra: null or { IsSupported: true } } known)
                {
                    foreach (Sample large in tieBreakers.Value)
                    {
                        if (ends.Count == 1)
                        {
                            break;
                        }

                        if (AllowedPictureBytes(scheme, [large], known) is [bool[] more]
                            && ends.Where(end => Fits(data, jpegAt, end, [large], [more])).ToList() is { Count: > 0 } left)
                        {
                            ends = left;
                        }
                    }
                }

                // Ends still left decrypt every sample alike; the likeliest is kept.
                if (ends.Count == 0)
                {
                    continue;
                }

                WarcScheme found = scheme with { Image = data[jpegAt..ends[0]] };
                if (first.All(sample => Decrypts(found, sample)))
                {
                    return found;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// For each sample, the picture bytes that let it decrypt (a one-byte picture makes the cipher use that byte).
    /// Null when a sample decrypts with none: then the version or the helper numbers are wrong.
    /// </summary>
    /// <param name="known">The known game whose first extra step is undone before unpacking, if any.</param>
    private static List<bool[]>? AllowedPictureBytes(WarcScheme scheme, List<Sample> samples, KnownScheme? known = null)
    {
        WarcScheme[] oneByte = [.. Enumerable.Range(0, 256).Select(b => scheme with { Image = [(byte)b] })];
        var allowed = new List<bool[]>(samples.Count);
        foreach (Sample sample in samples)
        {
            var bytes = new bool[256];
            bool any = false;
            for (int b = 0; b < 256; b++)
            {
                bytes[b] = Decrypts(oneByte[b], sample, known);
                any |= bytes[b];
            }

            if (!any)
            {
                return null;
            }

            allowed.Add(bytes);
        }

        return allowed;
    }

    /// <summary>Whether, with the picture ending at <paramref name="end"/>, each sample's picture byte is an allowed one.</summary>
    private static bool Fits(byte[] data, int jpegAt, int end, List<Sample> samples, List<bool[]> allowed)
    {
        for (int i = 0; i < samples.Count; i++)
        {
            if (!allowed[i][data[jpegAt + WarcKeyCipher.ImageIndex(samples[i].Random, end - jpegAt)]])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether the sample decrypts to a zlib stream that unpacks to its stated size, checksum included.</summary>
    private static bool Decrypts(WarcScheme scheme, Sample sample, KnownScheme? known = null)
    {
        byte[] copy = sample.Stored.ToArray();
        WarcKeyCipher.DecryptEntry(copy.AsSpan(WarcFormat.EntryHeaderSize), scheme);
        known?.Extra?.BeforeUnpacking(copy.AsSpan(WarcFormat.EntryHeaderSize));
        try
        {
            Ypk.Unpack(copy, sample.Row.UnpackedSize, sample.Row.Name);
            return true;
        }
        catch (VntException)
        {
            return false;
        }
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
