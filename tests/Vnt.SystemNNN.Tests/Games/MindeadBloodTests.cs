using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.SystemNNN.Gpk;
using Vnt.SystemNNN.Spt;
using Vnt.Testing;

namespace Vnt.SystemNNN.Tests.Games;

/// <summary>
/// Checks against MinDeaD BlooD (dev-docs/games/mindead-blood.md), the SystemNNN game of the game map. Its folder comes
/// from the map (tests/games.json); the tests are skipped when it isn't on this PC. Nothing in the game folder is
/// changed. The counts come from the evaluation's probes (spt.py and survey_for_notes.py), which read the scripts on
/// their own, and from gpkprobe.py, which reads the picture packs.
/// </summary>
[TestClass]
public sealed class MindeadBloodTests
{
    private static string GameOrSkip() => TestGames.FolderOrSkip("mindead-blood");

    private static IEnumerable<(string Name, byte[] Data)> Scripts(string game) =>
        Directory.EnumerateFiles(Path.Combine(game, "spt"), "*.spt").Order(StringComparer.Ordinal).Select(f => (Path.GetFileName(f), File.ReadAllBytes(f)));

    /// <summary>
    /// 40 scripts, 28 with text: 38,285 messages (37,855 + 85 + 345 of the three message commands), and 41 choices with
    /// 93 options, 3 of them with a question.
    /// </summary>
    [TestMethod]
    public void TheScripts_HoldTheMessagesAndChoicesTheProbesCounted()
    {
        List<SptFile> scripts = [.. Scripts(GameOrSkip()).Select(s => SptFile.Read(s.Data))];

        Assert.AreEqual(40, scripts.Count);
        Assert.AreEqual(28, scripts.Count(s => s.Texts.Count > 0));
        Assert.AreEqual(38_285, scripts.Sum(s => s.Commands.OfType<SptMessage>().Count()));
        Assert.AreEqual(38_285, scripts.Sum(s => s.Texts.Count), "Every text is a message.");
        List<SptChoice> choices = [.. scripts.SelectMany(s => s.Commands.OfType<SptChoice>())];
        Assert.AreEqual(41, choices.Count);
        Assert.AreEqual(93, choices.Sum(c => c.Options.Count));
        Assert.AreEqual(3, choices.Count(c => c.Prompt is not null));
    }

    /// <summary>
    /// Every script rebuilds byte for byte when nothing changes, and reads back with the same code when every string
    /// changes length.
    /// </summary>
    [TestMethod]
    public void EveryScript_Rebuilds()
    {
        foreach ((string name, byte[] data) in Scripts(GameOrSkip()))
        {
            SptFile script = SptFile.Read(data);
            CollectionAssert.AreEqual(data, script.Build(script.Texts, script.Symbols), name);
            if (script.Texts.Count == 0)
            {
                continue;
            }

            List<byte[]> texts = [.. script.Texts.Select((t, i) => NnnText.ShiftJis.GetBytes($"Line {i} of {name}, longer than before.\r\n"))];
            SptFile rebuilt = SptFile.Read(script.Build(texts, script.Symbols));
            CollectionAssert.AreEqual(SptBuilder.Describe(script), SptBuilder.Describe(rebuilt), name);
            Assert.AreEqual($"Line 0 of {name}, longer than before.\r\n", NnnText.Decode(rebuilt.Texts[0]), name);
            Assert.AreEqual(script.Records.Count, rebuilt.Records.Count, name);
        }
    }

    /// <summary>
    /// The speakers: 218 names on 19,157 messages, しずる on 4,130, as name_counts.py counts them with vnt's rule. The
    /// notes' survey counted 220 on 19,159: it also took a row followed by an empty row, and the one narration row
    /// followed by speech (途端に…巻き起こり、).
    /// </summary>
    [TestMethod]
    public void TheSpeakers_AreTheMessagesFirstRows()
    {
        var format = new SptScriptFormat();
        var profile = new GameProfile(new JsonObject());
        List<TextUnit> units = [.. Scripts(GameOrSkip()).SelectMany(s => format.Extract("spt/" + s.Name, s.Data, profile))];

        List<string> speakers = [.. units.Select(u => u.Speaker).OfType<string>()];
        Assert.AreEqual(218, speakers.Distinct().Count());
        Assert.AreEqual(19_157, speakers.Count);
        Assert.AreEqual(4_130, speakers.Count(s => s == "しずる"));
        Assert.AreEqual(38_285, units.Count(u => u.Kind == TextKind.Dialogue));
        Assert.AreEqual(96, units.Count(u => u.Kind == TextKind.Choice), "93 options and 3 questions.");
    }

