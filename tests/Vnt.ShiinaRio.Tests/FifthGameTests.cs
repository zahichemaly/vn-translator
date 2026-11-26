using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.ShiinaRio.Warc;

namespace Vnt.ShiinaRio.Tests;

/// <summary>
/// Checks against the fifth test game (dev-docs/TEST-GAME5.md), a Shiina Rio game. They run only when VNT_TEST_GAME5
/// points to its folder; nothing in the game folder is changed. The counts come from the independent Python probe
/// (.claude/skills/new-game-bringup/scripts/warc_index.py).
/// </summary>
[TestClass]
public sealed class FifthGameTests
{
    private static string GameOrSkip()
    {
        string? game = Environment.GetEnvironmentVariable("VNT_TEST_GAME5");
        if (string.IsNullOrEmpty(game))
        {
            Assert.Inconclusive("Set VNT_TEST_GAME5 to the fifth test game's folder to run this test.");
            return "";
        }

        return game;
    }

    private static readonly GameProfile Profile = new(new System.Text.Json.Nodes.JsonObject());

    /// <summary>The story scripts extracted from BR_T.WAR (88 .TXT files) in the game's data folder.</summary>
    private static Dictionary<string, byte[]> ScriptsOrSkip(string game)
    {
        string data = Path.Combine(game, "data");
        if (!Directory.Exists(data))
        {
            Assert.Inconclusive($"Extract BR_T.WAR's scripts (with GARbro) into {data} to run this test.");
        }

        return Directory.EnumerateFiles(data, "*.TXT").ToDictionary(p => Path.GetFileName(p), File.ReadAllBytes);
    }

    [TestMethod]
    public void Scripts_GiveTheProbesCounts()
    {
        Dictionary<string, byte[]> scripts = ScriptsOrSkip(GameOrSkip());
        var format = new Txt.RioTxtScriptFormat();

        List<IReadOnlyList<Vnt.Core.Models.TextUnit>> units = scripts.Select(s => format.Extract(s.Key, s.Value, Profile)).ToList();

        Assert.AreEqual(88, scripts.Count);
        Assert.AreEqual(80, units.Count(u => u.Count > 0), "The route files (OP001A.TXT, …) hold only blank lines or a few.");
        Assert.AreEqual(32709, units.Sum(u => u.Count));
        Assert.AreEqual(20682, units.Sum(u => u.Count(t => t.Speaker is not null)));
        Assert.AreEqual(145, units.SelectMany(u => u).Select(t => t.Speaker).OfType<string>().Distinct().Count());
        Assert.AreEqual(0, units.SelectMany(u => u).Count(t => t.Source.Contains("_t!", StringComparison.Ordinal)), "Every ruby is shown as [よみ]字.");
    }

    [TestMethod]
    public void EveryScript_RoundTrips_AndTakesATranslationForEveryMessage()
    {
        Dictionary<string, byte[]> scripts = ScriptsOrSkip(GameOrSkip());
        var format = new Txt.RioTxtScriptFormat();
        foreach ((string path, byte[] data) in scripts)
        {
            IReadOnlyList<Vnt.Core.Models.TextUnit> units = format.Extract(path, data, Profile);
            CollectionAssert.AreEqual(data, format.Inject(path, data, new PatchContent(new Dictionary<string, string>(), PatchContent.NoNames), Profile), path);

            var translations = units.ToDictionary(u => u.Id, u => $"Line {u.Id}\nsecond row");
            var names = units.Select(u => u.Speaker).OfType<string>().Distinct().ToDictionary(n => n, n => $"Name {n.Length}");
            byte[] patched = format.Inject(path, data, new PatchContent(translations, names), Profile);
            IReadOnlyList<Vnt.Core.Models.TextUnit> again = format.Extract(path, patched, Profile);

            CollectionAssert.AreEqual(units.Select(u => u.Id).ToArray(), again.Select(u => u.Id).ToArray(), path);
            Assert.IsTrue(again.All(u => u.Source == $"Line {u.Id}\nsecond row"), path);
            Assert.IsTrue(again.Zip(units).All(p => p.First.Speaker == (p.Second.Speaker is { } n ? names[n] : null)), path);
        }
    }

