#:project ../../../../src/Vnt.KiriKiri/Vnt.KiriKiri.csproj
#:property TreatWarningsAsErrors=false

// Runs vnt's cxdec key search (CxdecKeySearch) on a game folder, read-only, then checks every file of every archive
// against its Adler-32. With a scheme from garbro_cxdec.py, it searches with GARbro's control block instead of the
// plugin's and prints GARbro's settings beside vnt's: a check of the search that doesn't come from vnt. A C# probe,
// unlike the skills' Python ones, because it runs vnt's own code.
//
// Usage: dotnet run cxdec_search.cs -- <game folder> [<scheme.json from garbro_cxdec.py>]
using System.Text.Json;
using Vnt.KiriKiri;
using Vnt.KiriKiri.Xp3;

string game = args[0];
CxdecPlugin plugin;
if (args.Length > 1)
{
    using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(args[1]));
    JsonElement root = doc.RootElement;
    byte[] block = new byte[CxdecPlugin.ControlBlockSize];
    int i = 0;
    foreach (JsonElement word in root.GetProperty("block").EnumerateArray())
    {
        BitConverter.GetBytes(word.GetUInt32()).CopyTo(block, 4 * i++);
    }

    plugin = new CxdecPlugin("GARbro's control block", block);
    Console.WriteLine($"GARbro: mask 0x{root.GetProperty("mask").GetUInt32():X}, offset 0x{root.GetProperty("offset").GetUInt32():X}, " +
        $"prolog {root.GetProperty("prolog")}, odd {root.GetProperty("odd")}, even {root.GetProperty("even")}");
}
else
{
    plugin = CxdecPlugin.Find(game) ?? throw new InvalidOperationException("No plugin with a cxdec control block in the game folder.");
}

Console.WriteLine($"Control block: {plugin.Path}");
var engine = new KiriKiriEngine();
CxdecSearchResult result = await CxdecKeySearch.FindAsync(plugin, engine.FindArchives(game, null), CancellationToken.None);
if (result.Cipher is not { } cipher)
{
    Console.WriteLine($"vnt:    no keys ({result.Elapsed.TotalSeconds:N0} s)");
    return;
}

CxdecScheme s = cipher.Scheme;
Console.WriteLine($"vnt:    mask 0x{s.Mask:X}, offset 0x{s.Offset:X}, prolog [{string.Join(",", s.PrologOrder)}], " +
    $"odd [{string.Join(",", s.OddBranchOrder)}], even [{string.Join(",", s.EvenBranchOrder)}] in {result.Elapsed.TotalSeconds:N0} s, " +
    $"checked on {result.CheckedFiles} files");
foreach (string archive in engine.FindArchives(game, null))
{
    using Xp3Reader reader = Xp3Reader.Open(archive, cipher);
    int ok = 0, bad = 0;
    foreach (Xp3Entry entry in reader.Xp3Entries.Where(e => e.Checksum != 0 && !e.Path.StartsWith("$$$", StringComparison.Ordinal)))
    {
        try
        {
            await reader.ExtractAsync(entry, Stream.Null, CancellationToken.None);
            ok++;
        }
        catch (Vnt.Core.VntException)
        {
            bad++;
        }
    }

    Console.WriteLine($"{Path.GetFileName(archive)}: {ok:N0} decrypt to their checksums, {bad:N0} don't");
}
