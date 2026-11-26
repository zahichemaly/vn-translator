using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.ShiinaRio.Warc;
using Vnt.Testing;

namespace Vnt.ShiinaRio.Tests;

/// <summary>
/// Checks against NUKITASHI (dev-docs/games/nukitashi.md), a Shiina Rio 2.50 game whose extra step is
/// <c>UshimitsuCrypt</c>. Its folder comes from the game map (tests/games.json); the tests are skipped when it isn't on
/// this PC. Nothing in the game folder is changed. The counts come from the independent Python probes
/// (.claude/skills/new-game-bringup/scripts/rio_txt_survey.py, and a scan for the menu instruction).
/// </summary>
[TestClass]
public sealed class NukitashiTests
{
    private static readonly GameProfile Profile = new(new System.Text.Json.Nodes.JsonObject());

    private static string GameOrSkip() => TestGames.FolderOrSkip("nukitashi");

    /// <summary>
    /// The system pictures, through the 2.50 extra steps: 453 frames in s25_survey.py, 3 of them 0×0 and so no picture.
    /// Replacing one frame writes only that one again (none is incremental).
    /// </summary>
    [TestMethod]
    public async Task TheSystemPictures_SkipEmptyFrames_AndTakeAReplacedFrame()
    {
        S25.S25Image system = await InterfacePictures.OpenAsync(GameOrSkip(), "NUKITASHI_D.WAR", "SYS.S25");
        Assert.AreEqual(453, system.Frames.Count);
        Assert.AreEqual(450, system.Pictures.Count);

        Assert.AreEqual(0, InterfacePictures.AssertReplacing(system, system.Pictures[0]).Count);
    }

    /// <summary>The entries of one archive that <paramref name="which"/> picks, decrypted with the game's keys.</summary>
    private static async Task<SortedDictionary<string, byte[]>> ReadAsync(string game, string archive, Func<string, bool> which)
    {
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        using var reader = (WarcReader)new ShiinaRioEngine().Archive!.Open(Installer.FindOriginal(game, archive));
        foreach (WarcEntry entry in reader.WarcEntries.Where(e => which(e.Path)))
        {
            using var output = new MemoryStream();
            await reader.ExtractAsync(entry, output, CancellationToken.None);
            files[entry.Path] = output.ToArray();
        }

        return files;
    }

    private static async Task<SortedDictionary<string, byte[]>> ReadStoryScriptsAsync(string game)
    {
        SortedDictionary<string, byte[]> scripts = await ReadAsync(game, "NUKITASHI_T.WAR", ShiinaRioEngine.IsStoryScript);
        foreach ((string name, byte[] contents) in await ReadAsync(game, "NUKITASHI_D.WAR", ShiinaRioEngine.IsStoryScript))
        {
            scripts.Add(name, contents);
        }

        return scripts;
    }

    /// <summary>
    /// The picture is 46,111 bytes: the small encrypted entries also allow 38,288, and only the larger ones, read with
    /// the extra step undone, rule it out. A wrong length left a quarter of the scripts unreadable.
    /// </summary>
    [TestMethod]
    public async Task KeysFromTheExe_HaveTheWholePicture_AndTheKnownGamesSteps()
    {
        string game = GameOrSkip();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        using var reader = (WarcReader)new ShiinaRioEngine().Archive!.Open(Installer.FindOriginal(game, "NUKITASHI_T.WAR"));
        TimeSpan search = watch.Elapsed;

        WarcScheme scheme = reader.Scheme ?? throw new AssertFailedException("No keys found in the game's executable.");
        Assert.AreEqual("NUKITASHI.EXE", scheme.Executable, ignoreCase: true);
        Assert.AreEqual(2500, scheme.Version);
        Assert.AreEqual(46111, scheme.Image.Length, "The JPEG, its notice, the zero byte and the extra block.");
        CollectionAssert.AreEqual(new uint[] { 0x90B989AF, 0x60BA6AB8, 0x86B9E6B9, 0xF3B999B9, 0xF2B9BCA8 }, scheme.Helper, "GARbro's.");
        Assert.AreEqual("Nukige Mitai na Shima ni Sunderu", scheme.Known?.Title);
        Assert.AreEqual(new WarcExtraStep("UshimitsuCrypt", 0x5EA13181, null, 0xFF, 0x400, 0x200), scheme.Known?.Extra);
        Assert.IsNotNull(scheme.Known?.DecodeTable);
        Assert.IsTrue(search < TimeSpan.FromSeconds(10), $"The key search took {search}.");
    }

