using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Text;
using Vnt.KiriKiri.Psb;
using Vnt.KiriKiri.Scn;
using Vnt.KiriKiri.Xp3;
using Vnt.Testing;

namespace Vnt.KiriKiri.Tests;

/// <summary>
/// Checks against Nikuniku (dev-docs/games/nikuniku.md), whose archives are encrypted with cxdec and whose plugin hides
/// its control block. Its folder comes from the game map (tests/games.json); the tests are skipped when it isn't on
/// this PC. They read the archives decrypted with the keys in GARbro's database, each file checked against its
/// Adler-32. Nothing in the game folder is changed.
/// </summary>
[TestClass]
public sealed class NikunikuTests
{
    private static readonly GameProfile Profile = new(new System.Text.Json.Nodes.JsonObject());

    private static string GameOrSkip() => TestGames.FolderOrSkip("nikuniku");

    /// <summary>The game's keys, from GARbro's database, which has the control block its plugin hides.</summary>
    private static CxdecCipher Keys(string game)
    {
        CxdecKnownBlock known = CxdecKnownBlocks.All.Single(k => k.Games.Any(g => g.Title == "Shiniyuku Kimi, Yakata ni Mebuku Zouo"));
        return new CxdecCipher(known.Scheme, known.ControlBlock, CxdecPlugin.Find(game));
    }

