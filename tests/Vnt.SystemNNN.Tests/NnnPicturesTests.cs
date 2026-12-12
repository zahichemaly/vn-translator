using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.SystemNNN.Gpk;

namespace Vnt.SystemNNN.Tests;

/// <summary>
/// The picture packs of a small game folder: a system pack, a pack of backgrounds, a settings file and the back script
/// it names. Each pack is a folder of pictures in the game folder's file list, the interface is the system pack and
/// what the settings and the back script name, and a patch rebuilds a pack with its index.
/// </summary>
[TestClass]
public sealed class NnnPicturesTests
{
    private static readonly byte[] Title = GpkBuilder.PngFile();
    private static readonly byte[] Effect = GpkBuilder.BmpFile();

    private string _game = "";

    [TestInitialize]
    public void CreateGame()
    {
        _game = Directory.CreateTempSubdirectory("vnt-nnn-").FullName;
        Directory.CreateDirectory(Path.Combine(_game, "spt"));
        Directory.CreateDirectory(Path.Combine(_game, "init2"));
        File.WriteAllBytes(Path.Combine(_game, "spt", "a01.spt"), new SptBuilder { Texts = { "朝だ。\r\n" }, Symbols = { "x" } }.Build());
        File.WriteAllBytes(
            Path.Combine(_game, "spt", "back.spt"), new SptBuilder { Texts = { "x\r\n" }, Symbols = { "背景", "bg_config", "ta_logo" } }.Build());
        File.WriteAllBytes(
            Path.Combine(_game, "init2", "config.fxf"),
            NnnText.Scramble(Encoding.ASCII.GetBytes("backScriptName back\r\n\tbuttonFileName ta_button\r\nfilename1 sys\\bg_warning\r\n")));
        File.WriteAllText(Path.Combine(_game, "bloodv7.exe"), "");
        new GpkBuilder().Png("title", Title).Jpeg("notice", GpkBuilder.JpegFile()).Bmp("effect", Effect).Masked("button").WriteTo(_game, "sys0");
        new GpkBuilder().Png("bg_config", GpkBuilder.PngFile(8, 6)).Png("bg_story", GpkBuilder.PngFile()).Jpeg("bg_warning", GpkBuilder.JpegFile()).WriteTo(_game, "bg0");
    }

    [TestCleanup]
    public void DeleteGame() => Directory.Delete(_game, recursive: true);

    private string Dwq(string name) => Path.Combine(_game, "dwq", name);

    [TestMethod]
    public void ThePacks_AreFoldersOfPictures_InTheGamesFileList()
    {
        using IArchiveReader reader = new SystemNNNEngine().Archive!.Open(_game);

        CollectionAssert.AreEqual(
            new[]
            {
                "spt/a01.spt", "spt/back.spt", "init2/config.fxf",
                "dwq/bg0.gpk/bg_config.png", "dwq/bg0.gpk/bg_story.png", "dwq/bg0.gpk/bg_warning.jpg",
                "dwq/sys0.gpk/title.png", "dwq/sys0.gpk/notice.jpg", "dwq/sys0.gpk/effect.dwq", "dwq/sys0.gpk/button.dwq",
            },
            reader.Entries.Select(e => e.Path).ToArray(),
            "The BMP and the picture with a mask are their whole entries, which the image hook reads.");
        byte[] Extract(string path)
        {
            using var file = new MemoryStream();
            reader.ExtractAsync(reader.Entries.Single(e => e.Path == path), file, CancellationToken.None).GetAwaiter().GetResult();
            return file.ToArray();
        }

        Assert.AreEqual(Title.Length, reader.Entries.Single(e => e.Path == "dwq/sys0.gpk/title.png").Size);
        byte[] pack = File.ReadAllBytes(Dwq("sys0.gpk"));
        GpkPack index = GpkPack.Read(File.ReadAllBytes(Dwq("sys0.gtb")), pack.Length);
        foreach (string name in new[] { "effect", "button" })
        {
            GpkEntry entry = index.Entries.Single(e => e.Name == name);
            CollectionAssert.AreEqual(pack.AsSpan((int)entry.Offset, (int)entry.Length).ToArray(), Extract($"dwq/sys0.gpk/{name}.dwq"));
        }

        CollectionAssert.AreEqual(Effect, Extract("dwq/sys0.gpk/effect.dwq")[GpkHeader.Size..]);
    }