    [TestMethod]
    public async Task KeysFromBrExe_DecryptEveryScript()
    {
        string game = GameOrSkip();
        Dictionary<string, byte[]> scripts = ScriptsOrSkip(game);
        var engine = new ShiinaRioEngine();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        using var reader = (WarcReader)engine.Archive!.Open(Vnt.Core.Pipeline.Installer.FindOriginal(game, "BR_T.WAR"));
        TimeSpan search = watch.Elapsed;

        WarcScheme scheme = reader.Scheme ?? throw new AssertFailedException("No keys found in the game's executable.");
        Assert.AreEqual("BR.EXE", scheme.Executable, ignoreCase: true);
        Assert.AreEqual(2480, scheme.Version);
        Assert.AreEqual(33438, scheme.Image.Length, "The image runs 68 bytes past the JPEG's end marker.");
        CollectionAssert.AreEqual(new uint[] { 0xFBFBF8F6, 0xFBE6EDF0, 0x00FBF0FA, 0, 0 }, scheme.Helper);
        Assert.AreEqual(WarcScheme.RegionBytes, scheme.Region.Length);
        Assert.AreEqual("Bloody Rondo", scheme.Known?.Title, "Found in vnt's list by its helper numbers.");
        Assert.IsTrue(search < TimeSpan.FromSeconds(10), $"The key search took {search}.");

        int decrypted = 0;
        foreach (WarcEntry entry in reader.WarcEntries.Where(e => e.Path.EndsWith(".TXT", StringComparison.OrdinalIgnoreCase)))
        {
            using var output = new MemoryStream();
            await reader.ExtractAsync(entry, output, CancellationToken.None);
            CollectionAssert.AreEqual(scripts[entry.Path], output.ToArray(), entry.Path);
            decrypted += entry.Row.IsEncrypted ? 1 : 0;
        }

        Assert.AreEqual(80, decrypted);
    }

    [TestMethod]
    public async Task ExtractedScripts_MatchTheIndex()
    {
        string game = GameOrSkip();
        ScriptsOrSkip(game);

        PatchEncryptionResult? result = await new ShiinaRioEngine().LearnPatchEncryptionAsync(
            game, null, Path.Combine(game, "data"), game, CancellationToken.None);

        Assert.IsTrue(result!.Ready, result.Message);
        StringAssert.StartsWith(result.Message, "The 88 extracted scripts match the game's archive index");
    }

    [TestMethod]
    public async Task RebuiltScriptArchive_KeepsEveryOtherEntry_AndReadsBackTheNewScripts()
    {
        string game = GameOrSkip();
        Dictionary<string, byte[]> scripts = ScriptsOrSkip(game);
        using var temp = new Vnt.Testing.TempDirectory();
        string changed = temp.Combine("OP001.TXT");
        File.WriteAllBytes(changed, [.. scripts["OP001.TXT"], .. "\r\n;vnt"u8]);
        string same = temp.Combine("AR001.TXT");
        File.WriteAllBytes(same, scripts["AR001.TXT"]);
        string originalPath = Vnt.Core.Pipeline.Installer.FindOriginal(game, "BR_T.WAR");
        string patch = temp.Combine("BR_T.WAR");

        await new WarcArchiveFormat().BuildAsync(
            patch, [new PackFile("OP001.TXT", changed), new PackFile("AR001.TXT", same)], originalPath, temp.Root, CancellationToken.None);

        using WarcReader original = WarcReader.Open(originalPath);
        using WarcReader rebuilt = WarcReader.Open(patch);
        Assert.AreEqual(103, rebuilt.Index.Rows.Count);
        var replaced = new Dictionary<string, string> { ["OP001.TXT"] = changed, ["AR001.TXT"] = same };
        for (int i = 0; i < original.Index.Rows.Count; i++)
        {
            WarcRow row = original.Index.Rows[i];
            if (!row.IsLeftover && replaced.TryGetValue(row.Name, out string? source))
            {
                using var output = new MemoryStream();
                await rebuilt.ExtractAsync(rebuilt.WarcEntries.Single(e => e.Path == row.Name), output, CancellationToken.None);
                CollectionAssert.AreEqual(File.ReadAllBytes(source), output.ToArray(), row.Name);
                Assert.AreEqual(0x3u, rebuilt.Index.Rows[i].Flags);
            }
            else
            {
                await WarcTests.AssertSameEntryAsync(original, rebuilt, i);
            }
        }
    }

