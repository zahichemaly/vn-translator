using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.KiriKiri;
using Vnt.KiriKiri.Ks;
using Vnt.KiriKiri.Psb;
using Vnt.KiriKiri.Scn;
using Vnt.KiriKiri.Text;
using Vnt.KiriKiri.Xp3;

namespace Vnt.Cli.Tests;

/// <summary>
/// The full pipeline on the real test game with the real KiriKiri engine. Runs only when VNT_TEST_GAME points to
/// the game; the project lives in a temporary folder and nothing is installed into the game.
/// </summary>
[TestClass]
public sealed class RealGamePipelineTests
{
    [TestMethod]
    public async Task TranslatedLine_EndsUpInTheBuiltPatch()
    {
        string? game = Environment.GetEnvironmentVariable("VNT_TEST_GAME");
        if (string.IsNullOrEmpty(game))
        {
            Assert.Inconclusive("Set VNT_TEST_GAME to the test game's folder to run this test.");
            return;
        }

        using var cli = new TestCli(new KiriKiriEngine());
        await cli.RunOkAsync("init", game, "--name", "Test Game");
        string project = cli.ProjectDirectory("Test Game");

        CliResult unpack = await cli.RunOkAsync("unpack");
        // 50,373 scenario lines in 108 .scn files, 131 lines of help and config pages in 2 .ks scripts, and 346
        // interface lines in 44 .tjs scripts (320 of them confirmed by an independent regex probe; the rest are calls
        // split over several lines and @"…" strings, which the probe can't see).
        StringAssert.Contains(unpack.Out, "Found 50,850 lines in 154 scripts.");
        Assert.AreEqual("", unpack.Err, "No warnings for a normal unpack.");

        await cli.RunOkAsync("export");
        FakeGame.Translate(Path.Combine(project, "translation", "1_01.ks.scn.json"), new() { ["1_01.ks.scn#s2.t0"] = "This is," });
        StringAssert.Contains((await cli.RunOkAsync("import")).Out, "1 of 50,850 lines translated");

        CliResult repack = await cli.RunOkAsync("repack");
        StringAssert.Contains(repack.Out, "Patched 1 script with 1 translated line.");

        using Xp3Reader patch = Xp3Reader.Open(Path.Combine(project, "build", "patch2.xp3"));
        Xp3Entry entry = patch.Xp3Entries.Single();
        Assert.AreEqual("1_01.ks.scn", entry.Path, "Stored at the patch root, where the game looks.");
        using var buffer = new MemoryStream();
        await patch.ExtractAsync(entry, buffer, CancellationToken.None);
        var units = new ScnScriptFormat().Extract(entry.Path, buffer.ToArray(), new(new()));
        Assert.AreEqual("This is,", units.Single(u => u.Id == "1_01.ks.scn#s2.t0").Source);
        Assert.IsFalse(File.Exists(Path.Combine(game, "patch2.xp3")), "Nothing is installed by this test.");
    }

    /// <summary>
    /// A caption of the game's menu bar (built in sysscn/Override.tjs) and the picture of the "quit the game?" question
    /// go through the pipeline into the patch (dev-docs/UI-TEXT-AND-IMAGES.md).
    /// </summary>
    [TestMethod]
    public async Task InterfaceTextAndImage_EndUpInTheBuiltPatch()
    {
        string? game = Environment.GetEnvironmentVariable("VNT_TEST_GAME");
        if (string.IsNullOrEmpty(game))
        {
            Assert.Inconclusive("Set VNT_TEST_GAME to the test game's folder to run this test.");
            return;
        }

        using var cli = new TestCli(new KiriKiriEngine());
        await cli.RunOkAsync("init", game, "--name", "Test Game");
        string project = cli.ProjectDirectory("Test Game");

        CliResult unpack = await cli.RunOkAsync("unpack");
        // sysscn/MyYesNoDialog.tjs finds the picture for each question by its Japanese, so those questions stay.
        StringAssert.Contains(unpack.Out, "Left out 13 interface lines that the game also uses to look things up");
        // 232 in uipsd/, 74 in image/, 12 in main/ and main/ui/, 12 in sysscn/, 5 in system/, and 2 new pictures at
        // the root of the official patch.xp3, which has no folders.
        StringAssert.Contains(unpack.Out, "Found 337 interface images to edit");

        await cli.RunOkAsync("export");
        string mainWindow = File.ReadAllText(Path.Combine(project, "translation", "system", "MainWindow.tjs.json"));
        Assert.IsFalse(mainWindow.Contains("\"終了しますか？\"", StringComparison.Ordinal), "A question the game looks up by its text.");
        StringAssert.Contains(mainWindow, "\"note\": \"yes/no question\"");

        FakeGame.Translate(Path.Combine(project, "translation", "sysscn", "Override.tjs.json"), new() { ["sysscn/Override.tjs#934.1"] = "&File" });
        const string question = "uipsd/dialog@終了しますか%layer.png";
        string picture = Path.Combine(project, "translation", "images", "uipsd", "dialog@終了しますか%layer.png");
        byte[] edited = [.. File.ReadAllBytes(picture), 0];
        File.WriteAllBytes(picture, edited);

        CliResult import = await cli.RunOkAsync("import");
        StringAssert.Contains(import.Out, "Interface images: 1 of 337 edited.");
        Assert.AreEqual("", import.Err);

        CliResult repack = await cli.RunOkAsync("repack");
        StringAssert.Contains(repack.Out, "Patched 1 script with 1 translated line.");
        StringAssert.Contains(repack.Out, "Added 1 edited interface image.");

        using Xp3Reader patch = Xp3Reader.Open(Path.Combine(project, "build", "patch2.xp3"));
        CollectionAssert.AreEquivalent(
            new[] { "Override.tjs", Path.GetFileName(question) }, patch.Xp3Entries.Select(e => e.Path).ToArray(), "Both at the patch root.");
        using var script = new MemoryStream();
        await patch.ExtractAsync(patch.Xp3Entries.Single(e => e.Path == "Override.tjs"), script, CancellationToken.None);
        StringAssert.Contains(KiriKiriText.Decode(script.ToArray()).Text, "%[  name:\"systemMenu\", caption:\"&File\", children:[");
        using var image = new MemoryStream();
        await patch.ExtractAsync(patch.Xp3Entries.Single(e => e.Path != "Override.tjs"), image, CancellationToken.None);
        CollectionAssert.AreEqual(edited, image.ToArray());
        Assert.IsFalse(File.Exists(Path.Combine(game, "patch2.xp3")), "Nothing is installed by this test.");
    }