    /// <summary>
    /// Every script decrypts to clean Shift-JIS text: a wrong key, extra step or decode table leaves bytes that aren't
    /// (the first 0x100 bytes and 0x200–0x2FF of each script go through the steps after unpacking, which zlib's
    /// checksum doesn't cover).
    /// </summary>
    [TestMethod]
    public async Task EveryScript_DecryptsToCleanText()
    {
        string game = GameOrSkip();

        SortedDictionary<string, byte[]> scripts = await ReadStoryScriptsAsync(game);
        SortedDictionary<string, byte[]> system = await ReadAsync(game, "NUKITASHI_S.WAR", _ => true);

        Assert.AreEqual(134, scripts.Count, "132 in NUKITASHI_T.WAR; DUMMY.TXT and a font's license in NUKITASHI_D.WAR.");
        foreach ((string name, byte[] contents) in scripts)
        {
            string text = RioText.ShiftJis.GetString(contents);
            Assert.IsFalse(text.Any(c => c < ' ' && c is not ('\r' or '\n' or '\t')), name);
        }

        CollectionAssert.AreEquivalent(
            new[] { "EFCLIB.SCN", "LAUNCH.SCN", "PLAUNCH.SCN", "SRC_MAIN.SCN", "START.SCN", "TOPMENU.SCN" }, system.Keys.ToArray());
    }

    [TestMethod]
    public async Task Scripts_GiveTheProbesCounts()
    {
        SortedDictionary<string, byte[]> scripts = await ReadStoryScriptsAsync(GameOrSkip());
        var format = new Txt.RioTxtScriptFormat();

        List<IReadOnlyList<TextUnit>> units = [.. scripts.Select(s => format.Extract(s.Key, s.Value, Profile))];

        Assert.AreEqual(133, units.Count(u => u.Count > 0), "DUMMY.TXT has no text.");
        Assert.AreEqual(49_079, units.Sum(u => u.Count));
        Assert.AreEqual(28_480, units.Sum(u => u.Count(t => t.Speaker is not null)));
        Assert.AreEqual(361, units.SelectMany(u => u).Select(t => t.Speaker).OfType<string>().Distinct().Count());
        Assert.AreEqual(
            5, units.SelectMany(u => u).Count(t => t.Source.Contains("_t!", StringComparison.Ordinal)),
            "Every ruby is shown as [よみ]字, but for 5 the game's scripts write wrong (_t!250,4.4.・・・・/ポイント, " +
            "_t!250,・・/違う, …), which are left as they are.");
    }

    [TestMethod]
    public async Task EveryScript_RoundTrips_AndTakesATranslationForEveryMessage()
    {
        var format = new Txt.RioTxtScriptFormat();
        foreach ((string path, byte[] data) in await ReadStoryScriptsAsync(GameOrSkip()))
        {
            IReadOnlyList<TextUnit> units = format.Extract(path, data, Profile);
            CollectionAssert.AreEqual(data, format.Inject(path, data, new PatchContent(new Dictionary<string, string>(), PatchContent.NoNames), Profile), path);

            // The IDs hold underscores, which start the game's codes, so the lines are numbered instead.
            var translations = units.Select((u, i) => (u.Id, Text: $"Line {i}\nsecond row")).ToDictionary(t => t.Id, t => t.Text);
            byte[] patched = format.Inject(path, data, new PatchContent(translations, PatchContent.NoNames), Profile);
            IReadOnlyList<TextUnit> again = format.Extract(path, patched, Profile);

            CollectionAssert.AreEqual(units.Select(u => u.Id).ToArray(), again.Select(u => u.Id).ToArray(), path);
            Assert.IsTrue(again.All(u => u.Source == translations[u.Id]), path);
        }
    }

