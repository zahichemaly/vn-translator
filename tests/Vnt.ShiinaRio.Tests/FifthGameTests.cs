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
    public async Task UnencryptedScripts_Extract_AndEncryptedOnesPointToGarbro()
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
        Assert.AreEqual(
            "WARC 1.7, 92 files (84 encrypted), 11 leftover rows: 88 .txt, 4 .bin",
            report.Sections.Single(s => s.Title == "Archives").Rows.Single(r => r.Label == "BR_T.WAR").Value);
    }
}