    /// <summary>
    /// The second test game (dev-docs/TEST-GAME2.md) has encrypted archives, so it's unpacked from the files another
    /// tool extracted into its data folder. Runs only when VNT_TEST_GAME2 points to the game.
    /// </summary>
    [TestMethod]
    public async Task SecondGame_FromExtractedFiles_TranslatedLineEndsUpInThePatch()
    {
        string? game = Environment.GetEnvironmentVariable("VNT_TEST_GAME2");
        if (string.IsNullOrEmpty(game))
        {
            Assert.Inconclusive("Set VNT_TEST_GAME2 to the second test game's folder to run this test.");
            return;
        }

        string[] gameArchives = Directory.GetFiles(game, "*.xp3");
        using var cli = new TestCli(new KiriKiriEngine());
        StringAssert.Contains((await cli.RunOkAsync("init", game, "--name", "Second Game")).Out, "Word wrap: not detected");
        string project = cli.ProjectDirectory("Second Game");

        CliResult unpack = await cli.RunOkAsync("unpack", "--from-folder", Path.Combine(game, "data"));
        // 17,417 scenario lines in 69 .scn files, 167 lines in 6 .ks scripts (help, config and test scenes), and 291
        // interface lines in 36 .tjs scripts (261 confirmed by an independent regex probe; the rest are calls split over
        // several lines and @"…" strings).
        StringAssert.Contains(unpack.Out, "Found 17,875 lines in 111 scripts.");
        StringAssert.Contains(unpack.Out, "Word wrap: 700 px with fonts/SourceHanSansJP-Bold.otf at 26 px");
        StringAssert.Contains(unpack.Out, "'vnt repack' will encrypt the patch to match, using the key of sysscn/SourceHanSansJP-Heavy.otf");

        await cli.RunOkAsync("export");
        const string id = "scn/s101.txt.scn#s0.t6";
        const string english = "By the laws of the human side, nearly every crime there is had been committed by their hands.";
        FakeGame.Translate(Path.Combine(project, "translation", "scn", "s101.txt.scn.json"), new() { [id] = english });
        StringAssert.Contains((await cli.RunOkAsync("import")).Out, "1 of 17,875 lines translated");
        CliResult repack = await cli.RunOkAsync("repack");
        StringAssert.Contains(repack.Out, "Patched 1 script with 1 translated line.");
        StringAssert.Contains(repack.Out, "(encrypted to match the game's archives, with the key of sysscn/SourceHanSansJP-Heavy.otf)");

        using Xp3Reader patch = Xp3Reader.Open(Directory.GetFiles(Path.Combine(project, "build"), "*.xp3").Single());
        Xp3Entry entry = patch.Xp3Entries.Single();
        Assert.AreEqual("s101.txt.scn", entry.Path);
        Assert.AreEqual(0xE4774874u, entry.Checksum, "The donor's hash, which picks the game's key stream.");

        // Decrypt it the way the game does: the game's key stream for that hash is the donor's encrypted bytes
        // XOR its plain bytes, taken here straight from data.xp3 and the extracted copy.
        using var donorEncrypted = new MemoryStream();
        using (Xp3Reader data = Xp3Reader.Open(Path.Combine(game, "data.xp3")))
        {
            await data.ExtractUncheckedAsync(
                data.Xp3Entries.Single(e => e.Path == "sysscn/SourceHanSansJP-Heavy.otf"), donorEncrypted, CancellationToken.None);
        }

        byte[] donorPlain = File.ReadAllBytes(Path.Combine(game, "data", "sysscn", "SourceHanSansJP-Heavy.otf"));
        using var stored = new MemoryStream();
        await patch.ExtractUncheckedAsync(entry, stored, CancellationToken.None);
        byte[] decrypted = stored.ToArray();
        byte[] encryptedDonor = donorEncrypted.ToArray();
        for (int i = 0; i < decrypted.Length; i++)
        {
            decrypted[i] ^= (byte)(encryptedDonor[i] ^ donorPlain[i]);
        }

        using var buffer = new MemoryStream(decrypted);
        var units = new ScnScriptFormat().Extract(entry.Path, buffer.ToArray(), new(new()));
        string wrapped = units.Single(u => u.Id == "s101.txt.scn#s0.t6").Source;
        Assert.AreEqual(english, wrapped.Replace('\n', ' '), "Wrapped at spaces only.");
        Assert.IsTrue(wrapped.Contains('\n', StringComparison.Ordinal), "Too long for one 700 px line.");

        var root = (PsbObject)PsbReader.Read(buffer.ToArray()).Root;
        var text = ((PsbList)((PsbList)((PsbObject)((PsbList)root["scenes"]!).Items[0])["texts"]!).Items[6]).Items;
        StringAssert.Contains(((PsbString)text[2]).Value, @"\n", "Line breaks written as the file's own escape.");
        Assert.AreEqual(english, ((PsbString)text[7]).Value, "Speech text.");
        Assert.AreEqual(english, ((PsbString)text[8]).Value, "Search text.");
        CollectionAssert.AreEquivalent(gameArchives, Directory.GetFiles(game, "*.xp3"), "Nothing is installed by this test.");
    }