    [TestMethod]
    public void EveryIndex_Reads_WithTheProbesCounts()
    {
        string game = GameOrSkip();
        var expected = new Dictionary<string, (int Rows, int Files, int Encrypted)>
        {
            ["BR_D.WAR"] = (75, 51, 51),
            ["BR_E1.WAR"] = (760, 750, 750),
            ["BR_E2.WAR"] = (571, 561, 561),
            ["BR_G.WAR"] = (345, 314, 314),
            ["BR_M.WAR"] = (557, 537, 537),
            ["BR_S.WAR"] = (6, 6, 6),
            ["BR_T.WAR"] = (103, 92, 84),
            ["BR_U1.WAR"] = (120, 98, 98),
            ["BR_V1.WAR"] = (6617, 6607, 6607),
            ["BR_V2.WAR"] = (6960, 6950, 6950),
        };

        IReadOnlyList<string> archives = new ShiinaRioEngine().FindArchives(game, null);

        CollectionAssert.AreEquivalent(expected.Keys.ToArray(), archives.Select(ShiinaRioEngine.ArchiveName).ToArray());
        foreach (string path in archives)
        {
            using WarcReader reader = WarcReader.Open(path);
            (int rows, int files, int encrypted) = expected[ShiinaRioEngine.ArchiveName(path)];
            Assert.AreEqual(new WarcIndexLayout(0x20, 16384), reader.Index.Layout, path);
            Assert.AreEqual(rows, reader.Index.Rows.Count, path);
            Assert.AreEqual(files, reader.WarcEntries.Count, path);
            Assert.AreEqual(encrypted, reader.WarcEntries.Count(e => e.Row.IsEncrypted), path);
        }
    }

    [TestMethod]
    public async Task WithoutTheKeys_UnencryptedScriptsExtract_AndEncryptedOnesPointToGarbro()
    {
        string game = GameOrSkip();
        using WarcReader reader = WarcReader.Open(Path.Combine(game, "BR_T.WAR"));
        var sizes = new Dictionary<string, int>();
        foreach (WarcEntry entry in reader.WarcEntries.Where(e => !e.Row.IsEncrypted))
        {
            using var output = new MemoryStream();
            await reader.ExtractAsync(entry, output, CancellationToken.None);
            sizes[entry.Path] = (int)output.Length;
        }

        CollectionAssert.AreEquivalent(
            new[] { "OP001B.TXT", "OP003B.TXT", "OP006A.TXT", "OP007A.TXT", "OP007B.TXT", "OP008A.TXT", "OP008B.TXT", "OP009A.TXT" },
            sizes.Keys.ToArray());
        Assert.AreEqual(4 * 5 + 6 * 3, sizes.Values.Sum());

        WarcEntry encrypted = reader.WarcEntries.Single(e => e.Path == "OP001.TXT");
        VntException error = await Assert.ThrowsExactlyAsync<VntException>(
            () => reader.ExtractAsync(encrypted, Stream.Null, CancellationToken.None));
        StringAssert.Contains(error.Message, "GARbro");
    }