    [TestMethod]
    public void TheInterface_IsTheSystemPack_AndThePicturesTheSettingsAndBackScriptsName()
    {
        var engine = new SystemNNNEngine();

        Assert.IsTrue(engine.IsUiImage(_game, "dwq/sys0.gpk/title.png"));
        Assert.IsTrue(engine.IsUiImage(_game, "dwq/sys0.gpk/effect.dwq"), "Every picture of the system pack, a BMP for the image hook.");
        Assert.IsTrue(engine.IsUiImage(_game, "dwq/sys0.gpk/button.dwq"), "One with a mask, for the image hook.");
        Assert.IsTrue(engine.IsUiImage(_game, "dwq/bg0.gpk/bg_config.png"), "The back script draws it.");
        Assert.IsTrue(engine.IsUiImage(_game, "dwq/bg0.gpk/bg_warning.jpg"), "A settings file names it, in sys\\.");
        Assert.IsFalse(engine.IsUiImage(_game, "dwq/bg0.gpk/bg_story.png"), "Story art.");
        Assert.IsFalse(engine.IsUiImage(null, "dwq/sys0.gpk/title.png"), "Files from a folder can't be told apart.");
        Assert.IsFalse(engine.IsUiImage(_game, "spt/a01.spt"));
        CollectionAssert.IsSubsetOf(new[] { "ta_button", "bg_warning", "bg_config", "ta_logo" }, NnnPictures.NamedByTheInterface(_game).ToArray());
    }

    [TestMethod]
    public void EachEditedPicture_GoesIntoItsPack()
    {
        IReadOnlyDictionary<string, string> archives = new SystemNNNEngine().AssignPatchArchives(
            _game, ["dwq/sys0.gpk/title.png", "dwq/sys0.gpk/notice.jpg", "dwq/bg0.gpk/bg_config.png", "spt/a01.spt"]);

        Assert.AreEqual("dwq/sys0.gpk", archives["dwq/sys0.gpk/title.png"]);
        Assert.AreEqual("dwq/sys0.gpk", archives["dwq/sys0.gpk/notice.jpg"]);
        Assert.AreEqual("dwq/bg0.gpk", archives["dwq/bg0.gpk/bg_config.png"]);
        Assert.AreEqual("spt/a01.spt", archives["spt/a01.spt"]);
        Assert.IsNull(NnnPictures.PackOf("dwq/sys0.gpk"));
        Assert.IsNull(NnnPictures.PackOf("spt/sys0.gpk/title.png"));
    }

    [TestMethod]
    public async Task APatch_RebuildsThePackWithItsEditedPictures_AndItsIndex()
    {
        string build = Path.Combine(_game, "build", "dwq");
        Directory.CreateDirectory(build);
        string png = Path.Combine(_game, "title.png");
        byte[] edited = GpkBuilder.PngFile(30, 9, red: 1);
        File.WriteAllBytes(png, edited);
        string jpg = Path.Combine(_game, "notice.jpg");
        byte[] editedJpeg = GpkBuilder.JpegFile(40, 20);
        File.WriteAllBytes(jpg, editedJpeg);

        ArchiveBuildResult result = await new SystemNNNEngine().Archive!.BuildAsync(
            Path.Combine(build, "sys0.gpk"),
            [new PackFile("dwq/sys0.gpk/title.png", png), new PackFile("dwq/sys0.gpk/notice.jpg", jpg)],
            Dwq("sys0.gpk"), _game, CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "sys0.gtb" }, result.Companions!.ToArray());
        byte[] pack = File.ReadAllBytes(Path.Combine(build, "sys0.gpk"));
        GpkPack rebuilt = GpkPack.Read(File.ReadAllBytes(Path.Combine(build, "sys0.gtb")), pack.Length);
        byte[] Entry(string name)
        {
            GpkEntry entry = rebuilt.Entries.Single(e => e.Name == name);
            return pack.AsSpan((int)entry.Offset, (int)entry.Length).ToArray();
        }

