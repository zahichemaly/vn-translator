using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core.Images;
using Vnt.Testing;

namespace Vnt.Cli.Tests;

/// <summary>
/// Interface pictures inside a file in the engine's own image format (the fake engine's <c>.fakesheet</c>, standing
/// in for Shiina Rio's <c>.S25</c>): offered as one PNG each, compared by their pixels, and written back into a copy of
/// the file by <c>repack</c>.
/// </summary>
[TestClass]
public sealed class EnginePicturesTests
{
    private const string Sheet = "ui/menu.fakesheet";

    private static void AssertMentions(string text, string expected) =>
        Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), $"Expected '{expected}' in:\n{text}");

    private static RgbaImage Start => FakeSheetFormat.Solid(4, 2, 10);

    private static RgbaImage Quit => FakeSheetFormat.Solid(3, 1, 20, alpha: 128);

    /// <summary>The fake game with a sheet of two interface pictures, and one outside the interface folder.</summary>
    private static string CreateGame(TestCli cli)
    {
        string game = FakeGame.Create(cli.Temp);
        FakeGame.AddToArchive(Path.Combine(game, "data.fakearc"), new()
        {
            [Sheet] = FakeSheetFormat.Write([("start", Start), ("quit", Quit)]),
            ["art/cg.fakesheet"] = FakeSheetFormat.Write([("cg", Start)]),
        });
        return game;
    }

    private static string Copy(string project, string picture) =>
        Path.Combine(project, "translation", "images", "ui", "menu.fakesheet", picture + ".png");

    private static RgbaImage Painted(RgbaImage picture, byte red)
    {
        var copy = new RgbaImage(picture.Width, picture.Height, (byte[])picture.Pixels.Clone());
        (copy.Pixels[0], copy.Pixels[3]) = (red, 255);
        return copy;
    }

    [TestMethod]
    public async Task EditedPicture_GoesFromExportThroughImportBackIntoItsFile()
    {
        using var cli = new TestCli(new FakeEngine { UiImageFolder = "ui" });
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", CreateGame(cli));

        CliResult unpack = await cli.RunOkAsync("unpack");
        AssertMentions(unpack.Out, "Found 2 interface images to edit");
        Assert.IsTrue(File.Exists(Path.Combine(project, "raw", "ui", "menu.fakesheet")), "The game's file is kept as it is.");
        string original = Path.Combine(project, "store", "originals", "ui", "menu.fakesheet", "start.png");
        Assert.IsTrue(Png.Decode(File.ReadAllBytes(original)).LooksLike(Start), "Each picture's original is a PNG.");
        StringAssert.Contains(File.ReadAllText(Path.Combine(project, "store", "images.json")), "\"container\": \"ui/menu.fakesheet\"");

        AssertMentions((await cli.RunOkAsync("export")).Out, "Interface images: 0 of 2 edited in ");
        CollectionAssert.AreEqual(File.ReadAllBytes(original), File.ReadAllBytes(Copy(project, "start")), "Export copies the PNG.");

        RgbaImage english = Painted(Start, 200);
        File.WriteAllBytes(Copy(project, "start"), Png.Encode(english));
        AssertMentions((await cli.RunOkAsync("status")).Out, "Interface images: 1 of 2 edited.");
        AssertMentions((await cli.RunOkAsync("import")).Out, "Interface images: 1 of 2 edited.");
        AssertMentions((await cli.RunOkAsync("validate")).Out, "Checked 0 translated lines and 1 edited image: 0 errors, 0 warnings.");

        CliResult repack = await cli.RunOkAsync("repack");
        AssertMentions(repack.Out, "Added 1 edited interface image.");
        string patch = Path.Combine(project, "build", "patch2.fakearc");
        CollectionAssert.AreEqual(new[] { Sheet }, FakeGame.ReadArchive(patch).Keys.ToList(), "The file goes into the patch, not the PNG.");
        List<(string Name, RgbaImage Picture)> patched = FakeSheetFormat.Read(FakeGame.ReadArchiveFile(patch, Sheet));
        CollectionAssert.AreEqual(new[] { "start", "quit" }, patched.Select(p => p.Name).ToList());
        Assert.IsTrue(patched[0].Picture.LooksLike(english), "The edited picture is in the file.");
        Assert.IsTrue(patched[1].Picture.LooksLike(Quit), "The other picture is as it was.");
    }

    [TestMethod]
    public async Task APictureTheFormatOffersBesideItsFile_GoesBackIntoThatFile()
    {
        using var cli = new TestCli(new FakeEngine { UiImageFolder = "ui" });
        string project = cli.ProjectDirectory("Some Game");
        string game = FakeGame.Create(cli.Temp);
        FakeGame.AddToArchive(Path.Combine(game, "data.fakearc"), new()
        {
            ["ui/title.fakepic"] = FakeSheetFormat.Write([("picture", Start)]),
        });
        await cli.RunOkAsync("init", game);

        AssertMentions((await cli.RunOkAsync("unpack")).Out, "Found 1 interface image to edit");
        Assert.IsTrue(File.Exists(Path.Combine(project, "store", "originals", "ui", "title.png")), "The picture is beside its file, not in a folder named after it.");
        StringAssert.Contains(File.ReadAllText(Path.Combine(project, "store", "images.json")), "\"container\": \"ui/title.fakepic\"");

        await cli.RunOkAsync("export");
        string copy = Path.Combine(project, "translation", "images", "ui", "title.png");
        RgbaImage english = Painted(Start, 200);
        File.WriteAllBytes(copy, Png.Encode(english));
        AssertMentions((await cli.RunOkAsync("import")).Out, "Interface images: 1 of 1 edited.");
        AssertMentions((await cli.RunOkAsync("validate")).Out, "Checked 0 translated lines and 1 edited image: 0 errors, 0 warnings.");

        AssertMentions((await cli.RunOkAsync("repack")).Out, "Added 1 edited interface image.");
        string patch = Path.Combine(project, "build", "patch2.fakearc");
        CollectionAssert.AreEqual(new[] { "ui/title.fakepic" }, FakeGame.ReadArchive(patch).Keys.ToList(), "The file goes into the patch, not the PNG.");
        Assert.IsTrue(FakeSheetFormat.Read(FakeGame.ReadArchiveFile(patch, "ui/title.fakepic")).Single().Picture.LooksLike(english));
    }

    [TestMethod]
    public async Task ACopySavedAgainWithTheSamePixels_IsNotEdited()
    {
        using var cli = new TestCli(new FakeEngine { UiImageFolder = "ui" });
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", CreateGame(cli));
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");

        // An image editor saved the picture again without changing it: other bytes, the same pixels.
        File.WriteAllBytes(Copy(project, "quit"), [.. Png.Encode(Quit), 0]);

        AssertMentions((await cli.RunOkAsync("export")).Out, "Interface images: 0 of 2 edited in ");
        AssertMentions((await cli.RunOkAsync("status")).Out, "Interface images: 0 of 2 edited.");
        AssertMentions((await cli.RunOkAsync("import")).Out, "Interface images: 0 of 2 edited.");
        AssertMentions((await cli.RunAsync("repack")).Err, "Nothing to repack");
    }

    [TestMethod]
    public async Task ACopyVntCantRead_IsRefused()
    {
        using var cli = new TestCli(new FakeEngine { UiImageFolder = "ui" });
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", CreateGame(cli));
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");

        // A PNG header with damaged picture data.
        byte[] damaged = Png.Encode(Painted(Start, 1));
        damaged.AsSpan(41, 8).Fill(0xFF);
        File.WriteAllBytes(Copy(project, "start"), damaged);

        CliResult validate = await cli.RunAsync("validate");
        Assert.AreEqual(ExitCodes.Error, validate.Code);
        AssertMentions(validate.Out, "error: images/ui/menu.fakesheet/start.png: vnt can't read it (the PNG file's picture data is damaged); save it again as an ordinary PNG");

        CliResult import = await cli.RunOkAsync("import");
        AssertMentions(import.Err, "images/ui/menu.fakesheet/start.png: vnt can't read it");
        AssertMentions(import.Out, "Interface images: 0 of 2 edited.");
    }

    [TestMethod]
    public async Task UnpackAgain_KeepsEditedPictures_UnlessTheGameChangedThem()
    {
        using var cli = new TestCli(new FakeEngine { UiImageFolder = "ui" });
        string game = CreateGame(cli);
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        File.WriteAllBytes(Copy(project, "start"), Png.Encode(Painted(Start, 200)));
        File.WriteAllBytes(Copy(project, "quit"), Png.Encode(Painted(Quit, 200)));
        await cli.RunOkAsync("import");

        // A game update changes the quit picture only.
        FakeGame.AddToArchive(Path.Combine(game, "patch.fakearc"), new()
        {
            [Sheet] = FakeSheetFormat.Write([("start", Start), ("quit", FakeSheetFormat.Solid(3, 1, 30))]),
        });
        CliResult unpack = await cli.RunOkAsync("unpack");

        AssertMentions(unpack.Out, "Kept 1 imported image.");
        AssertMentions(unpack.Err, "The game's 1 image changed since your edited copy was imported, for example ui/menu.fakesheet/quit.png.");
        Assert.IsTrue(File.Exists(Path.Combine(project, "store", "images", "ui", "menu.fakesheet", "start.png")));
        Assert.IsFalse(File.Exists(Path.Combine(project, "store", "images", "ui", "menu.fakesheet", "quit.png")));
    }

    [TestMethod]
    public async Task AFileWithADamagedPicture_IsLeftOutWithAWarning()
    {
        using var cli = new TestCli(new FakeEngine { UiImageFolder = "ui" });
        string game = FakeGame.Create(cli.Temp);
        FakeGame.AddToArchive(Path.Combine(game, "data.fakearc"), new()
        {
            [Sheet] = FakeSheetFormat.Write([("start", Start), ("quit", Quit)]),
            ["ui/broken.fakesheet"] = FakeSheetFormat.Write([("fine", Start), ("damaged", Quit)]),
        });
        await cli.RunOkAsync("init", game);

        CliResult unpack = await cli.RunOkAsync("unpack");

        AssertMentions(unpack.Out, "Found 2 interface images to edit");
        AssertMentions(unpack.Err, "Left out the pictures in 1 image file vnt couldn't read, for example ui/broken.fakesheet: its picture 'damaged' is damaged.");
    }
}
