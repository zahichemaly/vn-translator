using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Text;
using Vnt.KiriKiri.Ks;
using Vnt.KiriKiri.Text;
using Vnt.KiriKiri.Xp3;
using Vnt.Testing;

namespace Vnt.KiriKiri.Tests;

/// <summary>
/// Checks against SINCLIENT (dev-docs/games/sinclient.md), a KiriKiri 2 game whose archives are encrypted with cxdec
/// and whose story is in .ks scripts in KAGEX line mode. Its folder comes from the game map (tests/games.json); the
/// tests are skipped when it isn't on this PC. Nothing in the game folder is changed. The keys were first found by a
/// separate probe, and every file's own Adler-32 confirms them; the line counts come from
/// .claude/skills/new-game-bringup/scripts/ks_survey.py.
/// </summary>
[TestClass]
public sealed class SinclientTests
{
    /// <summary>SINCLIENT's cxdec settings, as the probe and vnt's key search both find them.</summary>
    private static readonly CxdecScheme Scheme = new(0x19F, 0x111, [2, 1, 0], [1, 5, 0, 2, 4, 3], [0, 6, 3, 1, 5, 4, 7, 2]);

    private static readonly GameProfile Profile = new(new System.Text.Json.Nodes.JsonObject());

    private static string GameOrSkip() => TestGames.FolderOrSkip("sinclient");

    private static CxdecCipher Cipher(string game) => new(Scheme, CxdecPlugin.Find(game)!);

    /// <summary>The story scripts: the .ks files of data.xp3 under scenario/, decrypted.</summary>
    private static async Task<Dictionary<string, byte[]>> ReadScenariosAsync(string game)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using Xp3Reader reader = Xp3Reader.Open(Path.Combine(game, "data.xp3"), Cipher(game));
        foreach (Xp3Entry entry in reader.Xp3Entries.Where(e => e.Path.StartsWith("scenario/", StringComparison.Ordinal) && e.Path.EndsWith(".ks", StringComparison.Ordinal)))
        {
            using var buffer = new MemoryStream();
            await reader.ExtractAsync(entry, buffer, CancellationToken.None);
            files[entry.Path] = buffer.ToArray();
        }

