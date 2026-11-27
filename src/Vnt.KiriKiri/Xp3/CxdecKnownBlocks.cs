using System.Diagnostics;
using System.Text.Json;

namespace Vnt.KiriKiri.Xp3;

/// <summary>A game in GARbro's database, with the executable names GARbro gives for it; some games have none.</summary>
public sealed record CxdecKnownGame(string Title, string[] Executables);

/// <summary>Keys from GARbro's database: a control block GARbro stores itself, and the games that use it.</summary>
/// <param name="Games">Usually one; several when one developer used the same keys for several games.</param>
public sealed record CxdecKnownBlock(IReadOnlyList<CxdecKnownGame> Games, CxdecScheme Scheme, byte[] ControlBlock)
{
    /// <summary>
    /// The game these keys are for, named in messages: the one GARbro names a folder's executable for, or failing
    /// that the first, with how many others share the keys.
    /// </summary>
    public string Name(ICollection<string> executables)
    {
        if (Games.FirstOrDefault(g => g.Executables.Any(executables.Contains)) is { } game)
        {
            return game.Title;
        }

        return Games.Count == 1 ? Games[0].Title : $"{Games[0].Title} and {Games.Count - 1} other games with the same keys";
    }
}

/// <summary>
/// vnt's list of cxdec games whose plugin doesn't hold its control block as it is (<c>KnownCxdecBlocks.json</c>,
/// embedded): 46 sets of keys for 63 games, imported from GARbro's database (MIT; see THIRD-PARTY-NOTICES.md) by
/// .claude/skills/encrypted-games/scripts/garbro_cxdec.py. Nikuniku is one: its plugin keeps the block encrypted and
/// builds it while the game runs (dev-docs/games/nikuniku.md). Games whose plugin holds the block need no list: vnt
/// works their keys out (<see cref="CxdecKeySearch"/>).
/// </summary>
public static class CxdecKnownBlocks
{
    private const string ResourceName = "Vnt.KiriKiri.KnownCxdecBlocks.json";
    private const int SampleFiles = 12;
    private const long SampleMaxSize = 16 * 1024;

    private static readonly Lazy<IReadOnlyList<CxdecKnownBlock>> Loaded = new(Load);

    public static IReadOnlyList<CxdecKnownBlock> All => Loaded.Value;

    /// <summary>
    /// The known keys that decrypt a dozen of the archives' smaller files to their checksums, then 300 files like a
    /// search result (<see cref="CxdecKeySearch"/>). Keys of games GARbro names the folder's executables for are
    /// tried first; the others follow, since some games have no executable names.
    /// </summary>
    /// <param name="plugin">The game's plugin with a control block, kept with the keys to tie them to the game; null for none.</param>
    public static async Task<CxdecSearchResult> FindAsync(
        string gameDirectory, CxdecPlugin? plugin, IReadOnlyList<string> archives, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var readers = new List<Xp3Reader>();
        try
        {
            List<(Xp3Reader Reader, Xp3Entry Entry)> files = CxdecKeySearch.OpenFiles(archives, readers);
            var samples = new List<(uint Hash, byte[] Data)>();
            foreach ((Xp3Reader reader, Xp3Entry entry) in CxdecKeySearch.Spread([.. files.Where(f => f.Entry.Size <= SampleMaxSize)], SampleFiles))
            {
                samples.Add((entry.Checksum, await CxdecKeySearch.ReadStoredAsync(reader, entry, cancellationToken)));
            }

            if (samples.Count == 0)
            {
                return new CxdecSearchResult(null, 0, watch.Elapsed);
            }

            HashSet<string> executables = Directory.Exists(gameDirectory)
                ? new(Directory.EnumerateFiles(gameDirectory, "*.exe").Select(Path.GetFileName).OfType<string>(), StringComparer.OrdinalIgnoreCase)
                : [];
            foreach (CxdecKnownBlock known in All.OrderBy(k => k.Games.Any(g => g.Executables.Any(executables.Contains)) ? 0 : 1))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var cipher = new CxdecCipher(known.Scheme, known.ControlBlock, plugin, known.Name(executables));
                if (samples.All(s => Decrypts(cipher, s.Hash, s.Data)) && await CxdecKeySearch.CheckAsync(cipher, files, cancellationToken) is > 0 and var checkedFiles)
                {
                    return new CxdecSearchResult(cipher, checkedFiles, watch.Elapsed);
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

    private static bool Decrypts(CxdecCipher cipher, uint hash, byte[] stored)
    {
        byte[] data = (byte[])stored.Clone();
        cipher.Apply(hash, 0, data);
        return Adler32.Compute(data) == hash;
    }

    private static IReadOnlyList<CxdecKnownBlock> Load()
    {
        using Stream stream = typeof(CxdecKnownBlocks).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The resource {ResourceName} is missing from the build.");
        using JsonDocument document = JsonDocument.Parse(stream);
        var blocks = new List<CxdecKnownBlock>();
        foreach (JsonElement s in document.RootElement.GetProperty("schemes").EnumerateArray())
        {
            static byte[] Order(JsonElement element, string name) => [.. element.GetProperty(name).EnumerateArray().Select(v => v.GetByte())];

            blocks.Add(new CxdecKnownBlock(
                [.. s.GetProperty("games").EnumerateArray().Select(g => new CxdecKnownGame(
                    g.GetProperty("title").GetString()!, [.. g.GetProperty("exe").EnumerateArray().Select(n => n.GetString()!)]))],
                new CxdecScheme(s.GetProperty("mask").GetUInt32(), s.GetProperty("offset").GetUInt32(), Order(s, "prolog"), Order(s, "odd"), Order(s, "even")),
                Convert.FromBase64String(s.GetProperty("controlBlock").GetString()!)));
        }

        return blocks;
    }
}