        GpkHeader header = GpkHeader.Read(Entry("title"));
        Assert.AreEqual((GpkKind.Png, edited.Length, 30, 9), (header.Kind, header.DataSize, header.Width, header.Height));
        CollectionAssert.AreEqual(edited, Entry("title")[GpkHeader.Size..]);
        CollectionAssert.AreEqual(editedJpeg, Entry("notice")[GpkHeader.Size..]);
        Assert.AreEqual(GpkKind.Jpeg, GpkHeader.Read(Entry("notice")).Kind, "A picture keeps its format.");

        byte[] original = File.ReadAllBytes(Dwq("sys0.gpk"));
        GpkPack before = GpkPack.Read(File.ReadAllBytes(Dwq("sys0.gtb")), original.Length);
        foreach (string name in new[] { "effect", "button" })
        {
            GpkEntry entry = before.Entries.Single(e => e.Name == name);
            CollectionAssert.AreEqual(original.AsSpan((int)entry.Offset, (int)entry.Length).ToArray(), Entry(name), $"{name} is as it was.");
        }
    }

    [TestMethod]
    public async Task AnEditedPictureWithAMask_GoesIntoItsPack_AsAPngEntry()
    {
        string build = Path.Combine(_game, "build", "dwq");
        Directory.CreateDirectory(build);
        var edited = new Core.Images.RgbaImage(12, 5, [.. Enumerable.Range(0, 60).SelectMany(i => new byte[] { 9, (byte)i, 9, (byte)(i * 4) })]);
        byte[] original = File.ReadAllBytes(Dwq("sys0.gpk"));
        GpkPack before = GpkPack.Read(File.ReadAllBytes(Dwq("sys0.gtb")), original.Length);
        GpkEntry button = before.Entries.Single(e => e.Name == "button");

        // What repack does: the image hook writes the entry that takes the picture's place, and the pack takes it whole.
        Core.Images.IImageContainer container = SystemNNNEngine.DwqPictures.Open(original.AsSpan((int)button.Offset, (int)button.Length).ToArray());
        string dwq = Path.Combine(_game, "button.dwq");
        File.WriteAllBytes(dwq, container.Replace(new Dictionary<string, Core.Images.RgbaImage> { [container.Pictures[0]] = edited }));
        await new SystemNNNEngine().Archive!.BuildAsync(
            Path.Combine(build, "sys0.gpk"), [new PackFile("dwq/sys0.gpk/button.dwq", dwq)], Dwq("sys0.gpk"), _game, CancellationToken.None);

        byte[] pack = File.ReadAllBytes(Path.Combine(build, "sys0.gpk"));
        GpkPack rebuilt = GpkPack.Read(File.ReadAllBytes(Path.Combine(build, "sys0.gtb")), pack.Length);
        GpkEntry entry = rebuilt.Entries.Single(e => e.Name == "button");
        GpkHeader header = GpkHeader.Read(pack.AsSpan((int)entry.Offset));
        Assert.AreEqual((GpkKind.Png, 12, 5), (header.Kind, header.Width, header.Height));
        CollectionAssert.AreEqual(
            edited.Pixels, Core.Images.Png.Decode(pack.AsSpan((int)entry.Offset + GpkHeader.Size, header.DataSize)).Pixels, "The PNG, its alpha the mask.");
        foreach (string name in new[] { "title", "notice", "effect" })
        {
            GpkEntry was = before.Entries.Single(e => e.Name == name), now = rebuilt.Entries.Single(e => e.Name == name);
            CollectionAssert.AreEqual(original.AsSpan((int)was.Offset, (int)was.Length).ToArray(), pack.AsSpan((int)now.Offset, (int)now.Length).ToArray(), $"{name} is as it was.");
        }
    }

    [TestMethod]
    public async Task AnEditedBmp_GoesIntoItsPack_AsABmpEntry()
    {
        string build = Path.Combine(_game, "build", "dwq");
        Directory.CreateDirectory(build);
        var edited = new Core.Images.RgbaImage(5, 2, [.. Enumerable.Range(0, 10).SelectMany(i => new byte[] { 250, (byte)(i * 20), 3, 255 })]);
        byte[] original = File.ReadAllBytes(Dwq("sys0.gpk"));
        GpkEntry effect = GpkPack.Read(File.ReadAllBytes(Dwq("sys0.gtb")), original.Length).Entries.Single(e => e.Name == "effect");

        Core.Images.IImageContainer container = SystemNNNEngine.DwqPictures.Open(original.AsSpan((int)effect.Offset, (int)effect.Length).ToArray());
        string dwq = Path.Combine(_game, "effect.dwq");
        File.WriteAllBytes(dwq, container.Replace(new Dictionary<string, Core.Images.RgbaImage> { [container.Pictures[0]] = edited }));
        await new SystemNNNEngine().Archive!.BuildAsync(
            Path.Combine(build, "sys0.gpk"), [new PackFile("dwq/sys0.gpk/effect.dwq", dwq)], Dwq("sys0.gpk"), _game, CancellationToken.None);

        byte[] pack = File.ReadAllBytes(Path.Combine(build, "sys0.gpk"));
        GpkEntry entry = GpkPack.Read(File.ReadAllBytes(Path.Combine(build, "sys0.gtb")), pack.Length).Entries.Single(e => e.Name == "effect");
        byte[] rebuilt = pack.AsSpan((int)entry.Offset, (int)entry.Length).ToArray();
        CollectionAssert.AreEqual(GpkBuilder.BmpNoteHeader(), rebuilt[..GpkHeader.Size], "The game's note stays.");
        CollectionAssert.AreEqual(edited.Pixels, DwqPicture.Decode(rebuilt).Pixels);
    }

    [TestMethod]
    public async Task APatch_TakesAPictureOnlyInTheFormatItsStoredIn()
    {
        string jpg = Path.Combine(_game, "title.png");
        File.WriteAllBytes(jpg, GpkBuilder.JpegFile());
        IArchiveFormat archive = new SystemNNNEngine().Archive!;
        string output = Path.Combine(_game, "sys0.gpk");

        VntException wrong = await Assert.ThrowsExactlyAsync<VntException>(() =>
            archive.BuildAsync(output, [new PackFile("dwq/sys0.gpk/title.png", jpg)], Dwq("sys0.gpk"), _game, CancellationToken.None));
        StringAssert.Contains(wrong.Message, "isn't a PNG file");
        VntException missing = await Assert.ThrowsExactlyAsync<VntException>(() =>
            archive.BuildAsync(output, [new PackFile("dwq/sys0.gpk/nothing.png", jpg)], Dwq("sys0.gpk"), _game, CancellationToken.None));
        StringAssert.Contains(missing.Message, "has no picture named nothing");
        VntException masked = await Assert.ThrowsExactlyAsync<VntException>(() =>
            archive.BuildAsync(output, [new PackFile("dwq/sys0.gpk/button.png", jpg)], Dwq("sys0.gpk"), _game, CancellationToken.None));
        StringAssert.Contains(masked.Message, "doesn't store button as a PNG file");
        VntException notMasked = await Assert.ThrowsExactlyAsync<VntException>(() =>
            archive.BuildAsync(output, [new PackFile("dwq/sys0.gpk/title.dwq", jpg)], Dwq("sys0.gpk"), _game, CancellationToken.None));
        StringAssert.Contains(notMasked.Message, "doesn't store title as a DWQ file");
        VntException bmp = await Assert.ThrowsExactlyAsync<VntException>(() =>
            archive.BuildAsync(output, [new PackFile("dwq/sys0.gpk/effect.bmp", jpg)], Dwq("sys0.gpk"), _game, CancellationToken.None));
        StringAssert.Contains(bmp.Message, "doesn't store effect as a BMP file");

        // An entry for the picture with a mask whose header doesn't match its PNG, or that isn't an entry at all.
        string dwq = Path.Combine(_game, "button.dwq");
        byte[] png = GpkBuilder.PngFile(4, 4);
        File.WriteAllBytes(dwq, [.. GpkBuilder.Header("PNG", "8A", png.Length, 5, 4), .. png]);
        VntException mismatched = await Assert.ThrowsExactlyAsync<VntException>(() =>
            archive.BuildAsync(output, [new PackFile("dwq/sys0.gpk/button.dwq", dwq)], Dwq("sys0.gpk"), _game, CancellationToken.None));
        StringAssert.Contains(mismatched.Message, "whose header doesn't match its PNG");
        File.WriteAllBytes(dwq, png);
        VntException junk = await Assert.ThrowsExactlyAsync<VntException>(() =>
            archive.BuildAsync(output, [new PackFile("dwq/sys0.gpk/button.dwq", dwq)], Dwq("sys0.gpk"), _game, CancellationToken.None));
        StringAssert.Contains(junk.Message, "isn't a picture entry");

        // A BMP entry for the BMP whose BMP is cut short.
        string effect = Path.Combine(_game, "effect.dwq");
        File.WriteAllBytes(effect, [.. GpkBuilder.BmpNoteHeader(), .. Effect[..^2]]);
        VntException cut = await Assert.ThrowsExactlyAsync<VntException>(() =>
            archive.BuildAsync(output, [new PackFile("dwq/sys0.gpk/effect.dwq", effect)], Dwq("sys0.gpk"), _game, CancellationToken.None));
        StringAssert.Contains(cut.Message, "is a BMP entry vnt can't read back: its picture is cut short");
    }

    [TestMethod]
    public async Task WhileAPatchIsInstalled_ThePacksAreReadFromTheirOriginals()
    {
        foreach (string file in new[] { "sys0.gpk", "sys0.gtb" })
        {
            File.Move(Dwq(file), Dwq(file + ".BAK"));
            File.WriteAllText(Dwq(file), "the patch's");
        }

        using IArchiveReader reader = new SystemNNNEngine().Archive!.Open(_game);
        var title = (NnnPictures.PackPicture)reader.Entries.Single(e => e.Path == "dwq/sys0.gpk/title.png");
        Assert.AreEqual(Dwq("sys0.gpk.BAK"), title.Source);

        string png = Path.Combine(_game, "title.png");
        File.WriteAllBytes(png, GpkBuilder.PngFile(5, 5));
        string output = Path.Combine(_game, "out.gpk");
        await new SystemNNNEngine().Archive!.BuildAsync(
            output, [new PackFile("dwq/sys0.gpk/title.png", png)], Dwq("sys0.gpk.BAK"), _game, CancellationToken.None);
        Assert.AreEqual(4, GpkPack.Read(File.ReadAllBytes(Path.Combine(_game, "sys0.gtb")), new FileInfo(output).Length).Entries.Count);
    }

    [TestMethod]
    public async Task Inspect_ReportsThePacksAndTheInterfacePictures()
    {
        InspectionReport report = await new SystemNNNEngine().InspectAsync(_game, null, CancellationToken.None);

        string rows = string.Join("\n", report.Sections.SelectMany(s => s.Rows).Select(r => $"{r.Label}: {r.Value}"));
        StringAssert.Contains(rows, "Picture packs: 2 in dwq (.gtb and .gpk), with 7 pictures");
        StringAssert.Contains(rows, "Kinds: 3 PNG, 2 JPEG, 1 BMP, 1 packed BMP with a mask");
        StringAssert.Contains(rows, "Interface: 6 pictures in bg0, sys0; 6 to edit");
        Assert.IsTrue(
            report.Findings.Any(f =>
                f.StartsWith("2 interface pictures are stored in the engine's own ways: 1 with a mask", StringComparison.Ordinal)
                && f.Contains("and 1 as a plain BMP,", StringComparison.Ordinal)
                && f.Contains("offers each as a PNG", StringComparison.Ordinal)),
            string.Join("\n", report.Findings));
        Assert.IsFalse(report.Findings.Any(f => f.Contains("doesn't know", StringComparison.Ordinal)), "Every kind is known.");
    }
}