    /// <summary>
    /// The choices (8.5): 16 menus of 2 options in SRC_MAIN.SCN and none in the other system scripts, counted by the
    /// research probe (scn_choices.py). A translated menu is appended and its one reference repointed; this layout
    /// showed in the game (dev-docs/TEST-GAME5.md).
    /// </summary>
    [TestMethod]
    public async Task ChoiceMenus_AreInSrcMain_AndATranslatedOneIsAppended()
    {
        string game = GameOrSkip();
        var engine = new ShiinaRioEngine();
        var format = new Vnt.ShiinaRio.Scn.RioScnScriptFormat();
        using var reader = (WarcReader)engine.Archive!.Open(Vnt.Core.Pipeline.Installer.FindOriginal(game, "BR_S.WAR"));
        var scripts = new Dictionary<string, byte[]>();
        foreach (WarcEntry entry in reader.WarcEntries)
        {
            using var output = new MemoryStream();
            await reader.ExtractAsync(entry, output, CancellationToken.None);
            scripts[entry.Path] = output.ToArray();
        }

        Dictionary<string, int> counts = scripts.ToDictionary(s => s.Key, s => format.Extract(s.Key, s.Value, Profile).Count);
        IReadOnlyList<Vnt.Core.Models.TextUnit> units = format.Extract("SRC_MAIN.SCN", scripts["SRC_MAIN.SCN"], Profile);

        Assert.AreEqual(32, counts["SRC_MAIN.SCN"]);
        Assert.AreEqual(0, counts.Where(c => c.Key != "SRC_MAIN.SCN").Sum(c => c.Value));
        Assert.AreEqual(16, units.Select(u => u.Context!.Label).Distinct().Count());
        CollectionAssert.AreEqual(new[] { "実は彼女なんだ", "ただの従妹だ" }, units.Take(2).Select(u => u.Source).ToArray());

        byte[] original = scripts["SRC_MAIN.SCN"];
        var translations = new Dictionary<string, string>
        {
            ["SRC_MAIN.SCN#m01.1"] = "She's actually my girlfriend",
            ["SRC_MAIN.SCN#m01.2"] = "She's just my cousin",
        };
        byte[] patched = format.Inject("SRC_MAIN.SCN", original, new PatchContent(translations, PatchContent.NoNames), Profile);

        const int reference = 0x354; // the one "84 <block>" pointing at the first menu, from the probe
        Assert.AreEqual(0x32E, BitConverter.ToInt32(original, reference + 1));
        Assert.AreEqual(original.Length, BitConverter.ToInt32(patched, reference + 1));
        byte[] block = [2, .. RioText.ShiftJis.GetBytes("She's actually my girlfriend"), 0, .. RioText.ShiftJis.GetBytes("She's just my cousin"), 0];
        CollectionAssert.AreEqual(block, patched[original.Length..]);
        CollectionAssert.AreEqual(
            units.Skip(2).Select(u => u.Source).ToArray(),
            format.Extract("SRC_MAIN.SCN", patched, Profile).Select(u => u.Source).ToArray(),
            "The other menus stay as they were; nothing points at the old first block any more.");
    }

    [TestMethod]
    public async Task Detect_AndInspect_DescribeTheGame()
    {
        string game = GameOrSkip();
        var engine = new ShiinaRioEngine();

        InspectionReport report = await engine.InspectAsync(game, null, CancellationToken.None);

        Assert.AreEqual(1.0, engine.Detect(game));
        Assert.AreEqual("BR_T.WAR", engine.ChoosePatchFileName(game));
        Assert.AreEqual("Shiina Rio 2.48 (from RIO.INI)", report.Engine);
        InspectionSection scripts = report.Sections.Single(s => s.Title == "Scripts");
        Assert.AreEqual("88 in BR_T.WAR (80 encrypted)", scripts.Rows.Single(r => r.Label == ".TXT story scripts").Value);
        Assert.AreEqual("6 in BR_S.WAR (6 encrypted)", scripts.Rows.Single(r => r.Label == ".SCN system scripts").Value);
        Assert.AreEqual("found in BR.EXE", scripts.Rows.Single(r => r.Label == "Keys").Value);
        Assert.IsFalse(report.Findings.Any(f => f.Contains("GARbro", StringComparison.Ordinal)), string.Join("\n", report.Findings));
        Assert.AreEqual(
            "WARC 1.7, 92 files (84 encrypted), 11 leftover rows: 88 .txt, 4 .bin",
            report.Sections.Single(s => s.Title == "Archives").Rows.Single(r => r.Label == "BR_T.WAR").Value);
    }
}
