using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Text;
using Vnt.KiriKiri.Psb;
using Vnt.KiriKiri.Scn;
using Vnt.KiriKiri.Text;
using Vnt.KiriKiri.Xp3;
using Vnt.Testing;

namespace Vnt.KiriKiri.Tests;

/// <summary>
/// Checks against Beyond Clouds (dev-docs/games/beyond-clouds.md), the first KiriKiri test game. Its folder comes from
/// the game map (tests/games.json); the tests are skipped when it isn't on this PC. Nothing in the game folder is
/// changed.
/// </summary>
[TestClass]
public sealed class BeyondCloudsTests
{
    private static string GameOrSkip() => TestGames.FolderOrSkip("beyond-clouds");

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

    /// <summary>
    /// Every interface line in the game's .tjs scripts goes back in and reads out again unchanged, whatever its escapes
    /// and placeholders, with the same IDs, and the rest of each script stays as it was.
    /// </summary>
    [TestMethod]
    public async Task EveryTjsInterfaceLine_SurvivesBeingWrittenBack()
    {
        string game = GameOrSkip();
        var format = new Vnt.KiriKiri.Tjs.TjsScriptFormat();
        var profile = new GameProfile(new System.Text.Json.Nodes.JsonObject());
        int lines = 0, scripts = 0;
        foreach (string archive in new[] { "data.xp3", "patch.xp3" })
        {
            using Xp3Reader reader = Xp3Reader.Open(Path.Combine(game, archive));
            foreach (Xp3Entry entry in reader.Xp3Entries.Where(e => format.CanHandle(e.Path)))
            {
                using var buffer = new MemoryStream();
                await reader.ExtractAsync(entry, buffer, CancellationToken.None);
                IReadOnlyList<TextUnit> units = format.Extract(entry.Path, buffer.ToArray(), profile);
                if (units.Count == 0)
                {
                    continue;
                }

                // Japanese stays in each translation, so the lines are found again; quotes and backslashes need escapes.
                Dictionary<string, string> translations = units.ToDictionary(u => u.Id, u => u.Source + "「\"\\」");
                byte[] patched = format.Inject(entry.Path, buffer.ToArray(), new PatchContent(translations, PatchContent.NoNames), profile);

                IReadOnlyList<TextUnit> after = format.Extract(entry.Path, patched, profile);
                CollectionAssert.AreEqual(
                    units.Select(u => (u.Id, translations[u.Id])).ToArray(), after.Select(u => (u.Id, u.Source)).ToArray(), entry.Path);
                static string[] Code(byte[] script) => [.. Vnt.KiriKiri.Tjs.TjsLexer.Tokenize(KiriKiriText.Decode(script).Text)
                    .Where(t => t.Kind != Vnt.KiriKiri.Tjs.TjsTokenKind.String).Select(t => t.Text)];
                CollectionAssert.AreEqual(Code(buffer.ToArray()), Code(patched), $"{entry.Path}: only string literals change.");
                lines += units.Count;
                scripts++;
            }
        }

        Assert.IsTrue(lines > 346 && scripts >= 44, $"{lines} lines in {scripts} scripts.");
    }

    [TestMethod]
    public async Task Inspect_DescribesTheGame()
    {
        string game = GameOrSkip();
        var engine = new KiriKiriEngine();

        InspectionReport report = await engine.InspectAsync(game, null, CancellationToken.None);
        string findings = string.Join("\n", report.Findings);
        IReadOnlyList<string> archives = engine.FindArchives(game, null);

        Assert.AreEqual(1.0, engine.Detect(game));
        Assert.AreEqual("data.xp3", Path.GetFileName(archives[0]));
        Assert.AreEqual("patch.xp3", Path.GetFileName(archives[^1]));
        Assert.AreEqual("patch2.xp3", engine.ChoosePatchFileName(game));

        StringAssert.Contains(findings, "The archives aren't encrypted");
        StringAssert.Contains(findings, "111 compiled .scn scenarios");
        StringAssert.Contains(findings, "loads patch.xp3 and numbered patches");
        StringAssert.Contains(findings, "2 files at the root of data.xp3 (AppConfig.tjs, startup.tjs) can't be replaced by a patch");
        StringAssert.Contains(findings, "Our patch will be named patch2.xp3.");
    }

    private static async Task<Dictionary<string, byte[]>> ReadScnFilesAsync(string game)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (string archive in new[] { "data.xp3", "patch.xp3" })
        {
            using Xp3Reader reader = Xp3Reader.Open(Path.Combine(game, archive));
            foreach (Xp3Entry entry in reader.Xp3Entries.Where(e => e.Path.EndsWith(".scn", StringComparison.OrdinalIgnoreCase)))
            {
                using var buffer = new MemoryStream();
                await reader.ExtractAsync(entry, buffer, CancellationToken.None);
                files[Path.GetFileName(entry.Path)] = buffer.ToArray();
            }
        }

