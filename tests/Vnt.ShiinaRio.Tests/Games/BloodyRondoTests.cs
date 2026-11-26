using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.ShiinaRio.Warc;
using Vnt.Testing;

namespace Vnt.ShiinaRio.Tests;

/// <summary>
/// Checks against BLOODY RONDO (dev-docs/games/bloody-rondo.md), the first Shiina Rio test game, in its registered
/// install. Its folder comes from the game map (tests/games.json); the tests are skipped when it isn't on this PC.
/// Nothing in the game folder is changed. The counts come from the independent Python probes
/// (.claude/skills/new-game-bringup/scripts/warc_index.py and rio_txt_survey.py).
/// </summary>
[TestClass]
public sealed class BloodyRondoTests
{
    /// <summary>
    /// SHA-256 over the 88 scripts of BR_T.WAR as the research probe decrypted them on its own: for each, by
    /// upper-case name, the name then the contents.
    /// </summary>
    private const string ProbeDigest = "0fd03f16be208f9ac889a96c0c7443d5f28449a654dfac8c7a01dfb820cce722";

    private static string GameOrSkip() => TestGames.FolderOrSkip("bloody-rondo");

    /// <summary>
    /// The system pictures (456 frames in s25_survey.py, none incremental) share rows between frames, but rows that
    /// aren't incremental read the same whoever uses them: replacing one frame writes only that one again.
    /// </summary>
    [TestMethod]
    public async Task ReplacingAFrameOfTheSystemPictures_RewritesOnlyThatFrame()
    {
        S25.S25Image system = await InterfacePictures.OpenAsync(GameOrSkip(), "BR_D.WAR", "SYSTEM.S25");
        Assert.AreEqual(456, system.Pictures.Count);

        Assert.AreEqual(0, InterfacePictures.AssertReplacing(system, "0010").Count);
    }

    private static readonly GameProfile Profile = new(new System.Text.Json.Nodes.JsonObject());

    /// <summary>The story scripts of BR_T.WAR (88 .TXT files), by name, decrypted with the keys from BR.EXE.</summary>
    private static async Task<SortedDictionary<string, byte[]>> ReadScriptsAsync(string game)
    {
        var scripts = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        using var reader = (WarcReader)new ShiinaRioEngine().Archive!.Open(Vnt.Core.Pipeline.Installer.FindOriginal(game, "BR_T.WAR"));
        foreach (WarcEntry entry in reader.WarcEntries.Where(e => ShiinaRioEngine.IsStoryScript(e.Path)))
        {
            using var output = new MemoryStream();
            await reader.ExtractAsync(entry, output, CancellationToken.None);
            scripts[entry.Path.ToUpperInvariant()] = output.ToArray();
        }

        return scripts;
    }

    /// <summary>
    /// WINTBL.BIN, in BR_T.WAR, lists the speakers each of 44 standing pictures shows, as a probe of the file lists them:
    /// 84 names, 19 different, each a speaker of the scripts' <c>【】</c> lines. A translated name replaces every one of
    /// its copies.
    /// </summary>
    [TestMethod]
    public async Task TheStandingPictureTable_ListsTheScriptsSpeakers_AndTakesTranslatedNames()
    {
        string game = GameOrSkip();
        using var reader = (WarcReader)new ShiinaRioEngine().Archive!.Open(Vnt.Core.Pipeline.Installer.FindOriginal(game, "BR_T.WAR"));
        using var output = new MemoryStream();
        await reader.ExtractAsync(reader.WarcEntries.Single(e => e.Path == "WINTBL.BIN"), output, CancellationToken.None);
        byte[] table = output.ToArray();
        var txt = new Txt.RioTxtScriptFormat();
        HashSet<string?> named = [.. (await ReadScriptsAsync(game)).SelectMany(s => txt.Extract(s.Key, s.Value, Profile)).Select(u => u.Speaker)];

        string[] speakers = [.. Txt.RioNameTableFormat.Fields("WINTBL.BIN", table)?.Select(f => f.Name) ?? throw new AssertFailedException("The table isn't read.")];

        Assert.AreEqual(45 * 404, table.Length, "44 pictures and the empty record.");
        Assert.AreEqual(84, speakers.Length);
        Assert.AreEqual(19, speakers.Distinct().Count());
        Assert.AreEqual(4, speakers.Count(s => s == "ルナ"), "ru_01p.s25 to ru_04p.s25.");
        Assert.IsTrue(speakers.All(named.Contains), "Every name in the table speaks.");

        byte[] patched = new Txt.RioNameTableFormat().Inject(
            "WINTBL.BIN", table, new PatchContent(new Dictionary<string, string>(), new Dictionary<string, string> { ["ルナ"] = "Luna" }), Profile);
        string[] after = [.. Txt.RioNameTableFormat.Fields("WINTBL.BIN", patched)!.Select(f => f.Name)];

        CollectionAssert.AreEqual(speakers.Select(s => s == "ルナ" ? "Luna" : s).ToArray(), after);
    }

