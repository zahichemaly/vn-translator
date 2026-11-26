using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Pipeline;
using Vnt.ShiinaRio.S25;
using Vnt.ShiinaRio.Warc;
using Vnt.Testing;

namespace Vnt.ShiinaRio.Tests;

/// <summary>
/// Checks against Libra of the Vampire Princess (dev-docs/games/libra.md), a Shiina Rio 2.50 game. Its folder comes
/// from the game map (tests/games.json); the tests are skipped when it isn't on this PC. Nothing in the game folder is
/// changed. The expected scripts come from the research probes, which decrypted them on their own
/// (libra_full_decrypt.py and the decode-table step); the keys from a probe that found the picture's length from the
/// entries alone.
/// </summary>
[TestClass]
public sealed class LibraTests
{
    /// <summary>
    /// SHA-256 over all 132 scripts as the probes decrypted them: for each, by upper-case name, the name then the
    /// contents.
    /// </summary>
    private const string ProbeDigest = "e0136dde9591976e87ad50489cac3d83adb6c20e46304141f247cd292416c41e";

    private static string GameOrSkip() => TestGames.FolderOrSkip("libra");

    /// <summary>
    /// The title screen this install shows, TITLE2.S25 of the X-rated patch's LIBRAES_P1.WAR: its frames are incremental
    /// and share rows, the START button's highlight (11) with its pressed state (12), the background (0) with its
    /// variant (1). Replacing one rewrites the other of its pair, which looks the same; in the game, the rewritten
    /// background and the edited highlight both showed right (dev-docs/games/libra.md). Checked against s25_survey.py:
    /// 53 frames, all incremental.
    /// </summary>
    [TestMethod]
    public async Task ReplacingAFrameOfTheTitleScreen_RewritesTheFramesSharingItsRows_LookingTheSame()
    {
        S25Image title = await InterfacePictures.OpenAsync(GameOrSkip(), "LIBRAES_P1.WAR", "TITLE2.S25");
        Assert.AreEqual(53, title.Pictures.Count);
        Assert.IsTrue(title.Frames.Values.All(f => f.Incremental));

        CollectionAssert.AreEquivalent(
            new[] { title.Frame(11)!.Offset, title.Frame(12)!.Offset }, InterfacePictures.AssertReplacing(title, "0011").ToArray());
        CollectionAssert.AreEquivalent(
            new[] { title.Frame(0)!.Offset, title.Frame(1)!.Offset }, InterfacePictures.AssertReplacing(title, "0001").ToArray());
    }

    /// <summary>
    /// The system pictures (577 incremental frames and 2 that aren't, in s25_survey.py): replacing a menu button keeps
    /// every other frame looking the same.
    /// </summary>
    [TestMethod]
    public async Task ReplacingAFrameOfTheSystemPictures_LeavesEveryOtherFrameLookingTheSame()
    {
        S25Image system = await InterfacePictures.OpenAsync(GameOrSkip(), "LIBRAES_D.WAR", "SYS.S25");
        Assert.AreEqual(579, system.Pictures.Count);

        InterfacePictures.AssertReplacing(system, system.Pictures[system.Pictures.Count / 2]);
    }