    /// <summary>
    /// Two menus in SRC_MAIN.SCN, in the 2.50 layout with a value byte before each option: 3 heroines, then 2 lines.
    /// A translated menu is appended with its value bytes. The other system scripts have no menus.
    /// </summary>
    [TestMethod]
    public async Task ChoiceMenus_UseTheLayoutWithValueBytes()
    {
        string game = GameOrSkip();
        var format = new Scn.RioScnScriptFormat();
        SortedDictionary<string, byte[]> system = await ReadAsync(game, "NUKITASHI_S.WAR", _ => true);
        byte[] original = system["SRC_MAIN.SCN"];

        IReadOnlyList<TextUnit> units = [.. format.Extract("SRC_MAIN.SCN", original, Profile).Where(u => u.Kind == TextKind.Choice)];
        byte[] patched = format.Inject(
            "SRC_MAIN.SCN", original,
            new PatchContent(new Dictionary<string, string> { ["SRC_MAIN.SCN#m01.2"] = "Nanase" }, PatchContent.NoNames),
            Profile);

        Assert.AreEqual(0, system.Where(s => s.Key != "SRC_MAIN.SCN").Sum(s => format.Extract(s.Key, s.Value, Profile).Count(u => u.Kind == TextKind.Choice)));
        Assert.AreEqual(5, units.Count);
        Assert.AreEqual(2, units.Select(u => u.Context!.Label).Distinct().Count());
        CollectionAssert.AreEqual(new[] { "ヒナミ", "奈々瀬", "美岬" }, units.Take(3).Select(u => u.Source).ToArray());
        byte[] block =
        [
            3, 0, .. RioText.ShiftJis.GetBytes("ヒナミ"), 0, 1, .. RioText.ShiftJis.GetBytes("Nanase"), 0, 2, .. RioText.ShiftJis.GetBytes("美岬"), 0,
        ];
        CollectionAssert.AreEqual(block, patched[original.Length..]);
    }

    /// <summary>
    /// A patch for the script archive, as repack builds it: one script changed, the extra step applied in reverse. Read
    /// back through the game's steps, the changed script comes out as written and an untouched encrypted one as the game
    /// ships it.
    /// </summary>
    [TestMethod]
    public async Task APatchForTheScriptArchive_ReadsBackThroughTheGamesSteps()
    {
        string game = GameOrSkip();
        var engine = new ShiinaRioEngine();
        using var temp = new TempDirectory();
        const string entry = "01_C_02.TXT";

        IReadOnlyDictionary<string, string> owners = ((IEngine)engine).AssignPatchArchives(game, [entry, "DUMMY.TXT"]);
        string original = Installer.FindOriginal(game, owners[entry]);
        byte[] changed = System.Text.Encoding.ASCII.GetBytes($"; changed by a test\r\n{new string('x', 3000)}\r\n");
        File.WriteAllBytes(temp.Combine(entry), changed);
        string patchPath = temp.Combine(owners[entry]);
        await engine.Archive!.BuildAsync(patchPath, [new PackFile(entry, temp.Combine(entry))], original, temp.Root, CancellationToken.None);

        using var keys = (WarcReader)engine.Archive!.Open(original);
        using WarcReader patch = WarcReader.Open(patchPath);
        patch.Scheme = keys.Scheme;
        patch.EngineVersion = 2500;
        using var back = new MemoryStream();
        await patch.ExtractAsync(patch.WarcEntries.Single(e => e.Path == entry), back, CancellationToken.None);
        WarcEntry untouched = patch.WarcEntries.First(e => e.Path != entry && e.Row.IsEncrypted && e.Row.StoredSize > 0x1000);
        using var kept = new MemoryStream();
        using var shipped = new MemoryStream();
        await patch.ExtractAsync(untouched, kept, CancellationToken.None);
        await keys.ExtractAsync(keys.WarcEntries.Single(e => e.Path == untouched.Path), shipped, CancellationToken.None);

        Assert.AreEqual("NUKITASHI_T.WAR", owners[entry]);
        Assert.AreEqual("NUKITASHI_D.WAR", owners["DUMMY.TXT"]);
        CollectionAssert.AreEqual(changed, back.ToArray(), entry);
        CollectionAssert.AreEqual(shipped.ToArray(), kept.ToArray(), untouched.Path);
    }