    [TestMethod]
    public async Task Scripts_GiveTheProbesCounts()
    {
        SortedDictionary<string, byte[]> scripts = await ReadScriptsAsync(GameOrSkip());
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
    public async Task EveryScript_RoundTrips_AndTakesATranslationForEveryMessage()
    {
        SortedDictionary<string, byte[]> scripts = await ReadScriptsAsync(GameOrSkip());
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
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (WarcEntry entry in reader.WarcEntries.Where(e => e.Path.EndsWith(".TXT", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.Path.ToUpperInvariant(), StringComparer.Ordinal))
        {
            using var output = new MemoryStream();
            await reader.ExtractAsync(entry, output, CancellationToken.None);
            hash.AppendData(System.Text.Encoding.ASCII.GetBytes(entry.Path.ToUpperInvariant()));
            hash.AppendData(output.ToArray());
            decrypted += entry.Row.IsEncrypted ? 1 : 0;
        }

        Assert.AreEqual(80, decrypted);
        Assert.AreEqual(ProbeDigest, Convert.ToHexStringLower(hash.GetHashAndReset()), "The 88 scripts, as the probe decrypted them.");
    }

    /// <summary>The scripts written to a folder, as another tool would extract them, pass the check of the index.</summary>
    [TestMethod]
    public async Task ExtractedScripts_MatchTheIndex()
    {
        string game = GameOrSkip();
        using var temp = new TempDirectory();
        string extracted = temp.CreateDirectory("extracted");
        foreach ((string name, byte[] contents) in await ReadScriptsAsync(game))
        {
            File.WriteAllBytes(Path.Combine(extracted, name), contents);
        }

        PatchEncryptionResult? result = await new ShiinaRioEngine().LearnPatchEncryptionAsync(
            game, null, extracted, temp.CreateDirectory("project"), CancellationToken.None);

        Assert.IsTrue(result!.Ready, result.Message);
        StringAssert.StartsWith(result.Message, "The 88 extracted scripts match the game's archive index");
    }

    [TestMethod]
    public async Task RebuiltScriptArchive_KeepsEveryOtherEntry_AndReadsBackTheNewScripts()
    {
        string game = GameOrSkip();
        SortedDictionary<string, byte[]> scripts = await ReadScriptsAsync(game);
        using var temp = new TempDirectory();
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
    /// research probe (scn_choices.py), and the 4 interface texts of START.SCN, counted by scn_ui_survey.py. A
    /// translated menu is appended and its one reference repointed; this layout showed in the game
    /// (dev-docs/games/bloody-rondo.md).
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

        Dictionary<string, int> counts = scripts.ToDictionary(
            s => s.Key, s => format.Extract(s.Key, s.Value, Profile).Count(u => u.Kind == Vnt.Core.Models.TextKind.Choice));
        Dictionary<string, int> texts = scripts.ToDictionary(
            s => s.Key, s => format.Extract(s.Key, s.Value, Profile).Count(u => u.Kind == Vnt.Core.Models.TextKind.System));
        IReadOnlyList<Vnt.Core.Models.TextUnit> units = format.Extract("SRC_MAIN.SCN", scripts["SRC_MAIN.SCN"], Profile);

        Assert.AreEqual(32, counts["SRC_MAIN.SCN"]);
        Assert.AreEqual(0, counts.Where(c => c.Key != "SRC_MAIN.SCN").Sum(c => c.Value));
        Assert.AreEqual(4, texts["START.SCN"]);
        Assert.AreEqual(4, texts.Values.Sum());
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
