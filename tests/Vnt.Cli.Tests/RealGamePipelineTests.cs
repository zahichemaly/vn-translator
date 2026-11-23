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
    public async Task FourthGame_OpeningLine_RoundTripsWithoutChangingOtherScenarioData()
    {
        string? game = Environment.GetEnvironmentVariable("VNT_TEST_GAME4");
        if (string.IsNullOrEmpty(game))
        {
            Assert.Inconclusive("Set VNT_TEST_GAME4 to the fourth test game's folder to run this test.");
            return;
        }

        string[] archives = Directory.GetFiles(game, "*.xp3");
        using var cli = new TestCli(new KiriKiriEngine());
        await cli.RunOkAsync("init", game, "--name", "Fourth Game");
        string project = cli.ProjectDirectory("Fourth Game");
        StringAssert.Contains((await cli.RunOkAsync("unpack")).Out, "Found 13,943 lines in 90 scripts.");
        await cli.RunOkAsync("export");
        const string english = "What exactly was the promise I made back then?";
        FakeGame.Translate(Path.Combine(project, "translation", "scn", "00_01.txt.scn.json"),
            new() { ["scn/00_01.txt.scn#s1.t0"] = english });
        await cli.RunOkAsync("import");
        await cli.RunOkAsync("validate");
        StringAssert.Contains((await cli.RunOkAsync("repack")).Out, "Patched 1 script with 1 translated line.");

        using var patch = Xp3Reader.Open(Path.Combine(project, "build", "patch.xp3"));
        var entry = patch.Xp3Entries.Single();
        Assert.AreEqual("00_01.txt.scn", entry.Path);
        using var buffer = new MemoryStream();
        await patch.ExtractAsync(entry, buffer, CancellationToken.None);
        var patched = (PsbObject)PsbReader.Read(buffer.ToArray()).Root;
        var original = (PsbObject)PsbReader.Read(File.ReadAllBytes(Path.Combine(project, "raw", "scn", "00_01.txt.scn"))).Root;
        static List<PsbValue> Opening(PsbObject root) =>
            ((PsbList)((PsbList)((PsbObject)((PsbList)root["scenes"]!).Items[1])["texts"]!).Items[0]).Items;
        Assert.AreEqual(english, ((PsbString)Opening(patched)[2]).Value);
        Opening(patched)[2] = Opening(original)[2];
        Assert.IsTrue(PsbValue.StructuralEquals(original, patched), "Only the selected dialogue text may change.");
        CollectionAssert.AreEquivalent(archives, Directory.GetFiles(game, "*.xp3"));
    }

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
        // 50,373 scenario lines in 108 .scn files, plus 131 lines of help and config pages in 2 .ks scripts.
        StringAssert.Contains(unpack.Out, "Found 50,504 lines in 110 scripts.");
        Assert.AreEqual("", unpack.Err, "No warnings for a normal unpack.");

        await cli.RunOkAsync("export");
        FakeGame.Translate(Path.Combine(project, "translation", "1_01.ks.scn.json"), new() { ["1_01.ks.scn#s2.t0"] = "This is," });
        StringAssert.Contains((await cli.RunOkAsync("import")).Out, "1 of 50,504 lines translated");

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
        // 17,417 scenario lines in 69 .scn files, plus 167 lines in 6 .ks scripts (help, config and test scenes).
        StringAssert.Contains(unpack.Out, "Found 17,584 lines in 75 scripts.");
        StringAssert.Contains(unpack.Out, "Word wrap: 700 px with fonts/SourceHanSansJP-Bold.otf at 26 px");
        StringAssert.Contains(unpack.Out, "'vnt repack' will encrypt the patch to match, using the key of sysscn/SourceHanSansJP-Heavy.otf");

        await cli.RunOkAsync("export");
        const string id = "scn/s101.txt.scn#s0.t6";
        const string english = "By the laws of the human side, nearly every crime there is had been committed by their hands.";
        FakeGame.Translate(Path.Combine(project, "translation", "scn", "s101.txt.scn.json"), new() { [id] = english });
        StringAssert.Contains((await cli.RunOkAsync("import")).Out, "1 of 17,584 lines translated");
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
        StringAssert.Contains(unpack.Out, "Found 24,538 lines in 97 scripts.");
        Assert.AreEqual("", unpack.Err, "No warnings for a normal unpack.");

        await cli.RunOkAsync("export");
        const string id = "scenario/scenario02-3.ks#label002730.0";
        const string english =
            "The moment the signal to start came, Futaba froze completely, unable to think of a single line to say on the stage.";
        FakeGame.Translate(Path.Combine(project, "translation", "scenario", "scenario02-3.ks.json"), new() { [id] = english });
        StringAssert.Contains((await cli.RunOkAsync("import")).Out, "1 of 24,538 lines translated");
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