    /// <summary>
    /// The texts the engine draws from its settings files, which single-byte mode shows as garbage unless translated:
    /// the 8 values with Japanese under the keys it draws, as fxf_japanese.py lists every init2\*.fxf value with Japanese.
    /// The backlog's heading and its rule keep their colour codes.
    /// </summary>
    [TestMethod]
    public void TheSettingsFiles_HoldTheTextsTheEngineDraws()
    {
        string game = GameOrSkip();
        var format = new NnnSettingsTextFormat();
        var profile = new GameProfile(new JsonObject());
        List<TextUnit> units = [.. Directory.EnumerateFiles(Path.Combine(game, "init2"), "*.fxf").Order(StringComparer.Ordinal)
            .SelectMany(f => format.Extract("init2/" + Path.GetFileName(f), File.ReadAllBytes(f), profile))];

        CollectionAssert.AreEquivalent(
            new[]
            {
                "init2/backlog.fxf#barMessage", "init2/backlog.fxf#firstMessage1",
                "init2/config.fxf#windowMessage1", "init2/config.fxf#windowMessage3", "init2/config.fxf#windowMessage4",
                "init2/config.fxf#nameWindowMessage", "init2/listenBGM.fxf#cannotMusicName", "init2/selectmessage.fxf#backlogMessage",
            },
            units.Select(u => u.Id).ToArray());
        Assert.AreEqual("{#赤}" + new string('―', 25), units.Single(u => u.Id.EndsWith("#barMessage", StringComparison.Ordinal)).Source);
        Assert.AreEqual("{#心}選択肢", units.Single(u => u.Id.EndsWith("#backlogMessage", StringComparison.Ordinal)).Source);
    }

    /// <summary>
    /// The music room's 27 titles, one per line of <c>nya\listenbgmlist.xtx</c> as a plain read of its lines shows them:
    /// every line starts with a full-width title. The last line has a word too many (<c>bgm34,25,1,59</c>), which shifts
    /// nothing, as no track follows it.
    /// </summary>
    [TestMethod]
    public void TheMusicRoomsList_HoldsItsTitles()
    {
        string game = GameOrSkip();
        byte[] list = File.ReadAllBytes(Path.Combine(game, "nya", "listenbgmlist.xtx"));
        string[] lines = [.. NnnText.Decode(list).Split("\r\n").Where(l => l.Length > 0)];

        IReadOnlyList<TextUnit> units = new NnnMusicListFormat().Extract(NnnMusicListFormat.ListPath, list, new GameProfile(new JsonObject()));

        Assert.AreEqual(27, lines.Length);
        CollectionAssert.AreEqual(lines.Select(l => l.Split(',')[0]).ToArray(), units.Select(u => u.Source).ToArray());
        CollectionAssert.AreEqual(
            Enumerable.Range(1, 27).Select(n => $"nya/listenbgmlist.xtx#{n}").ToArray(), units.Select(u => u.Id).ToArray());
        Assert.AreEqual("櫻舞う", units[0].Source);
        Assert.AreEqual("ｅｘｐｉａｔｅ　ｓｉｎ", units[26].Source);
    }