    /// <summary>
    /// The third test game (dev-docs/TEST-GAME3.md) keeps its story in KAG .ks scripts. Runs only when VNT_TEST_GAME3
    /// points to the game.
    /// </summary>
    [TestMethod]
    public async Task ThirdGame_KsScripts_TranslatedLineEndsUpInThePatch()
    {
        string? game = Environment.GetEnvironmentVariable("VNT_TEST_GAME3");
        if (string.IsNullOrEmpty(game))
        {
            Assert.Inconclusive("Set VNT_TEST_GAME3 to the third test game's folder to run this test.");
            return;
        }

        string[] gameArchives = Directory.GetFiles(game, "*.xp3");
        using var cli = new TestCli(new KiriKiriEngine());
        await cli.RunOkAsync("init", game, "--name", "Third Game");
        string project = cli.ProjectDirectory("Third Game");

        CliResult unpack = await cli.RunOkAsync("unpack");
        // 24,538 story lines in 97 .ks scripts, and 93 interface lines in 6 .tjs scripts (74 confirmed by an independent
        // regex probe; the rest are calls split over several lines).
        StringAssert.Contains(unpack.Out, "Found 24,631 lines in 103 scripts.");
        // 214 in image/ and 5 in system/; faces (kao/), CGs (eff/) and gallery thumbnails (cg-sam/) are art.
        StringAssert.Contains(unpack.Out, "Found 219 interface images to edit");
        Assert.AreEqual("", unpack.Err, "No warnings for a normal unpack.");

        await cli.RunOkAsync("export");
        const string id = "scenario/scenario02-3.ks#label002730.0";
        const string english =
            "The moment the signal to start came, Futaba froze completely, unable to think of a single line to say on the stage.";
        FakeGame.Translate(Path.Combine(project, "translation", "scenario", "scenario02-3.ks.json"), new() { [id] = english });
        StringAssert.Contains((await cli.RunOkAsync("import")).Out, "1 of 24,631 lines translated");
        StringAssert.Contains((await cli.RunOkAsync("repack")).Out, "Patched 1 script with 1 translated line.");

        using Xp3Reader patch = Xp3Reader.Open(Directory.GetFiles(Path.Combine(project, "build"), "*.xp3").Single());
        Xp3Entry entry = patch.Xp3Entries.Single();
        Assert.AreEqual("scenario02-3.ks", entry.Path, "Stored at the patch root, where the game looks.");
        using var buffer = new MemoryStream();
        await patch.ExtractAsync(entry, buffer, CancellationToken.None);
        byte[] data = buffer.ToArray();
        CollectionAssert.AreEqual(new byte[] { 0xFF, 0xFE }, data[..2], "UTF-16 with a byte order mark.");

        string wrapped = new KsScriptFormat().Extract(entry.Path, data, new(new())).Single(u => u.Id.EndsWith("#label002730.0", StringComparison.Ordinal)).Source;
        Assert.AreEqual(english, wrapped.Replace('\n', ' '), "Wrapped at spaces only.");
        Assert.IsTrue(wrapped.Contains('\n', StringComparison.Ordinal), "Too long for one row of the detected width.");
        StringAssert.Contains(KiriKiriText.Decode(data).Text, "[r]", "Line breaks written as [r].");
        CollectionAssert.AreEquivalent(gameArchives, Directory.GetFiles(game, "*.xp3"), "Nothing is installed by this test.");
    }
}