    [TestMethod]
    public async Task KeysFromTheExe_AndTheKnownGamesSteps_DecryptEveryScript()
    {
        string game = GameOrSkip();
        var engine = new ShiinaRioEngine();

        // LIBRAES_D.WAR comes first and has few small encrypted entries: the keys are checked with every archive's.
        using (var first = (WarcReader)engine.Archive!.Open(Installer.FindOriginal(game, "LIBRAES_D.WAR")))
        {
            WarcScheme scheme = first.Scheme ?? throw new AssertFailedException("No keys found in the game's executable.");
            Assert.AreEqual("LIBRAeS.exe", scheme.Executable, ignoreCase: true);
            Assert.AreEqual(2500, scheme.Version);
            Assert.AreEqual(46711, scheme.Image.Length, "The JPEG, its notice, the zero byte and the extra block.");
            CollectionAssert.AreEqual(new uint[] { 0xFEFE08F9, 0xBEF022E7, 0x07F1F8F1, 0x0621FBF1, 0xE61F1317 }, scheme.Helper);
            Assert.AreEqual("Libra of the Vampire Princess", scheme.Known?.Title);
            Assert.AreEqual("YuruPlusCrypt", scheme.Known?.Extra?.Variant);
        }

        var scripts = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (string archive in new[] { "LIBRAES_D.WAR", "LIBRAES_P1.WAR", "LIBRAES_T.WAR" })
        {
            using var reader = (WarcReader)engine.Archive.Open(Installer.FindOriginal(game, archive));
            foreach (WarcEntry entry in reader.WarcEntries.Where(e => ShiinaRioEngine.IsStoryScript(e.Path)))
            {
                using var output = new MemoryStream();
                await reader.ExtractAsync(entry, output, CancellationToken.None);
                scripts[entry.Path.ToUpperInvariant()] = output.ToArray();
            }
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach ((string name, byte[] contents) in scripts)
        {
            hash.AppendData(System.Text.Encoding.ASCII.GetBytes(name));
            hash.AppendData(contents);
        }

        Assert.AreEqual(132, scripts.Count);
        Assert.AreEqual(ProbeDigest, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }

    /// <summary>
    /// A patch for both script archives, as repack builds it: one script changed in each, the 2.50 steps applied in
    /// reverse (the game read such a patch, dev-docs/games/libra.md). Read back through the game's steps, the changed
    /// scripts come out as written and an untouched encrypted one as the game ships it.
    /// </summary>
    [TestMethod]
    public async Task APatchForBothScriptArchives_ReadsBackThroughTheGamesSteps()
    {
        string game = GameOrSkip();
        var engine = new ShiinaRioEngine();
        using var temp = new TempDirectory();
        string[] entries = ["E-KYO01_01.TXT", "E-OMK_RKCC.TXT", "E-AO01_01.TXT"];

        IReadOnlyDictionary<string, string> owners = ((IEngine)engine).AssignPatchArchives(game, entries);

        Assert.AreEqual("LIBRAES_T.WAR", owners["E-KYO01_01.TXT"]);
        Assert.AreEqual("LIBRAES_P1.WAR", owners["E-OMK_RKCC.TXT"]);
        foreach ((string entry, string archive) in owners.Where(o => o.Key != "E-AO01_01.TXT"))
        {
            string original = Installer.FindOriginal(game, archive);
            byte[] changed = System.Text.Encoding.ASCII.GetBytes($"; changed by a test\r\n{new string('x', 3000)}\r\n");
            File.WriteAllBytes(temp.Combine(entry), changed);
            string patchPath = temp.Combine(archive);
            await engine.Archive!.BuildAsync(patchPath, [new PackFile(entry, temp.Combine(entry))], original, temp.Root, CancellationToken.None);

            using var keys = (WarcReader)engine.Archive!.Open(original);
            using WarcReader patch = WarcReader.Open(patchPath);
            patch.Scheme = keys.Scheme;
            patch.EngineVersion = 2500;
            using var back = new MemoryStream();
            await patch.ExtractAsync(patch.WarcEntries.Single(e => e.Path == entry), back, CancellationToken.None);
            CollectionAssert.AreEqual(changed, back.ToArray(), entry);

            WarcEntry untouched = patch.WarcEntries.First(e => e.Path != entry && e.Row.IsEncrypted && e.Row.StoredSize > 0x1000);
            using var kept = new MemoryStream();
            using var shipped = new MemoryStream();
            await patch.ExtractAsync(untouched, kept, CancellationToken.None);
            await keys.ExtractAsync(keys.WarcEntries.Single(e => e.Path == untouched.Path), shipped, CancellationToken.None);
            CollectionAssert.AreEqual(shipped.ToArray(), kept.ToArray(), untouched.Path);
        }
    }

    /// <summary>
    /// Engine 2.50 keeps a value byte before each option: 17 menus and 36 options in SRC_MAIN.SCN, counted by the
    /// research probe (scn_choices.py). A translated option keeps its menu's value bytes.
    /// </summary>
    [TestMethod]
    public async Task ChoiceMenus_UseTheLayoutWithValueBytes()
    {
        string game = GameOrSkip();
        var format = new Vnt.ShiinaRio.Scn.RioScnScriptFormat();
        var profile = new GameProfile(new System.Text.Json.Nodes.JsonObject());
        using var reader = (WarcReader)new ShiinaRioEngine().Archive!.Open(Installer.FindOriginal(game, "LIBRAES_S.WAR"));
        using var output = new MemoryStream();
        await reader.ExtractAsync(reader.WarcEntries.Single(e => e.Path == "SRC_MAIN.SCN"), output, CancellationToken.None);
        byte[] original = output.ToArray();

        IReadOnlyList<Vnt.Core.Models.TextUnit> units = format.Extract("SRC_MAIN.SCN", original, profile);
        byte[] patched = format.Inject(
            "SRC_MAIN.SCN", original,
            new PatchContent(new Dictionary<string, string> { ["SRC_MAIN.SCN#m01.2"] = "Follow Calen, then." }, PatchContent.NoNames),
            profile);

        Assert.AreEqual(36, units.Count);
        Assert.AreEqual(17, units.Select(u => u.Context!.Label).Distinct().Count());
        CollectionAssert.AreEqual(new[] { "Go with Mari.", "Follow Calen.", "Call up Aoi." }, units.Take(3).Select(u => u.Source).ToArray());
        byte[] block =
        [
            3, 0, .. RioText.ShiftJis.GetBytes("Go with Mari."), 0, 1, .. RioText.ShiftJis.GetBytes("Follow Calen, then."), 0,
            2, .. RioText.ShiftJis.GetBytes("Call up Aoi."), 0,
        ];
        CollectionAssert.AreEqual(block, patched[original.Length..]);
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
        Assert.AreEqual("found in LIBRAeS.exe", scripts.Rows.Single(r => r.Label == "Keys").Value);
        Assert.AreEqual(
            "Libra of the Vampire Princess: extra steps (YuruPlusCrypt), decode table",
            scripts.Rows.Single(r => r.Label == "Known game").Value);
        Assert.IsFalse(report.Findings.Any(f => f.Contains("GARbro", StringComparison.Ordinal)), string.Join("\n", report.Findings));
    }
}
