using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.KiriKiri;
using Vnt.KiriKiri.Psb;
using Vnt.KiriKiri.Scn;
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
        StringAssert.Contains(unpack.Out, "Found 50,373 lines in 108 scripts.");
        Assert.AreEqual("", unpack.Err, "No warnings for a normal unpack.");

        await cli.RunOkAsync("export");
        FakeGame.Translate(Path.Combine(project, "translation", "1_01.ks.scn.json"), new() { ["1_01.ks.scn#s2.t0"] = "This is," });
        StringAssert.Contains((await cli.RunOkAsync("import")).Out, "1 of 50,373 lines translated");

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
}