        return files;
    }

    [TestMethod]
    public async Task EveryScnFile_SurvivesARoundTrip()
    {
        string game = GameOrSkip();
        Dictionary<string, byte[]> files = await ReadScnFilesAsync(game);

        foreach ((string name, byte[] data) in files)
        {
            PsbDocument document = PsbDocument.Load(data);
            byte[] written = document.Save();
            PsbDocument again = PsbDocument.Load(written);

            Assert.IsTrue(PsbValue.StructuralEquals(document.File.Root, again.File.Root), name);
            CollectionAssert.AreEqual(written, again.Save(), $"{name}: writing should be repeatable.");

            // Our own name-table encoder must also produce a table that reads back to the same names.
            var rebuilt = new PsbFile(document.File.Root, document.File.Names);
            CollectionAssert.AreEqual(document.File.Names.ToList(), PsbReader.Read(PsbWriter.Write(rebuilt)).Names.ToList(), name);
        }

        Assert.AreEqual(111, files.Count);
    }

    [TestMethod]
    public async Task Scenarios_HoldTheExpectedLines()
    {
        string game = GameOrSkip();
        var format = new ScnScriptFormat();
        var profile = new GameProfile(new System.Text.Json.Nodes.JsonObject());
        var units = new List<TextUnit>();
        foreach ((string name, byte[] data) in await ReadScnFilesAsync(game))
        {
            if (format.CanHandle(name))
            {
                units.AddRange(format.Extract(name, data, profile));
            }
        }

        Assert.AreEqual(50_286, units.Count(u => u.Kind == TextKind.Dialogue));
        Assert.AreEqual(87, units.Count(u => u.Kind == TextKind.Choice));
        Assert.AreEqual(units.Count, units.Select(u => u.Id).Distinct().Count(), "IDs are unique.");
    }

    [TestMethod]
    public async Task TranslatingLines_ChangesNothingElse()
    {
        string game = GameOrSkip();
        byte[] original = (await ReadScnFilesAsync(game))["1_01.ks.scn"];
        var format = new ScnScriptFormat();
        var profile = new GameProfile(new System.Text.Json.Nodes.JsonObject());
        IReadOnlyList<TextUnit> units = format.Extract("1_01.ks.scn", original, profile);
        Dictionary<string, string> english = units.Take(4).ToDictionary(u => u.Id, u => $"English {u.Context.Order}");

        byte[] patched = format.Inject("1_01.ks.scn", original, new PatchContent(english, PatchContent.NoNames), profile);
        IReadOnlyList<TextUnit> after = format.Extract("1_01.ks.scn", patched, profile);

        for (int i = 0; i < units.Count; i++)
        {
            Assert.AreEqual(i < 4 ? $"English {i + 1}" : units[i].Source, after[i].Source, units[i].Id);
        }

        byte[] restored = format.Inject(
            "1_01.ks.scn", patched, new PatchContent(units.Take(4).ToDictionary(u => u.Id, u => u.Source), PatchContent.NoNames), profile);
        Assert.IsTrue(PsbValue.StructuralEquals(PsbReader.Read(original).Root, PsbReader.Read(restored).Root));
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

    [TestMethod]
    public async Task WrapDefaults_AreItsMessageWindowAndFont()
    {
        string game = GameOrSkip();
        using var temp = new TempDirectory();
        var engine = new KiriKiriEngine();

        WrapSettings? wrap = await engine.SuggestWrapAsync(game, temp.Root, null, CancellationToken.None);

        Assert.IsNotNull(wrap);
        Assert.AreEqual(WrapMode.Proportional, wrap.Mode);
        Assert.AreEqual(764, wrap.Width, "Config.tjs: 828 px window − 2 × 8 px margins − 2 characters kept free at the right.");
        Assert.AreEqual(24, wrap.FontSize);
        Assert.AreEqual(-2, wrap.Pitch);
        Assert.AreEqual(3, wrap.MaxLines);
        Assert.AreEqual("fonts/font8_24.tft", wrap.Font, "custom.tjs: MessageDefaultFontFace = \"アニト\", mapped to font8.");
        Assert.AreEqual(100, wrap.MinScale, "Pre-rendered fonts come in fixed sizes, so lines don't shrink.");

        ITextMeasurer measurer = wrap.CreateMeasurer(temp.Root, engine.LoadFont);
        Assert.AreEqual(17, measurer.Width('0'), "19 px advance − 2 px pitch.");
        Assert.AreEqual(measurer.Width('0'), measurer.Width('9'), "Digits share one width, which the wrap-test ruler relies on.");

        // What the game showed in the wrap test: 36 ruler digits per row, and the English row
        // "This line … with the" fitting while one more space didn't. Both must hold for the measured window.
        double digits36 = WordWrapper.Measure(new string('0', 36), measurer);
        double digits37 = WordWrapper.Measure(new string('0', 37), measurer);
        double row = WordWrapper.Measure("This line shows how vnt wraps English text with the", measurer);
        double rowAndSpace = WordWrapper.Measure("This line shows how vnt wraps English text with the ", measurer);
        Assert.IsTrue(Math.Max(digits36, row) < Math.Min(digits37, rowAndSpace), $"{digits36}-{digits37} vs {row}-{rowAndSpace}");
    }
}
