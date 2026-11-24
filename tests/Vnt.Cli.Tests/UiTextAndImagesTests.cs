using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Testing;

namespace Vnt.Cli.Tests;

/// <summary>
/// Interface images through the whole pipeline (unpack, export, editing, import, status, validate, repack), and the
/// interface lines unpack leaves out (dev-docs/UI-TEXT-AND-IMAGES.md).
/// </summary>
[TestClass]
public sealed class UiTextAndImagesTests
{
    private const string Title = "ui/title.png";
    private const string Dialog = "ui/dialog.png";

    private static void AssertMentions(string text, string expected) =>
        Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), $"Expected '{expected}' in:\n{text}");

    /// <summary>The fake game plus two interface images and a CG, which isn't one.</summary>
    private static string CreateGame(TestCli cli)
    {
        string game = FakeGame.Create(cli.Temp);
        FakeGame.AddToArchive(Path.Combine(game, "data.fakearc"), new()
        {
            [Title] = TestImages.Png(91, 91, 1),
            [Dialog] = TestImages.Png(337, 43, 2),
            ["art/cg.png"] = TestImages.Png(1280, 720, 3),
        });
        return game;
    }

    private static string Edited(string project, string image) =>
        Path.Combine(project, "translation", "images", image.Replace('/', Path.DirectorySeparatorChar));

    [TestMethod]
    public async Task EditedImage_GoesFromExportThroughImportIntoThePatch()
    {
        using var cli = new TestCli(new FakeEngine { UiImageFolder = "ui" });
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", CreateGame(cli));

        CliResult unpack = await cli.RunOkAsync("unpack");
        AssertMentions(unpack.Out, "Found 2 interface images to edit; 'vnt export' copies them for editing.");
        Assert.IsTrue(File.Exists(Path.Combine(project, "raw", "ui", "title.png")));
        Assert.IsFalse(File.Exists(Path.Combine(project, "raw", "art", "cg.png")), "Story art isn't extracted.");

        AssertMentions((await cli.RunOkAsync("export")).Out, "Interface images: 0 of 2 edited in ");
        CollectionAssert.AreEqual(TestImages.Png(91, 91, 1), File.ReadAllBytes(Edited(project, Title)), "Export copies the originals.");

        byte[] english = TestImages.Png(91, 91, 9);
        File.WriteAllBytes(Edited(project, Title), english);
        AssertMentions((await cli.RunOkAsync("export")).Out, "Interface images: 1 of 2 edited");
        CollectionAssert.AreEqual(english, File.ReadAllBytes(Edited(project, Title)), "Export never overwrites an edited copy.");
        AssertMentions((await cli.RunOkAsync("status")).Out, "Interface images: 1 of 2 edited.");

        CliResult import = await cli.RunOkAsync("import");
        AssertMentions(import.Out, "Interface images: 1 of 2 edited.");
        Assert.AreEqual("", import.Err);

        AssertMentions((await cli.RunOkAsync("validate")).Out, "Checked 0 translated lines and 1 edited image: 0 errors, 0 warnings.");

        CliResult repack = await cli.RunOkAsync("repack");
        AssertMentions(repack.Out, "Added 1 edited interface image.");
        Assert.IsFalse(repack.Out.Contains("Patched", StringComparison.Ordinal), "No script was translated.");
        string patch = Path.Combine(project, "build", "patch2.fakearc");
        CollectionAssert.AreEqual(new[] { Title }, FakeGame.ReadArchive(patch).Keys.ToList());
        CollectionAssert.AreEqual(english, FakeGame.ReadArchiveFile(patch, Title));
    }

    [TestMethod]
    public async Task ImageCopiedBackFromTheOriginal_LeavesThePatch()
    {
        using var cli = new TestCli(new FakeEngine { UiImageFolder = "ui" });
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", CreateGame(cli));
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        File.WriteAllBytes(Edited(project, Title), TestImages.Png(91, 91, 9));
        await cli.RunOkAsync("import");

        File.WriteAllBytes(Edited(project, Title), TestImages.Png(91, 91, 1));
        AssertMentions((await cli.RunOkAsync("import")).Out, "Interface images: 0 of 2 edited.");

        AssertMentions((await cli.RunAsync("repack")).Err, "Nothing to repack");
    }

    [TestMethod]
    public async Task ImageSavedInAnotherFormat_IsRefused_AndAnotherSizeIsAWarning()
    {
        using var cli = new TestCli(new FakeEngine { UiImageFolder = "ui" });
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", CreateGame(cli));
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        File.WriteAllBytes(Edited(project, Title), TestImages.Jpeg(91, 91));
        File.WriteAllBytes(Edited(project, Dialog), TestImages.Png(400, 43));
        cli.Temp.WriteFile(Path.Combine(project, "translation", "images", "ui", "new.png"), "an image the game doesn't have");

        CliResult validate = await cli.RunAsync("validate");
        Assert.AreEqual(ExitCodes.Error, validate.Code);
        AssertMentions(validate.Out, "error: images/ui/title.png: it's a JPEG file; save it as PNG, like the original");
        AssertMentions(validate.Out, "warning: images/ui/dialog.png: it's 400×43 but the original is 337×43");
        AssertMentions(validate.Out, "warning: images/ui/new.png: not one of the game's interface images");

        CliResult import = await cli.RunOkAsync("import");
        AssertMentions(import.Err, "warning: images/ui/title.png: it's a JPEG file; save it as PNG, like the original, so the game can read it. It wasn't imported.");
        AssertMentions(import.Err, "warning: images/ui/dialog.png: it's 400×43 but the original is 337×43");
        AssertMentions(import.Err, "warning: 1 image in images/ isn't one of the game's interface images, so it was ignored (for example 'ui/new.png')");
        AssertMentions(import.Out, "Interface images: 1 of 2 edited.");
        Assert.IsFalse(File.Exists(Path.Combine(project, "store", "images", "ui", "title.png")));
    }

    [TestMethod]
    public async Task UnpackAgain_KeepsImportedImages_UnlessTheGameChangedThem()
    {
        using var cli = new TestCli(new FakeEngine { UiImageFolder = "ui" });
        string game = CreateGame(cli);
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        File.WriteAllBytes(Edited(project, Title), TestImages.Png(91, 91, 9));
        File.WriteAllBytes(Edited(project, Dialog), TestImages.Png(337, 43, 9));
        await cli.RunOkAsync("import");

        // A game update replaces the dialog picture.
        FakeGame.AddToArchive(Path.Combine(game, "patch.fakearc"), new() { [Dialog] = TestImages.Png(337, 43, 7) });
        CliResult unpack = await cli.RunOkAsync("unpack");

        AssertMentions(unpack.Out, "Kept 1 imported image.");
        AssertMentions(unpack.Err, "The game's 1 image changed since your edited copy was imported, for example ui/dialog.png.");
        Assert.IsTrue(File.Exists(Path.Combine(project, "store", "images", "ui", "title.png")));
        Assert.IsFalse(File.Exists(Path.Combine(project, "store", "images", "ui", "dialog.png")));
    }

    [TestMethod]
    public async Task ImagesFromAPatchArchive_AreJudgedWhereTheGameFirstHasThem()
    {
        // KiriKiri patches are flat: the official patch stores the new title picture and a CG at its root.
        var engine = new FakeEngine { UiImageFolder = "ui", OverrideByFileName = true, FlattenPatchPaths = true };
        using var cli = new TestCli(engine);
        string game = CreateGame(cli);
        FakeGame.AddToArchive(Path.Combine(game, "patch.fakearc"), new()
        {
            ["title.png"] = TestImages.Png(91, 91, 5),
            ["cg.png"] = TestImages.Png(1280, 720, 5),
        });
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);

        AssertMentions((await cli.RunOkAsync("unpack")).Out, "Found 2 interface images to edit");
        Assert.IsTrue(File.Exists(Path.Combine(project, "raw", "title.png")), "The official patch's copy wins, as in the game.");
        Assert.IsFalse(File.Exists(Path.Combine(project, "raw", "cg.png")), "The CG's first copy is story art.");

        await cli.RunOkAsync("export");
        File.WriteAllBytes(Path.Combine(project, "translation", "images", "title.png"), TestImages.Png(91, 91, 9));
        await cli.RunOkAsync("import");
        await cli.RunOkAsync("repack");

        CollectionAssert.AreEqual(new[] { "title.png" }, FakeGame.ReadArchive(Path.Combine(project, "build", "patch2.fakearc")).Keys.ToList());
    }

    [TestMethod]
    public async Task UnpackFromFolder_FindsInterfaceImages()
    {
        using var cli = new TestCli(new FakeEngine { UiImageFolder = "ui" });
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        cli.Temp.WriteFile("extracted/scenario/ch09.fakescript", "ハル: さようなら\n");
        File.WriteAllBytes(cli.Temp.WriteFile("extracted/ui/menu.png", ""), TestImages.Png(10, 10));
        cli.Temp.WriteFile("extracted/ui/broken.png", "not an image");

        CliResult unpack = await cli.RunOkAsync("unpack", "--from-folder", cli.Temp.Combine("extracted"));

        AssertMentions(unpack.Out, "Found 1 interface image to edit");
        AssertMentions(unpack.Err, "Left out 1 image that isn't a PNG, JPEG or BMP file vnt can read, for example ui/broken.png.");
    }

    [TestMethod]
    public async Task TextTheGameUsesAsALookupKey_IsNotOfferedForTranslation()
    {
        // The question is shown by one script and looked up by its text in another, as in the first test game.
        using var cli = new TestCli();
        string game = FakeGame.Create(cli.Temp);
        FakeGame.WriteArchive(Path.Combine(game, "patch2.fakearc"), new()
        {
            ["system/ask.fakescript"] = "終了しますか？\nはい\n",
            ["system/map.fakescript"] = "@key 終了しますか？\n",
        });
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);

        CliResult unpack = await cli.RunOkAsync("unpack");

        AssertMentions(unpack.Out, "Found 6 lines in 3 scripts.");
        AssertMentions(unpack.Out, "Left out 1 interface line that the game also uses to look things up: translating them would break those lookups.");
        await cli.RunOkAsync("export");
        string ask = File.ReadAllText(Path.Combine(project, "translation", "system", "ask.fakescript.json"));
        Assert.IsFalse(ask.Contains("終了しますか？", StringComparison.Ordinal));
        AssertMentions(ask, "はい");
    }

    [TestMethod]
    public async Task ScriptThePatchCantReplace_GivesNoLines()
    {
        using var cli = new TestCli(new FakeEngine { ProtectDataRoot = true });
        string game = FakeGame.Create(cli.Temp);
        FakeGame.AddToArchive(Path.Combine(game, "data.fakearc"), new() { ["start.fakescript"] = "ハル: 起動\n"u8.ToArray() });
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);

        CliResult unpack = await cli.RunOkAsync("unpack");

        AssertMentions(unpack.Err, "Left out the 1 line in start.fakescript: the game reads it before any patch, so a translation of it would never be seen.");
        AssertMentions(unpack.Out, "Found 5 lines in 2 scripts.");
        Assert.IsTrue(File.Exists(Path.Combine(project, "raw", "start.fakescript")), "The file is still extracted, for reference.");
    }
}
