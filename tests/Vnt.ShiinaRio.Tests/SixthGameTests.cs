using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.ShiinaRio.Warc;

namespace Vnt.ShiinaRio.Tests;

/// <summary>
/// Checks against the sixth test game (dev-docs/TEST-GAME6.md), a Shiina Rio 2.50 game. They run only when
/// VNT_TEST_GAME6 points to its folder; nothing in the game folder is changed. The expected scripts come from the
/// research probes, which decrypted them on their own (libra_full_decrypt.py and the decode-table step); the keys
/// from a probe that found the picture's length from the entries alone.
/// </summary>
[TestClass]
public sealed class SixthGameTests
{
    /// <summary>
    /// SHA-256 over all 132 scripts as the probes decrypted them: for each, by upper-case name, the name then the
    /// contents.
    /// </summary>
    private const string ProbeDigest = "e0136dde9591976e87ad50489cac3d83adb6c20e46304141f247cd292416c41e";

    private static string GameOrSkip()
    {
        string? game = Environment.GetEnvironmentVariable("VNT_TEST_GAME6");
        if (string.IsNullOrEmpty(game))
        {
            Assert.Inconclusive("Set VNT_TEST_GAME6 to the sixth test game's folder to run this test.");
            return "";
        }

        return game;
    }

    [TestMethod]
    public async Task KeysFromTheExe_AndTheKnownGamesSteps_DecryptEveryScript()
    {
        string game = GameOrSkip();
        var engine = new ShiinaRioEngine();

        // LIBRAES_D.WAR comes first and has few small encrypted entries: the keys are checked with every archive's.
        using (var first = (WarcReader)engine.Archive!.Open(Path.Combine(game, "LIBRAES_D.WAR")))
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
            using var reader = (WarcReader)engine.Archive.Open(Path.Combine(game, archive));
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