        return files;
    }

    [TestMethod]
    public async Task KeySearch_WorksOutTheGamesKeys()
    {
        string game = GameOrSkip();
        CxdecPlugin plugin = CxdecPlugin.Find(game)!;

        CxdecSearchResult result = await CxdecKeySearch.FindAsync(plugin, new KiriKiriEngine().FindArchives(game, null), CancellationToken.None);

        Assert.AreEqual(Path.Combine("plugin", "SINCLIENT.tpm"), plugin.Path);
        Assert.IsNotNull(result.Cipher, "Every order is searched, with nothing known in advance.");
        Assert.AreEqual((Scheme.Mask, Scheme.Offset), (result.Cipher.Scheme.Mask, result.Cipher.Scheme.Offset));
        CollectionAssert.AreEqual(Scheme.PrologOrder, result.Cipher.Scheme.PrologOrder);
        CollectionAssert.AreEqual(Scheme.OddBranchOrder, result.Cipher.Scheme.OddBranchOrder);
        CollectionAssert.AreEqual(Scheme.EvenBranchOrder, result.Cipher.Scheme.EvenBranchOrder);
        Assert.AreEqual(300, result.CheckedFiles);
    }

    /// <summary>Every file of the four archives decrypts to the Adler-32 its index stores: 15,807 files, 2.6 GB.</summary>
    [TestMethod]
    public async Task EveryFile_DecryptsToItsChecksum()
    {
        string game = GameOrSkip();
        CxdecCipher cipher = Cipher(game);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string archive in new KiriKiriEngine().FindArchives(game, null))
        {
            using Xp3Reader reader = Xp3Reader.Open(archive, cipher);
            foreach (Xp3Entry entry in reader.Xp3Entries.Where(e => e.Checksum != 0 && !e.Path.StartsWith("$$$", StringComparison.Ordinal)))
            {
                await reader.ExtractAsync(entry, Stream.Null, CancellationToken.None);
            }

            counts[Path.GetFileName(archive)] = reader.Xp3Entries.Count(e => e.Checksum != 0 && !e.Path.StartsWith("$$$", StringComparison.Ordinal));
        }

        CollectionAssert.AreEquivalent(
            new[] { "data.xp3 2436", "evimage.xp3 1544", "video.xp3 4", "voice.xp3 11823" },
            counts.Select(c => $"{c.Key} {c.Value}").ToArray(),
            "Every archive also holds one decoy entry.");
    }

    [TestMethod]
    public async Task Inspect_DescribesTheGame_WithAndWithoutTheKeys()
    {
        string game = GameOrSkip();
        using var temp = new TempDirectory();
        var engine = new KiriKiriEngine();

        string before = string.Join("\n", (await engine.InspectAsync(game, null, temp.Root, CancellationToken.None)).Findings);
        await Cipher(game).SaveAsync(temp.Root, CancellationToken.None);
        InspectionReport report = await engine.InspectAsync(game, null, temp.Root, CancellationToken.None);
        string after = string.Join("\n", report.Findings);

        StringAssert.Contains(before, $"52 of 52 sampled files failed their checksums: the archives are encrypted with cxdec, by {Path.Combine("plugin", "SINCLIENT.tpm")}");
        StringAssert.Contains(before, "'vnt unpack' can try to work out the keys");
        Assert.AreEqual("KiriKiri 2 (SINCLIENT.exe)", report.Engine);
        StringAssert.Contains(after, "the project has their keys: all 52 sampled files decrypt and pass their checksums");
        StringAssert.Contains(after, "Found 286 .ks scripts: the story text is in these.");
        StringAssert.Contains(after, "2 files at the root of data.xp3 (AppConfig.tjs, startup.tjs) can't be replaced by a patch");
        StringAssert.Contains(after, "system/Initialize.tjs loads patch.xp3 and numbered patches", "Readable only decrypted.");
        StringAssert.Contains(after, "Our patch will be named patch.xp3.");
    }

    /// <summary>
    /// One message per text line, less the lines [nor] joins: the probe counts 33,447 in the 239 line-mode scripts, and
    /// vnt 6 more in test.ks, a developer test scene no script loads (line continuations and click tags at line starts).
    /// </summary>
    [TestMethod]
    public async Task Scenarios_HoldTheExpectedLines()
    {
        var format = new KsScriptFormat();
        var units = new List<TextUnit>();
        int scripts = 0, lineMode = 0;
        foreach ((string name, byte[] data) in await ReadScenariosAsync(GameOrSkip()))
        {
            IReadOnlyList<TextUnit> extracted = format.Extract(name, data, Profile);
            units.AddRange(extracted);
            scripts += extracted.Count > 0 ? 1 : 0;
            lineMode += KagParser.UsesLineMode(KiriKiriText.Decode(data).Text) ? 1 : 0;
        }

        Assert.AreEqual(239, lineMode, "Every story script has a name line or a [nor].");
        Assert.AreEqual(239, scripts);
        Assert.AreEqual(33_453, units.Count);
        Assert.AreEqual(units.Count, units.Select(u => u.Id).Distinct().Count(), "IDs are unique.");
        Assert.IsFalse(units.Any(u => u.Source.Contains("{['", StringComparison.Ordinal) || u.Source.Contains("{[nor]}", StringComparison.Ordinal)),
            "Ruby is text and [nor] is a line end, never a placeholder.");
        Assert.IsFalse(units.Any(u => u.Source.StartsWith('【')), "Name lines aren't text.");
        Assert.AreEqual(56, units.Count(u => u.Context.Note?.StartsWith("spoken by", StringComparison.Ordinal) == true),
            "The 56 name lines with a blank shown name hide their speaker.");
    }

    [TestMethod]
    public async Task PuttingTheJapaneseBack_ChangesNoScript()
    {
        var format = new KsScriptFormat();
        foreach ((string name, byte[] data) in await ReadScenariosAsync(GameOrSkip()))
        {
            IReadOnlyList<TextUnit> units = format.Extract(name, data, Profile);
            byte[] same = format.Inject(name, data, new PatchContent(units.ToDictionary(u => u.Id, u => u.Source), PatchContent.NoNames), Profile);
            Assert.AreSame(data, same, name);
        }
    }

    /// <summary>
    /// main/Config.tjs: an 828 px wide message layer (860 − 32) with 8 px margins, 3 characters kept free at the right
    /// (marginRCh) and 24 px text: 828 − 16 − 72 = 740 px. 128 px high with 12 px line spacing: 3 rows. The font is the
    /// pre-rendered font1_24.tft, drawn at that size only.
    /// </summary>
    [TestMethod]
    public async Task WrapDefaults_ComeFromConfigTjs_OnceTheKeysAreKnown()
    {
        string game = GameOrSkip();
        using var temp = new TempDirectory();
        var engine = new KiriKiriEngine();

        Assert.IsNull(await engine.SuggestWrapAsync(game, temp.Root, null, CancellationToken.None), "Config.tjs is encrypted.");
        await Cipher(game).SaveAsync(temp.Root, CancellationToken.None);
        WrapSettings? wrap = await engine.SuggestWrapAsync(game, temp.Root, null, CancellationToken.None);

        Assert.IsNotNull(wrap);
        Assert.AreEqual(WrapMode.Proportional, wrap.Mode);
        Assert.AreEqual("fonts/font1_24.tft", wrap.Font);
        Assert.AreEqual(24, wrap.FontSize);
        Assert.AreEqual(740, wrap.Width);
        Assert.AreEqual(3, wrap.MaxLines);
        Assert.AreEqual(100, wrap.MinScale, "A pre-rendered font isn't shrunk.");
    }
}
