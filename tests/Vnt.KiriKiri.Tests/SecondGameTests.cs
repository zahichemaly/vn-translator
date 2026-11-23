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
/// Checks against the second test game (dev-docs/TEST-GAME2.md), whose archives are encrypted. They run only when
/// VNT_TEST_GAME2 points to its folder, and read the original files that another tool extracted into its
/// <c>data</c> folder, after checking them against the archive index. Nothing in the game folder is changed.
/// </summary>
[TestClass]
public sealed class SecondGameTests
{
    private static readonly GameProfile Profile = new(new System.Text.Json.Nodes.JsonObject());

    private static string GameOrSkip()
    {
        string? game = Environment.GetEnvironmentVariable("VNT_TEST_GAME2");
        if (string.IsNullOrEmpty(game))
        {
            Assert.Inconclusive("Set VNT_TEST_GAME2 to the second test game's folder to run this test.");
            return "";
        }

        return game;
    }

    /// <summary>
    /// The extracted files that are data.xp3's own: same path, size and Adler-32 as in its index (the index stays
    /// readable when the contents are encrypted). Copies left by other tools in the same folder are ignored.
    /// </summary>
    private static Dictionary<string, byte[]> OriginalFiles(string game, string extension)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        using Xp3Reader reader = Xp3Reader.Open(Path.Combine(game, "data.xp3"));
        foreach (Xp3Entry entry in reader.Xp3Entries.Where(e => e.Path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
        {
            string file = Path.Combine(game, "data", entry.Path);
            if (File.Exists(file) && File.ReadAllBytes(file) is { } data && data.Length == entry.Size && Adler32.Compute(data) == entry.Checksum)
            {
                files[entry.Path] = data;
            }
        }

        return files;
    }

    [TestMethod]
    public async Task Inspect_SeesTheEncryption()
    {
        string game = GameOrSkip();

        InspectionReport report = await new KiriKiriEngine().InspectAsync(game, null, CancellationToken.None);
        string findings = string.Join("\n", report.Findings);

        StringAssert.Contains(findings, "archives are probably encrypted");
        StringAssert.Contains(findings, "use 'vnt unpack --from-folder'");
        StringAssert.Contains(findings, "72 compiled .scn scenarios");
        StringAssert.Contains(findings, "Our patch will be named patch.xp3.");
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
    public void ExtractedFolder_HoldsEveryScenarioUnchanged()
    {
        string game = GameOrSkip();

        Assert.AreEqual(72, OriginalFiles(game, ".scn").Count, "All 72 .scn files in data.xp3 have an original copy.");
    }

    [TestMethod]
    public void EveryScnFile_SurvivesARoundTrip()
    {
        string game = GameOrSkip();

        foreach ((string name, byte[] data) in OriginalFiles(game, ".scn"))
        {
            PsbDocument document = PsbDocument.Load(data);
            PsbDocument again = PsbDocument.Load(document.Save());
            Assert.IsTrue(PsbValue.StructuralEquals(document.File.Root, again.File.Root), name);
        }
    }

    [TestMethod]
    public void Scenarios_HoldTheExpectedLines()
    {
        string game = GameOrSkip();
        var format = new ScnScriptFormat();
        var units = new List<TextUnit>();
        int scripts = 0;
        foreach ((string name, byte[] data) in OriginalFiles(game, ".scn"))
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
    public void TranslatingLines_ChangesNothingElse()
    {
        string game = GameOrSkip();
        const string path = "scn/s101.txt.scn";
        byte[] original = OriginalFiles(game, ".scn")[path];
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

    [TestMethod]
    public async Task PatchKey_ComesFromTheLargestExtractedOriginal()
    {
        string game = GameOrSkip();
        using var temp = new TempDirectory();

        PatchEncryptionResult? learned = await new KiriKiriEngine().LearnPatchEncryptionAsync(
            game, null, Path.Combine(game, "data"), temp.Root, CancellationToken.None);

        Assert.IsNotNull(learned);
        Assert.IsTrue(learned.Ready, learned.Message);
        Xp3PatchKey key = Xp3PatchKey.Load(temp.Root)!;
        Assert.AreEqual("sysscn/SourceHanSansJP-Heavy.otf", key.Donor);
        Assert.AreEqual(0xE4774874u, key.Hash);
        Assert.AreEqual(4_802_668, key.KeyStream.Length);
        Assert.AreEqual(1, key.KeyStream.Skip(65_536).Distinct().Count(), "cxdec: past 64 KiB, one constant byte.");
    }

    [TestMethod]
    public async Task WrapDefaults_ComeFromTheExtractedFiles()
    {
        string game = GameOrSkip();
        using var temp = new TempDirectory();
        var engine = new KiriKiriEngine();

        Assert.IsNull(await engine.SuggestWrapAsync(game, temp.Root, null, CancellationToken.None), "The archives are encrypted.");
        WrapSettings? wrap = await engine.SuggestWrapAsync(game, temp.Root, Path.Combine(game, "data"), CancellationToken.None);

        Assert.IsNotNull(wrap);
        Assert.AreEqual(WrapMode.Proportional, wrap.Mode);
        Assert.AreEqual("fonts/SourceHanSansJP-Bold.otf", wrap.Font, "Config.tjs: 源ノ角ゴシックB, registered in sysscn/embfontlist.tjs.");
        Assert.AreEqual(26, wrap.FontSize);
        Assert.AreEqual(700, wrap.Width, "Config.tjs: 768 px window − 2 × 8 px margins − 2 characters of 26 px.");
        Assert.AreEqual(80, wrap.MinScale, "Long lines may shrink to 80%.");
        Assert.IsTrue(wrap.CreateMeasurer(temp.Root, engine.LoadFont).Width('A') > 0, "The OpenType (CFF) font loads.");
    }
}