    /// <summary>data.xp3's files with the extension, decrypted and checked against their Adler-32.</summary>
    private static async Task<Dictionary<string, byte[]>> DecryptedFilesAsync(string game, string extension)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        using Xp3Reader reader = Xp3Reader.Open(Path.Combine(game, "data.xp3"), Keys(game));
        foreach (Xp3Entry entry in reader.Xp3Entries.Where(e => e.Path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
        {
            using var buffer = new MemoryStream();
            await reader.ExtractAsync(entry, buffer, CancellationToken.None);
            files[entry.Path] = buffer.ToArray();
        }

        return files;
    }

    /// <summary>
    /// A folder of data.xp3's files with these extensions, decrypted and laid out by their archive paths: what another
    /// tool would have extracted for <c>--from-folder</c>.
    /// </summary>
    internal static async Task ExtractAsync(string game, string folder, params string[] extensions)
    {
        using Xp3Reader reader = Xp3Reader.Open(Path.Combine(game, "data.xp3"), Keys(game));
        foreach (Xp3Entry entry in reader.Xp3Entries.Where(e => extensions.Contains(Path.GetExtension(e.Path), StringComparer.OrdinalIgnoreCase)))
        {
            string file = Path.Combine(folder, entry.Path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await using FileStream output = File.Create(file);
            await reader.ExtractAsync(entry, output, CancellationToken.None);
        }
    }

    [TestMethod]
    public async Task Inspect_SeesTheEncryption()
    {
        string game = GameOrSkip();

        InspectionReport report = await new KiriKiriEngine().InspectAsync(game, null, CancellationToken.None);
        string findings = string.Join("\n", report.Findings);

        StringAssert.Contains(findings, $"73 of 73 sampled files failed their checksums: the archives are encrypted with cxdec, by {Path.Combine("plugin", "bug02_yakata.tpm")}");
        StringAssert.Contains(findings, "use 'vnt unpack --from-folder'");
        StringAssert.Contains(findings, "72 compiled .scn scenarios");
        StringAssert.Contains(findings, "Our patch will be named patch.xp3.");
    }

    /// <summary>
    /// Nikuniku's cxdec is GARbro's usual one, but the 4 KB after the plugin's " Encryption control block" warning isn't
    /// its control block: the plugin keeps the real one encrypted and builds it while the game runs, and GARbro's
    /// database has a copy. With the plugin's block no order fits, so vnt's key search gives up rather than return wrong
    /// keys. With GARbro's block, the same search finds GARbro's settings (dev-docs/games/nikuniku.md).
    /// </summary>
    [TestMethod]
    public async Task KeySearch_GivesUp_WithTheBlockAfterThePluginsWarning()
    {
        string game = GameOrSkip();
        CxdecPlugin plugin = CxdecPlugin.Find(game)!;

        CxdecSearchResult result = await CxdecKeySearch.FindAsync(plugin, new KiriKiriEngine().FindArchives(game, null), CancellationToken.None);

        Assert.AreEqual(Path.Combine("plugin", "bug02_yakata.tpm"), plugin.Path);
        Assert.IsNull(result.Cipher);
    }

    /// <summary>
    /// What <c>vnt unpack</c> does: the keys come from GARbro's database, which has the block the plugin hides, and
    /// every file of the five archives decrypts to its checksum (10,452 files).
    /// </summary>
    [TestMethod]
    public async Task Keys_ComeFromGARbrosDatabase_AndDecryptEveryFile()
    {
        string game = GameOrSkip();
        using var temp = new TempDirectory();
        var engine = new KiriKiriEngine();

        StringAssert.Contains(await engine.FindArchiveKeysAsync(game, null, temp.Root, CancellationToken.None),
            "Found the keys in GARbro's database (Shiniyuku Kimi, Yakata ni Mebuku Zouo)");
        CxdecCipher cipher = CxdecCipher.ForGame(game, temp.Root)!;
        Assert.AreEqual(Path.Combine("plugin", "bug02_yakata.tpm"), cipher.Plugin?.Path, "The plugin's own block ties the keys to the game.");

        var counts = new List<string>();
        foreach (string archive in engine.FindArchives(game, null))
        {
            using Xp3Reader reader = Xp3Reader.Open(archive, cipher);
            List<Xp3Entry> files = [.. reader.Xp3Entries.Where(e => e.Checksum != 0 && !e.Path.StartsWith("$$$", StringComparison.Ordinal))];
            foreach (Xp3Entry entry in files)
            {
                await reader.ExtractAsync(entry, Stream.Null, CancellationToken.None);
            }

            counts.Add($"{Path.GetFileName(archive)} {files.Count}");
        }

        CollectionAssert.AreEqual(
            new[] { "data.xp3 1695", "evimage.xp3 612", "fgimage.xp3 1812", "video.xp3 1", "voice.xp3 6332" }, counts.ToArray());
    }

    [TestMethod]
    public async Task ArchiveContents_DontPassTheirChecksums()
    {
        string game = GameOrSkip();
        using Xp3Reader reader = Xp3Reader.Open(Path.Combine(game, "data.xp3"));
        Xp3Entry scenario = reader.Xp3Entries.First(e => e.Path == "scn/s101.txt.scn");

        await Assert.ThrowsExactlyAsync<VntException>(() => reader.ExtractAsync(scenario, Stream.Null, CancellationToken.None));
    }

    [TestMethod]
    public async Task EveryScnFile_SurvivesARoundTrip()
    {
        string game = GameOrSkip();
        Dictionary<string, byte[]> scenarios = await DecryptedFilesAsync(game, ".scn");

        Assert.AreEqual(72, scenarios.Count, "data.xp3's 72 .scn files, each checked against its Adler-32.");
        foreach ((string name, byte[] data) in scenarios)
        {
            PsbDocument document = PsbDocument.Load(data);
            PsbDocument again = PsbDocument.Load(document.Save());
            Assert.IsTrue(PsbValue.StructuralEquals(document.File.Root, again.File.Root), name);
        }
    }

    [TestMethod]
    public async Task Scenarios_HoldTheExpectedLines()
    {
        string game = GameOrSkip();
        var format = new ScnScriptFormat();
        var units = new List<TextUnit>();
        int scripts = 0;
        foreach ((string name, byte[] data) in await DecryptedFilesAsync(game, ".scn"))
        {
            IReadOnlyList<TextUnit> extracted = format.Extract(name, data, Profile);
            units.AddRange(extracted);
            scripts += extracted.Count > 0 ? 1 : 0;
        }

        Assert.AreEqual(69, scripts, "charvoice, classlist and scenelist are tables without scenes.");
        Assert.AreEqual(17_394, units.Count(u => u.Kind == TextKind.Dialogue));
        Assert.AreEqual(23, units.Count(u => u.Kind == TextKind.Choice));
        Assert.AreEqual(units.Count, units.Select(u => u.Id).Distinct().Count(), "IDs are unique.");
        Assert.AreEqual(6_457, units.Sum(u => u.Source.Count(c => c == '\n')), "The \\n escapes show as line breaks.");
        Assert.IsFalse(units.Any(u => u.Source.Contains(@"{\n}", StringComparison.Ordinal)), "No line break is a placeholder.");
        Assert.AreEqual(472, units.Sum(u => Placeholders.Find(u.Source).Count(p => p == "{%p-1;}")), "Negative pitch codes are placeholders.");
        Assert.IsFalse(units.Any(u => ScnText.FindCodes(ScnText.WithoutPlaceholders(u.Source)).Any()), "No code is left outside a placeholder.");
    }

    [TestMethod]
    public async Task TranslatingLines_ChangesNothingElse()
    {
        string game = GameOrSkip();
        const string path = "scn/s101.txt.scn";
        byte[] original = (await DecryptedFilesAsync(game, ".scn"))[path];
        var format = new ScnScriptFormat();
        IReadOnlyList<TextUnit> units = format.Extract(path, original, Profile);
        TextUnit escaped = units.First(u => u.Source.Contains('\n', StringComparison.Ordinal));
        var english = new Dictionary<string, string> { [escaped.Id] = "First line,\nsecond line." };

        byte[] patched = format.Inject(path, original, new PatchContent(english, PatchContent.NoNames), Profile);
        IReadOnlyList<TextUnit> after = format.Extract(path, patched, Profile);

        for (int i = 0; i < units.Count; i++)
        {
            Assert.AreEqual(units[i].Id == escaped.Id ? "First line,\nsecond line." : units[i].Source, after[i].Source, units[i].Id);
        }

        // Putting every line's Japanese back into the original file (repack always starts from it) changes nothing.
        byte[] untouched = format.Inject(
            path, original, new PatchContent(units.ToDictionary(u => u.Id, u => u.Source), PatchContent.NoNames), Profile);
        Assert.IsTrue(PsbValue.StructuralEquals(PsbReader.Read(original).Root, PsbReader.Read(untouched).Root));
    }

    /// <summary>
    /// The route for games vnt can't decrypt, on files decrypted here as another tool would extract them: the patch key
    /// comes from the largest extracted original.
    /// </summary>
    [TestMethod]
    public async Task PatchKey_ComesFromTheLargestExtractedOriginal()
    {
        string game = GameOrSkip();
        using var temp = new TempDirectory();
        await ExtractAsync(game, temp.Combine("extracted"), ".scn", ".otf", ".ttf");

        PatchEncryptionResult? learned = await new KiriKiriEngine().LearnPatchEncryptionAsync(
            game, null, temp.Combine("extracted"), temp.Combine("project"), CancellationToken.None);

        Assert.IsNotNull(learned);
        Assert.IsTrue(learned.Ready, learned.Message);
        Xp3PatchKey key = Xp3PatchKey.Load(temp.Combine("project"))!;
        Assert.AreEqual("sysscn/SourceHanSansJP-Heavy.otf", key.Donor);
        Assert.AreEqual(0xE4774874u, key.Hash);
        Assert.AreEqual(4_802_668, key.KeyStream.Length);
        Assert.AreEqual(1, key.KeyStream.Skip(65_536).Distinct().Count(), "cxdec: past 64 KiB, one constant byte.");
    }

    [TestMethod]
    public async Task WrapDefaults_ComeFromConfigTjs_OnceTheKeysAreKnown()
    {
        string game = GameOrSkip();
        using var temp = new TempDirectory();
        var engine = new KiriKiriEngine();

        Assert.IsNull(await engine.SuggestWrapAsync(game, temp.Root, null, CancellationToken.None), "The archives are encrypted.");
        await Keys(game).SaveAsync(temp.Root, CancellationToken.None);
        WrapSettings? wrap = await engine.SuggestWrapAsync(game, temp.Root, null, CancellationToken.None);

        Assert.IsNotNull(wrap);
        Assert.AreEqual(WrapMode.Proportional, wrap.Mode);
        Assert.AreEqual("fonts/SourceHanSansJP-Bold.otf", wrap.Font, "Config.tjs: 源ノ角ゴシックB, registered in sysscn/embfontlist.tjs.");
        Assert.AreEqual(26, wrap.FontSize);
        Assert.AreEqual(700, wrap.Width, "Config.tjs: 768 px window − 2 × 8 px margins − 2 characters of 26 px.");
        Assert.AreEqual(80, wrap.MinScale, "Long lines may shrink to 80%.");
        Assert.IsTrue(wrap.CreateMeasurer(temp.Root, engine.LoadFont).Width('A') > 0, "The OpenType (CFF) font loads.");
    }
}
