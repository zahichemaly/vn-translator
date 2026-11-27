using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Vnt.KiriKiri.Xp3;

/// <summary>What <see cref="CxdecKeySearch"/> found.</summary>
/// <param name="Cipher">The game's keys, or null when they couldn't be worked out.</param>
/// <param name="CheckedFiles">How many files decrypted to their checksums with the keys.</param>
public sealed record CxdecSearchResult(CxdecCipher? Cipher, int CheckedFiles, TimeSpan Elapsed);

/// <summary>
/// Works out a game's cxdec settings (<see cref="CxdecScheme"/>) from its own files, with no list of known games. The
/// archive index holds every file's Adler-32 of its decrypted contents, which tells whether a guess is right:
/// <list type="number">
/// <item><b>Observations:</b> a small file lies wholly before the point where its second key takes over, so one byte
/// XORs all of it. The byte whose result matches the file's Adler-32 is the low byte of the first result of the
/// program the file's hash picks.</item>
/// <item><b>Orders:</b> the 3! × 6! × 8! ways to order the generator's choices are searched, choosing each slot only
/// when a program first needs it, and keeping the orders whose programs give every observed byte. A few dozen
/// observations leave one answer.</item>
/// <item><b>Mask and offset:</b> with the orders, each medium-sized file's switch point is where its two keys give its
/// Adler-32; every switch point is <c>(hash &amp; mask) + offset</c>.</item>
/// <item><b>Check:</b> a spread of files, small and large, decrypts to its checksums.</item>
/// </list>
/// Found for SINCLIENT first (dev-docs/games/sinclient.md). A game with a changed cxdec (another random generator,
/// extra steps) gives no answer.
/// </summary>
public static class CxdecKeySearch
{
    /// <summary>Files this small almost always lie before the switch point (273 bytes or more in the games seen).</summary>
    private const int ObservationSize = 128;
    private const int MaxObservations = 400;
    private const int MinObservations = 6;
    private const int MaxSolutions = 8;

    /// <summary>The search runs in parallel for the choices of this many slots, then one task per branch.</summary>
    private const int ParallelDepth = 3;

    private const int BoundarySamples = 400;
    private const int MinBoundaries = 12;
    private const int CheckFiles = 300;
    private const long CheckBytes = 64L * 1024 * 1024;

    public static Task<CxdecSearchResult> FindAsync(CxdecPlugin plugin, IReadOnlyList<string> archives, CancellationToken cancellationToken) =>
        FindAsync(plugin, archives, null, cancellationToken);

    /// <param name="start">Orders some of whose slots are already chosen, so tests search less; null for none.</param>
    internal static async Task<CxdecSearchResult> FindAsync(
        CxdecPlugin plugin, IReadOnlyList<string> archives, CxdecOrders? start, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var readers = new List<Xp3Reader>();
        try
        {
            List<(Xp3Reader Reader, Xp3Entry Entry)> files = OpenFiles(archives, readers);
            uint[] block = CxdecPlugin.Words(plugin.ControlBlock);
            List<(uint Hash, byte Key)> observations = await ObserveAsync(files, cancellationToken);
            if (observations.Count < MinObservations)
            {
                return new CxdecSearchResult(null, 0, watch.Elapsed);
            }

            List<CxdecOrders> solutions = await Task.Run(() => SearchOrders(block, observations, cancellationToken, start), cancellationToken);
            foreach (CxdecOrders orders in solutions)
            {
                foreach ((uint mask, uint offset) in await FindBoundariesAsync(orders, block, files, cancellationToken))
                {
                    if (orders.ToScheme(mask, offset) is not { } scheme)
                    {
                        continue;
                    }

                    var cipher = new CxdecCipher(scheme, plugin);
                    int checkedFiles = await CheckAsync(cipher, files, cancellationToken);
                    if (checkedFiles > 0)
                    {
                        return new CxdecSearchResult(cipher, checkedFiles, watch.Elapsed);
                    }
                }
            }

            return new CxdecSearchResult(null, 0, watch.Elapsed);
        }
        finally
        {
            foreach (Xp3Reader reader in readers)
            {
                reader.Dispose();
            }
        }
    }

    /// <summary>
    /// Opens the archives as stored (added to <paramref name="readers"/>, which the caller disposes) and lists the
    /// files a checksum can judge: not empty, with an Adler-32, and not the anti-extraction decoy.
    /// </summary>
    internal static List<(Xp3Reader Reader, Xp3Entry Entry)> OpenFiles(IReadOnlyList<string> archives, List<Xp3Reader> readers)
    {
        var files = new List<(Xp3Reader Reader, Xp3Entry Entry)>();
        foreach (string archive in archives)
        {
            Xp3Reader reader = Xp3Reader.Open(archive);
            readers.Add(reader);
            files.AddRange(reader.Xp3Entries
                .Where(e => e.Checksum != 0 && e.Size > 0 && !e.Path.StartsWith("$$$", StringComparison.Ordinal))
                .Select(e => (reader, e)));
        }

        return files;
    }

