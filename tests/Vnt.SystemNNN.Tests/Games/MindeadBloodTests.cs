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
    /// <c>ta0</c>. The settings name no picture outside <c>sys0</c>. vnt offers all 368: 173 PNGs and JPEGs as they are,
    /// and as PNGs the 16 plain BMPs, all in <c>sys0</c>, and the 179 with a mask (137 packed BMPs and 20 BMPs in
    /// <c>sys0</c>, 22 of <c>ta0</c>'s, 12 of them JPEGs).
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
        Assert.AreEqual(368, ui.Count(p => p.Offered));
        CollectionAssert.AreEquivalent(
            new[] { "dwq/sys0.gpk: 16 Bmp, 20 BmpWithMask, 137 PackedBmpWithMask", "dwq/ta0.gpk: 2 BmpWithMask, 8 PackedBmpWithMask, 12 JpegWithMask" },
            ui.Where(p => p.Path.EndsWith(".dwq", StringComparison.Ordinal)).GroupBy(p => p.Pack)
                .Select(g => $"{g.Key}: {string.Join(", ", g.GroupBy(p => p.Kind).OrderBy(k => k.Key).Select(k => $"{k.Count()} {k.Key}"))}").ToArray());
        Assert.IsTrue(ui.Any(p => p.Name == "bg_md7_config1"), "The settings screen's background, with its labels.");
        Assert.IsTrue(ui.Any(p => p.Name == "ta_md7_title01"), "A title button.");
        Assert.IsFalse(NnnPictures.ReadPacks(game).SelectMany(p => p.Pictures).Where(p => p.Name == "bg_ce_main01").Any(p => NnnPictures.IsInterface(p.Pack, p.Name, named)));
    }

    /// <summary>
    /// Every interface picture stored with a mask reads as the engine draws it. Its size is the header's, and the rows and
    /// columns its mask leaves empty at the edges are the header's margins, which the game's own tool worked out: they
    /// agree for all 179, so the rows are in the right order and the mask is in its place. Four pictures read the same as
    /// an independent Python probe of the packs (SHA-256 of their RGBA), the title logo has the colour the game drew, and
    /// the JPEG copyright line on the title screen has Windows' own JPEG decoder's colours (GDI+), give or take a step.
    /// </summary>
    [TestMethod]
    public void EveryInterfacePictureWithAMask_ReadsAsTheGameDrawsIt()
    {
        string game = GameOrSkip();
        IReadOnlySet<string> named = NnnPictures.NamedByTheInterface(game);
        var hashes = new Dictionary<string, string>();
        Core.Images.RgbaImage? copyright = null, logo = null;
        int count = 0;
        foreach (NnnPictures.PackPicture picture in NnnPictures.ReadPacks(game).SelectMany(p => p.Pictures)
                     .Where(p => p.Path.EndsWith(".dwq", StringComparison.Ordinal) && NnnPictures.IsInterface(p.Pack, p.Name, named)))
        {
            byte[] entry = ReadEntry(picture);
            GpkHeader header = GpkHeader.Read(entry);
            if (!header.IsMasked)
            {
                continue;
            }

            Core.Images.RgbaImage image = SystemNNNEngine.DwqPictures.Open(entry).Decode("picture");
            Assert.AreEqual((header.Width, header.Height), (image.Width, image.Height), picture.Name);
            Assert.AreEqual(header.Margins, EmptyEdges(image), $"{picture.Name}: the mask's empty edges are the header's margins.");
            count++;
            if (picture.Name is "ta_title_bt01" or "ta_dialogbt01" or "ta_title_pt18" or "ta_area_sym01")
            {
                hashes[picture.Name] = Convert.ToHexStringLower(SHA256.HashData(image.Pixels));
            }

            if (picture.Name == "ta_title_pt19")
            {
                copyright = image;
            }

            if (picture.Name == "ta_title_pt18")
            {
                logo = image;
            }
        }

        Assert.AreEqual(179, count);
        CollectionAssert.AreEquivalent(
            new[]
            {
                "ta_area_sym01: 3ab5b725df0a7382250fee15d078fb55ad8778c96db45f4911b21f7b061345f1",
                "ta_dialogbt01: 48042611f36ea43a87b65c86242254abf4195d665fbfed4cceabe20bd150e86b",
                "ta_title_bt01: 26996e0d42d7452ea58bff6da3f04f7826a804f67483b13d10881bab72460a6d",
                "ta_title_pt18: dde227c4a867edb066e61ba6334311ad32c9dcfd3e390eceab30974165598c1c",
            },
            hashes.Select(h => $"{h.Key}: {h.Value}").ToArray());

        // The title logo, a 24-bit BMP with a mask, is red: the game drew this pixel (187, 3, 37) under the title screen's
        // haze, at 460,94. Read in an ordinary BMP's order, it would be blue.
        Assert.IsNotNull(logo);
        int red = (83 * logo.Width + 426) * 4;
        CollectionAssert.AreEqual(new byte[] { 188, 0, 34, 255 }, logo.Pixels[red..(red + 4)], "ta_title_pt18 at 426,83.");

        Assert.IsNotNull(copyright);
        foreach ((int x, int y, int r, int g, int b, int a) in new[] { (0, 0, 120, 0, 1, 0), (20, 14, 136, 24, 23, 255), (130, 14, 158, 64, 64, 255), (200, 20, 126, 1, 0, 255) })
        {
            int at = (y * copyright.Width + x) * 4;
            byte[] pixel = copyright.Pixels[at..(at + 4)];
            Assert.IsTrue(
                Math.Abs(pixel[0] - r) <= 2 && Math.Abs(pixel[1] - g) <= 2 && Math.Abs(pixel[2] - b) <= 2 && pixel[3] == a,
                $"ta_title_pt19 at {x},{y}: {string.Join(" ", pixel)}, Windows' decoder {r} {g} {b}, the mask {a}.");
        }
    }

    /// <summary>
    /// The 16 plain BMPs of the interface, all 8-bit with a palette, read as the engine reads them: rows top first, though
    /// ten give a positive height, and opaque. They read the same as an independent Python probe of the packs (SHA-256 of
    /// their RGBA), whose PNGs show them upright: the words of <c>old</c> and <c>bad</c>, the heart and drop of
    /// <c>spfont24</c>. Read bottom first, as an image editor reads a BMP of positive height, they'd be upside down.
    /// </summary>
    [TestMethod]
    public void EveryInterfacePlainBmp_ReadsUpright()
    {
        string game = GameOrSkip();
        IReadOnlySet<string> named = NnnPictures.NamedByTheInterface(game);
        var read = new Dictionary<string, Core.Images.RgbaImage>();
        foreach (NnnPictures.PackPicture picture in NnnPictures.ReadPacks(game).SelectMany(p => p.Pictures)
                     .Where(p => p.Kind == GpkKind.Bmp && NnnPictures.IsInterface(p.Pack, p.Name, named)))
        {
            Assert.AreEqual($"dwq/sys0.gpk/{picture.Name}.dwq", picture.Path);
            Core.Images.RgbaImage image = SystemNNNEngine.DwqPictures.Open(ReadEntry(picture)).Decode("picture");
            Assert.IsTrue(image.Pixels.Where((_, i) => i % 4 == 3).All(a => a == 255), $"{picture.Name} is opaque.");
            read[picture.Name] = image;
        }

        CollectionAssert.AreEquivalent(
            new[]
            {
                "area_effect01: 976x130", "area_effect02: 976x130", "area_effect03: 976x130", "area_effect04: 976x130",
                "area_effect05: 976x130", "area_effect06: 976x130", "bad: 132x100", "eff_saku: 160x56", "eff_snow: 256x192",
                "error: 132x100", "kirakira: 64x64", "old: 132x100", "spfont: 458x44", "spfont24: 550x48", "w640x32: 640x32",
                "w640x480: 640x480",
            },
            read.Select(p => $"{p.Key}: {p.Value.Width}x{p.Value.Height}").ToArray());
        string[] probed =
        [
            "area_effect01: 5f888efe7f6e18ef079c537c2a7a69e2fedec42d64294b313d11bf52db61dbe0",
            "bad: d0cdb1baa138a0bd144b99bb9eb73996b6a0b6e98760b3b10ea817a220387928",
            "old: 0ef0ffbed14f74ee5f8d8aae59a95ad5a64725840ddfbe1bb8688a7c0f9ada60",
            "spfont24: 887d6889c71b9240750c1cf259cd2020a677723a25249ee7cd39b04e5e85f503",
            "w640x480: e6c19fe014657a5de91ba59e1b1a066cc912248f8ccb49a996b3d420316d9276",
        ];
        CollectionAssert.AreEquivalent(
            probed,
            probed.Select(p => p[..p.IndexOf(':', StringComparison.Ordinal)]).Select(n => $"{n}: {Convert.ToHexStringLower(SHA256.HashData(read[n].Pixels))}").ToArray());

        // old: magenta, with the dark red band of "Old Data" below the middle; upside down, the band would be above it.
        Core.Images.RgbaImage old = read["old"];
        byte[] Pixel(int x, int y) => old.Pixels.AsSpan((y * old.Width + x) * 4, 4).ToArray();
        CollectionAssert.AreEqual(new byte[] { 255, 0, 255, 255 }, Pixel(66, 30));
        CollectionAssert.AreEqual(new byte[] { 166, 0, 0, 255 }, Pixel(66, 70));
    }

    private static byte[] ReadEntry(NnnPictures.PackPicture picture)
    {
        byte[] entry = new byte[picture.Size];
        using FileStream pack = File.OpenRead(picture.Source);
        pack.Position = picture.DataOffset;
        pack.ReadExactly(entry);
        return entry;
    }

    /// <summary>The rows and columns at the edges with no opaque pixel: top, left, right, bottom.</summary>
    private static (int, int, int, int) EmptyEdges(Core.Images.RgbaImage image)
    {
        bool Shown(int x, int y) => image.Pixels[(y * image.Width + x) * 4 + 3] != 0;
        bool RowShown(int y) => Enumerable.Range(0, image.Width).Any(x => Shown(x, y));
        bool ColumnShown(int x) => Enumerable.Range(0, image.Height).Any(y => Shown(x, y));
        int top = Enumerable.Range(0, image.Height).First(RowShown);
        int bottom = image.Height - 1 - Enumerable.Range(0, image.Height).Last(RowShown);
        int left = Enumerable.Range(0, image.Width).First(ColumnShown);
        int right = image.Width - 1 - Enumerable.Range(0, image.Width).Last(ColumnShown);
        return (top, left, right, bottom);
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
