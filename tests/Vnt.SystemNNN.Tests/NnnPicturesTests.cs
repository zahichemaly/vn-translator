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
                "dwq/sys0.gpk/title.png", "dwq/sys0.gpk/notice.jpg", "dwq/sys0.gpk/effect.bmp",
            },
            reader.Entries.Select(e => e.Path).ToArray(),
            "The picture with a mask isn't offered: vnt can't read it yet.");
        using var bmp = new MemoryStream();
        reader.ExtractAsync(reader.Entries.Single(e => e.Path == "dwq/sys0.gpk/effect.bmp"), bmp, CancellationToken.None).GetAwaiter().GetResult();
        CollectionAssert.AreEqual(Effect, bmp.ToArray());
        Assert.AreEqual(Title.Length, reader.Entries.Single(e => e.Path == "dwq/sys0.gpk/title.png").Size);
    }

    [TestMethod]
    public void TheInterface_IsTheSystemPack_AndThePicturesTheSettingsAndBackScriptsName()
    {
        var engine = new SystemNNNEngine();

        Assert.IsTrue(engine.IsUiImage(_game, "dwq/sys0.gpk/title.png"));
        Assert.IsTrue(engine.IsUiImage(_game, "dwq/sys0.gpk/effect.bmp"), "Every picture of the system pack.");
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
        StringAssert.Contains(rows, "Interface: 6 pictures in bg0, sys0; 5 to edit");
        Assert.IsTrue(report.Findings.Any(f => f.StartsWith("1 interface picture is stored with a mask", StringComparison.Ordinal)), string.Join("\n", report.Findings));
    }
}