    /// <summary>
    /// FAUTOTBL.BIN, in the archive of the story scripts, maps 14 faces to the speakers they belong to, as a probe of the
    /// file lists them. Each face is a picture the scripts set with <c>$FACE,f\NAME_01F.s25</c>, and each speaker a
    /// name of their <c>【】</c> lines. Translated names replace the speakers, and the faces stay.
    /// </summary>
    [TestMethod]
    public async Task TheFaceTable_MapsTheScriptsFacesToTheirSpeakers_AndTakesTranslatedNames()
    {
        string game = GameOrSkip();
        byte[] table = (await ReadAsync(game, "NUKITASHI_T.WAR", p => p == "FAUTOTBL.BIN"))["FAUTOTBL.BIN"];
        SortedDictionary<string, byte[]> scripts = await ReadStoryScriptsAsync(game);
        var format = new Txt.RioNameTableFormat();
        string[] speakers = ["麻沙音", "文乃", "ヒナミ", "仁浦", "郁子", "淳之介", "光姫", "美岬", "奈々瀬", "蘭", "礼", "防人老人", "手嶋", "桐香"];
        string[] faces = ["ASANE", "FUMINO", "HINAMI", "HITOURA", "IKUKO", "JUN", "KOUKI", "MISAKI", "NANASE", "RAN", "REI", "SAKIMORI", "TESHIMA", "TOUKA"];

        IReadOnlyList<Txt.RioNameTableFormat.NameField> fields = Txt.RioNameTableFormat.Fields("FAUTOTBL.BIN", table)
            ?? throw new AssertFailedException("The table isn't read.");

        Assert.AreEqual(1208, table.Length);
        CollectionAssert.AreEqual(speakers, fields.Select(f => f.Name).ToArray());
        CollectionAssert.AreEqual(faces, faces.Select((_, i) => System.Text.Encoding.ASCII.GetString(table, 8 + (36 * i), faces[i].Length)).ToArray());
        string text = string.Concat(scripts.Values.Select(RioText.ShiftJis.GetString));
        var txt = new Txt.RioTxtScriptFormat();
        HashSet<string?> named = [.. scripts.SelectMany(s => txt.Extract(s.Key, s.Value, Profile)).Select(u => u.Speaker)];
        Assert.IsTrue(faces.All(f => text.Contains($"$FACE,f\\{f}_01F.s25", StringComparison.OrdinalIgnoreCase)), "Every face is set by the scripts.");
        Assert.IsTrue(speakers.All(named.Contains), "Every speaker speaks.");

        var english = speakers.Select((s, i) => (s, faces[i][0] + faces[i][1..].ToLowerInvariant())).ToDictionary(p => p.s, p => p.Item2);
        byte[] patched = format.Inject("FAUTOTBL.BIN", table, new PatchContent(new Dictionary<string, string>(), english), Profile);

        CollectionAssert.AreEqual(english.Values.ToArray(), Txt.RioNameTableFormat.Fields("FAUTOTBL.BIN", patched)!.Select(f => f.Name).ToArray());
        CollectionAssert.AreEqual(table[..fields[0].Offset], patched[..fields[0].Offset], "The faces stay.");
    }

    [TestMethod]
    public async Task Inspect_NamesTheKnownGame_AndFindsNothingItCantRead()
    {
        string game = GameOrSkip();
        var engine = new ShiinaRioEngine();

        InspectionReport report = await engine.InspectAsync(game, null, CancellationToken.None);

        Assert.AreEqual(1.0, engine.Detect(game));
        Assert.AreEqual("Shiina Rio 2.50 (from RIO.INI)", report.Engine);
        InspectionSection scripts = report.Sections.Single(s => s.Title == "Scripts");
        Assert.AreEqual("found in NUKITASHI.EXE", scripts.Rows.Single(r => r.Label == "Keys").Value);
        Assert.AreEqual(
            "Nukige Mitai na Shima ni Sunderu: extra steps (UshimitsuCrypt), decode table",
            scripts.Rows.Single(r => r.Label == "Known game").Value);
        Assert.IsFalse(report.Findings.Any(f => f.Contains("GARbro", StringComparison.Ordinal)), string.Join("\n", report.Findings));
    }
}