    /// <summary>
    /// The six picture packs and the kinds of their pictures, by <c>PACKTYPE</c>, as gpkprobe.py reads them from the
    /// index and each entry's header (the note's table): 2,086 pictures.
    /// </summary>
    [TestMethod]
    public void ThePicturePacks_HoldThePicturesTheProbeCounted()
    {
        Dictionary<string, string> kinds = NnnPictures.ReadPacks(GameOrSkip()).ToDictionary(
            p => p.Path,
            p => p.Problem ?? string.Join(", ", p.Pictures.GroupBy(x => x.Kind).OrderBy(g => g.Key).Select(g => $"{g.Count()} {g.Key}")));

        CollectionAssert.AreEquivalent(
            new[]
            {
                "dwq/bg0.gpk: 7 Bmp, 114 Jpeg, 14 Png",
                "dwq/ev0.gpk: 4 Bmp, 659 Jpeg, 35 Png",
                "dwq/sc0.gpk: 101 Bmp",
                "dwq/sm0.gpk: 103 Bmp, 28 Png",
                "dwq/sys0.gpk: 16 Bmp, 20 BmpWithMask, 137 PackedBmpWithMask, 15 Jpeg, 137 Png",
                "dwq/ta0.gpk: 2 BmpWithMask, 39 PackedBmpWithMask, 604 JpegWithMask, 51 Png",
            },
            kinds.Select(k => $"{k.Key}: {k.Value}").ToArray());
    }

    /// <summary>Every pack and its index come back byte for byte when no picture changes.</summary>
    [TestMethod]
    public async Task EveryPicturePack_RebuildsByteForByte()
    {
        string folder = Path.Combine(GameOrSkip(), NnnPictures.Folder);
        foreach (string indexFile in Directory.EnumerateFiles(folder, "*.gtb").Order(StringComparer.Ordinal))
        {
            string packFile = Path.ChangeExtension(indexFile, ".gpk");
            byte[] index = File.ReadAllBytes(indexFile);
            await using FileStream original = File.OpenRead(packFile);
            using var rebuilt = new HashingStream();

            byte[] newIndex = await GpkPack.Read(index, original.Length).WriteAsync(original, new Dictionary<int, byte[]>(), rebuilt, CancellationToken.None);

            CollectionAssert.AreEqual(index, newIndex, indexFile);
            original.Position = 0;
            Assert.AreEqual(original.Length, rebuilt.Length, packFile);
            CollectionAssert.AreEqual(await SHA256.HashDataAsync(original), rebuilt.Hash(), packFile);
        }
    }

    /// <summary>
    /// The interface: the 325 pictures of <c>sys0</c>, and the 43 others that <c>md7_backscript</c>, the back script the
    /// settings name, draws behind the system screens, as a probe of its symbols (spt.py) against the packs' names
    /// finds them: 17 in <c>bg0</c> (the settings, save, load and gallery backgrounds), 2 in <c>ev0</c> and 24 in
    /// <c>ta0</c>. The settings name no picture outside <c>sys0</c>. vnt offers the 189 that aren't stored with a mask.
    /// </summary>
    [TestMethod]
    public void TheInterface_IsTheSystemPack_AndWhatTheBackScriptDraws()
    {
        string game = GameOrSkip();
        IReadOnlySet<string> named = NnnPictures.NamedByTheInterface(game);
        List<NnnPictures.PackPicture> ui = [.. NnnPictures.ReadPacks(game).SelectMany(p => p.Pictures).Where(p => NnnPictures.IsInterface(p.Pack, p.Name, named))];

        CollectionAssert.AreEquivalent(
            new[] { "dwq/bg0.gpk: 17", "dwq/ev0.gpk: 2", "dwq/sys0.gpk: 325", "dwq/ta0.gpk: 24" },
            ui.GroupBy(p => p.Pack).Select(g => $"{g.Key}: {g.Count()}").ToArray());
        Assert.AreEqual(189, ui.Count(p => p.Offered));
        Assert.IsTrue(ui.Any(p => p.Name == "bg_md7_config1"), "The settings screen's background, with its labels.");
        Assert.IsTrue(ui.Any(p => p.Name == "ta_md7_title01"), "A title button.");
        Assert.IsFalse(NnnPictures.ReadPacks(game).SelectMany(p => p.Pictures).Where(p => p.Name == "bg_ce_main01").Any(p => NnnPictures.IsInterface(p.Pack, p.Name, named)));
    }

    /// <summary>A stream that keeps only the SHA-256 and length of what's written to it.</summary>
    private sealed class HashingStream : Stream
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private long _length;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => _length;

        public override long Position { get => _length; set => throw new NotSupportedException(); }

        public byte[] Hash() => _hash.GetCurrentHash();

        public override void Write(byte[] buffer, int offset, int count)
        {
            _hash.AppendData(buffer, offset, count);
            _length += count;
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            _hash.Dispose();
            base.Dispose(disposing);
        }
    }
}
