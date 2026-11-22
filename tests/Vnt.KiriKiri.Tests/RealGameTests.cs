using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.KiriKiri.Text;
using Vnt.KiriKiri.Xp3;
using Vnt.Testing;

namespace Vnt.KiriKiri.Tests;

/// <summary>
/// Checks against the real test game (docs/TEST-GAME.md). They run only when VNT_TEST_GAME points to its folder;
/// nothing in the game folder is changed.
/// </summary>
[TestClass]
public sealed class RealGameTests
{
    private static string GameOrSkip()
    {
        string? game = Environment.GetEnvironmentVariable("VNT_TEST_GAME");
        if (string.IsNullOrEmpty(game))
        {
            Assert.Inconclusive("Set VNT_TEST_GAME to the test game's folder to run this test.");
            return "";
        }

        return game;
    }

    private static bool IsDecoy(Xp3Entry entry) => entry.Path.StartsWith("$$$", StringComparison.Ordinal);

    [TestMethod]
    public async Task EveryFileInDataAndPatch_PassesItsChecksum()
    {
        string game = GameOrSkip();
        int checkedFiles = 0;
        foreach (string archive in new[] { "data.xp3", "patch.xp3" })
        {
            using Xp3Reader reader = Xp3Reader.Open(Path.Combine(game, archive));
            foreach (Xp3Entry entry in reader.Xp3Entries)
            {
                if (IsDecoy(entry))
                {
                    await Assert.ThrowsExactlyAsync<VntException>(
                        () => reader.ExtractAsync(entry, Stream.Null, CancellationToken.None),
                        "The decoy entry's checksum deliberately doesn't match.");
                    continue;
                }

                await reader.ExtractAsync(entry, Stream.Null, CancellationToken.None);
                checkedFiles++;
            }
        }

        Assert.AreEqual(2870 + 256, checkedFiles);
    }

    [TestMethod]
    public async Task EveryScriptDecodes()
    {
        string game = GameOrSkip();
        int decoded = 0;
        foreach (string archive in new[] { "data.xp3", "patch.xp3" })
        {
            using Xp3Reader reader = Xp3Reader.Open(Path.Combine(game, archive));
            foreach (Xp3Entry entry in reader.Xp3Entries.Where(e => e.Path.EndsWith(".ks", StringComparison.OrdinalIgnoreCase)
                         || e.Path.EndsWith(".tjs", StringComparison.OrdinalIgnoreCase)))
            {
                using var buffer = new MemoryStream();
                await reader.ExtractAsync(entry, buffer, CancellationToken.None);
                KiriKiriText.Decode(buffer.ToArray());
                decoded++;
            }
        }

        Assert.IsTrue(decoded >= 76 + 233, $"Decoded {decoded} scripts.");
    }

    [TestMethod]
    public async Task Inspect_DescribesTheGame()
    {
        string game = GameOrSkip();

        InspectionReport report = await new KiriKiriEngine().InspectAsync(game, null, CancellationToken.None);
        string findings = string.Join("\n", report.Findings);

        StringAssert.Contains(findings, "The archives aren't encrypted");
        StringAssert.Contains(findings, "111 compiled .scn scenarios");
        StringAssert.Contains(findings, "loads patch.xp3 and numbered patches");
        StringAssert.Contains(findings, "2 files at the root of data.xp3 (AppConfig.tjs, startup.tjs) can't be replaced by a patch");
        StringAssert.Contains(findings, "Our patch will be named patch2.xp3.");
    }

    [TestMethod]
    public async Task RewritingRealScenarios_RoundTrips()
    {
        string game = GameOrSkip();
        using var temp = new TempDirectory();
        var originals = new Dictionary<string, byte[]>();
        using (Xp3Reader reader = Xp3Reader.Open(Path.Combine(game, "patch.xp3")))
        {
            foreach (Xp3Entry entry in reader.Xp3Entries.Where(e => e.Path.EndsWith(".scn", StringComparison.Ordinal)).OrderBy(e => e.Size).Take(5))
            {
                using var buffer = new MemoryStream();
                await reader.ExtractAsync(entry, buffer, CancellationToken.None);
                originals[entry.Path] = buffer.ToArray();
            }
        }

        var files = originals.Select(o => new PackFile(o.Key, temp.Combine(o.Key))).ToList();
        foreach (PackFile file in files)
        {
            File.WriteAllBytes(file.SourcePath, originals[file.EntryPath]);
        }

        string rebuilt = temp.Combine("patch2.xp3");
        await Xp3Writer.WriteAsync(rebuilt, files, CancellationToken.None);

        using Xp3Reader rebuiltReader = Xp3Reader.Open(rebuilt);
        foreach ((string path, byte[] original) in originals)
        {
            using var buffer = new MemoryStream();
            await rebuiltReader.ExtractAsync(rebuiltReader.Xp3Entries.Single(e => e.Path == path), buffer, CancellationToken.None);
            CollectionAssert.AreEqual(original, buffer.ToArray(), path);
        }
    }
}