    /// <summary>Small files that exactly one XOR byte (never 0 in cxdec) turns into their Adler-32: (hash, byte).</summary>
    private static async Task<List<(uint Hash, byte Key)>> ObserveAsync(
        List<(Xp3Reader Reader, Xp3Entry Entry)> files, CancellationToken cancellationToken)
    {
        var observations = new List<(uint, byte)>();
        foreach ((Xp3Reader reader, Xp3Entry entry) in files.Where(f => f.Entry.Size <= ObservationSize).OrderBy(f => f.Entry.Size).Take(MaxObservations))
        {
            byte[] data = await ReadStoredAsync(reader, entry, cancellationToken);
            int found = -1;
            for (int key = 1; key < 256; key++)
            {
                if (AdlerXor(data, (byte)key) == entry.Checksum)
                {
                    found = found < 0 ? key : 256;
                }
            }

            if (found is > 0 and < 256)
            {
                observations.Add((entry.Checksum, (byte)found));
            }
        }

        return observations;
    }

    /// <summary>
    /// Every order of the generator's choices whose programs give every observed byte, up to a few. The seeds with the
    /// most observations go first, and each slot is chosen only when a program first needs it.
    /// </summary>
    internal static List<CxdecOrders> SearchOrders(
        uint[] block, IReadOnlyList<(uint Hash, byte Key)> observations, CancellationToken cancellationToken, CxdecOrders? start = null)
    {
        (uint Seed, (uint Argument, byte Key)[] Items)[] seeds = [.. observations
            .GroupBy(o => o.Hash & CxdecProgram.SeedMask)
            .Select(g => (g.Key, g.Select(o => (o.Hash >> 7, o.Key)).Distinct().ToArray()))
            .OrderByDescending(s => s.Item2.Length)
            .ThenBy(s => s.Key)];
        var solutions = new ConcurrentBag<CxdecOrders>();

        // next: the seed whose program is checked next; depth: how many slots this branch has chosen.
        void Search(CxdecOrders orders, CxdecProgramBuilder builder, int next, int depth)
        {
            if (solutions.Count > MaxSolutions || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (next == seeds.Length)
            {
                solutions.Add(orders.Clone());
                return;
            }

            if (!builder.Build(seeds[next].Seed, orders))
            {
                (int kind, int index) = builder.OpenSlot;
                int[] slots = orders.Slots(kind);
                int[] free = [.. Enumerable.Range(0, slots.Length).Where(v => Array.IndexOf(slots, v) < 0)];
                if (depth < ParallelDepth)
                {
                    Parallel.ForEach(free, value =>
                    {
                        CxdecOrders branch = orders.Clone();
                        branch.Slots(kind)[index] = value;
                        Search(branch, new CxdecProgramBuilder(), next, depth + 1);
                    });
                }
                else
                {
                    foreach (int value in free)
                    {
                        slots[index] = value;
                        Search(orders, builder, next, depth + 1);
                    }

                    slots[index] = -1;
                }

                return;
            }

            ReadOnlySpan<uint> code = CollectionsMarshal.AsSpan(builder.Code);
            foreach ((uint argument, byte key) in seeds[next].Items)
            {
                uint low = CxdecProgram.Execute(code, block, argument) & 0xff;
                if ((low == 0 ? 1 : low) != key)
                {
                    return;
                }
            }

            Search(orders, builder, next + 1, depth);
        }

        Search(start ?? new CxdecOrders(), new CxdecProgramBuilder(), 0, 0);
        cancellationToken.ThrowIfCancellationRequested();
        return [.. solutions];
    }

    /// <summary>
    /// The masks and offsets that every switch point fits, largest offset first. A file's switch point is where its
    /// first key's decryption gives way to its second's such that the whole file has its Adler-32.
    /// </summary>
    private static async Task<List<(uint Mask, uint Offset)>> FindBoundariesAsync(
        CxdecOrders orders, uint[] block, List<(Xp3Reader Reader, Xp3Entry Entry)> files, CancellationToken cancellationToken)
    {
        var builder = new CxdecProgramBuilder();
        (uint Ret1, uint Ret2) Run(uint key)
        {
            builder.Build(key & CxdecProgram.SeedMask, orders);
            ReadOnlySpan<uint> code = CollectionsMarshal.AsSpan(builder.Code);
            uint argument = key >> 7;
            return (CxdecProgram.Execute(code, block, argument), CxdecProgram.Execute(code, block, ~argument));
        }

        var boundaries = new List<(uint Hash, int Boundary)>();
        foreach ((Xp3Reader reader, Xp3Entry entry) in Spread(files.Where(f => f.Entry.Size is > 64 and <= 16384).ToList(), BoundarySamples))
        {
            byte[] data = await ReadStoredAsync(reader, entry, cancellationToken);
            byte[] first = Decode(Run(entry.Checksum), data);
            byte[] second = Decode(Run((entry.Checksum >> 16) ^ entry.Checksum), data);
            if (FindBoundary(entry.Checksum, first, second) is int boundary and >= 0 && boundary < data.Length)
            {
                boundaries.Add((entry.Checksum, boundary));
            }
        }

        var fits = new List<(uint, uint)>();
        if (boundaries.Count < MinBoundaries)
        {
            return fits;
        }

        int lowest = boundaries.Min(b => b.Boundary);
        for (long offset = lowest; offset >= Math.Max(0, lowest - 0x10000); offset--)
        {
            uint mask = 0, outside = 0;
            bool fit = true;
            foreach ((uint hash, int boundary) in boundaries)
            {
                uint low = (uint)(boundary - offset);
                if ((low & ~hash) != 0)
                {
                    fit = false;
                    break;
                }

                mask |= low;
                outside |= hash & ~low;
            }

            if (fit && (mask & outside) == 0)
            {
                fits.Add((mask, (uint)offset));
            }
        }

        return fits;
    }

    /// <summary>A whole file decrypted with one key's results, as GARbro's Decode does from position 0.</summary>
    private static byte[] Decode((uint Ret1, uint Ret2) results, byte[] data)
    {
        (uint ret1, uint ret2) = results;
        uint key1 = ret2 >> 16, key2 = ret2 & 0xffff;
        byte key3 = (byte)ret1;
        if (key1 == key2)
        {
            key2++;
        }

        if (key3 == 0)
        {
            key3 = 1;
        }

        byte[] plain = new byte[data.Length];
        for (int i = 0; i < data.Length; i++)
        {
            plain[i] = (byte)(data[i] ^ key3);
        }

        if (key2 < data.Length)
        {
            plain[key2] ^= (byte)(ret1 >> 16);
        }

        if (key1 < data.Length)
        {
            plain[key1] ^= (byte)(ret1 >> 8);
        }

        return plain;
    }

    /// <summary>The one point where <paramref name="first"/>'s bytes give way to <paramref name="second"/>'s for the Adler-32, or -1.</summary>
    private static int FindBoundary(uint hash, byte[] first, byte[] second)
    {
        int n = first.Length;
        var sumA = new long[n + 1];
        var weightedA = new long[n + 1];
        var sumB = new long[n + 1];
        var weightedB = new long[n + 1];
        for (int i = 0; i < n; i++)
        {
            sumA[i + 1] = sumA[i] + first[i];
            weightedA[i + 1] = weightedA[i] + ((long)i * first[i]);
            sumB[i + 1] = sumB[i] + second[i];
            weightedB[i + 1] = weightedB[i] + ((long)i * second[i]);
        }

        int found = -1;
        for (int split = 0; split <= n; split++)
        {
            // Adler-32 of n bytes: a = 1 + Σx, b = n + Σ (n - i)·x_i, both mod 65521.
            long sum = sumA[split] + sumB[n] - sumB[split];
            long weighted = weightedA[split] + weightedB[n] - weightedB[split];
            long a = (1 + sum) % 65521;
            long b = (((n + ((long)n * sum) - weighted) % 65521) + 65521) % 65521;
            if ((uint)((b << 16) | a) == hash)
            {
                if (found >= 0)
                {
                    return -1;
                }

                found = split;
            }
        }

        return found;
    }

    /// <summary>How many of a spread of files, small to large, decrypt to their checksums; 0 when any doesn't.</summary>
    internal static async Task<int> CheckAsync(CxdecCipher cipher, List<(Xp3Reader Reader, Xp3Entry Entry)> files, CancellationToken cancellationToken)
    {
        int checkedFiles = 0;
        long bytes = 0;
        foreach ((Xp3Reader reader, Xp3Entry entry) in Spread(files.Where(f => f.Entry.Size <= CheckBytes / 8).ToList(), CheckFiles))
        {
            if (bytes + entry.Size > CheckBytes)
            {
                continue;
            }

            byte[] data = await ReadStoredAsync(reader, entry, cancellationToken);
            cipher.Apply(entry.Checksum, 0, data);
            if (Adler32.Compute(data) != entry.Checksum)
            {
                return 0;
            }

            checkedFiles++;
            bytes += entry.Size;
        }

        return checkedFiles;
    }

    /// <summary>Up to <paramref name="count"/> files spread evenly over all sizes.</summary>
    internal static IEnumerable<(Xp3Reader Reader, Xp3Entry Entry)> Spread(List<(Xp3Reader Reader, Xp3Entry Entry)> files, int count)
    {
        List<(Xp3Reader Reader, Xp3Entry Entry)> sorted = [.. files.OrderBy(f => f.Entry.Size)];
        if (sorted.Count <= count)
        {
            return sorted;
        }

        return Enumerable.Range(0, count).Select(i => sorted[(int)((long)i * sorted.Count / count)]);
    }

    private static uint AdlerXor(byte[] data, byte key)
    {
        uint a = 1, b = 0;
        foreach (byte x in data)
        {
            a = (a + (uint)(x ^ key)) % 65521;
            b = (b + a) % 65521;
        }

        return (b << 16) | a;
    }

    internal static async Task<byte[]> ReadStoredAsync(Xp3Reader reader, Xp3Entry entry, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream((int)Math.Min(entry.Size, int.MaxValue));
        await reader.ExtractUncheckedAsync(entry, buffer, cancellationToken);
        return buffer.ToArray();
    }
}
