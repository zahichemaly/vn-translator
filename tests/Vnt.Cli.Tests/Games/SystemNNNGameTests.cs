using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.SystemNNN;
using Vnt.Testing;

namespace Vnt.Cli.Tests.Games;

/// <summary>
/// The whole pipeline on every SystemNNN game of the game map (tests/games.json), with the real SystemNNN engine. A game
/// that isn't on this PC is skipped. Projects live in temporary folders, and nothing is installed into a game. A
/// SystemNNN patch is the changed files themselves, each at its path in the game folder, so the tests read them from
/// the build folder as they are.
/// </summary>
[TestClass]
public sealed class SystemNNNGameTests
{
    public static IEnumerable<object[]> Games => TestGames.Rows(TestGames.SystemNNN);

    /// <summary>
    /// What <c>vnt unpack</c> reports for each game.
    /// <list type="bullet">
    /// <item><b>mindead-blood:</b> 38,285 messages and 93 choice options with 3 questions, in 28 of the 40 scripts, as
    /// the evaluation's spt.py probe counts them.</item>
    /// </list>
    /// </summary>
    private static readonly Dictionary<string, string> Unpacked = new()
    {
        ["mindead-blood"] = "Found 38,381 lines in 28 scripts.",
    };

    private static Func<byte[], string> Text => SystemNNNText;

    /// <summary>A script's text as the game reads it, unscrambled, for finding a translation in it.</summary>
    private static string SystemNNNText(byte[] data) => NnnText.Decode(NnnText.Scramble(data));

    private static Task<byte[]> ReadPatchAsync(GamePipeline pipeline, string file) =>
        File.ReadAllBytesAsync(Path.Combine(pipeline.Project, "build", file));

    /// <summary>
    /// Every script vnt reads comes back byte for byte when nothing is translated, and gives the same lines back after
    /// its Japanese is put back in, with unique IDs.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task EveryScript_TakesItsJapaneseBack_Unchanged(string id)
    {
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, new SystemNNNEngine());
        var profile = new GameProfile(new System.Text.Json.Nodes.JsonObject());
        string raw = Path.Combine(pipeline.Project, "raw");
        int scripts = 0;

        foreach (string file in Directory.EnumerateFiles(raw, "*", SearchOption.AllDirectories))
        {
            string path = Path.GetRelativePath(raw, file).Replace('\\', '/');
            if (pipeline.Engine.ScriptFormats.FirstOrDefault(f => f.CanHandle(path)) is not { } format)
            {
                continue;
            }

            byte[] data = File.ReadAllBytes(file);
            IReadOnlyList<TextUnit> units = format.Extract(path, data, profile);
            byte[] untouched = format.Inject(path, data, new PatchContent(new Dictionary<string, string>(), PatchContent.NoNames), profile);
            byte[] same = format.Inject(path, data, new PatchContent(units.ToDictionary(u => u.Id, u => u.Source), PatchContent.NoNames), profile);

            CollectionAssert.AreEqual(data, untouched, path);
            CollectionAssert.AreEqual(data, same, path);
            Assert.AreEqual(units.Count, units.Select(u => u.Id).Distinct().Count(), $"{path}: IDs are unique.");
            scripts += units.Count > 0 ? 1 : 0;
        }

        StringAssert.Contains(pipeline.Unpack.Out, $" lines in {scripts:N0} scripts.", "Every script with text was checked.");
    }

    /// <summary>
    /// A dialogue line and its speaker's name, and a choice option, go from <c>export</c> through <c>import</c>,
    /// <c>validate</c> and <c>repack</c> into the patch's files. Each is translated, every line of the speaker in that
    /// script shows the translated name, and the patch narrows the message window's letter spacing.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task DialogueNamesAndChoices_EndUpInThePatch(string id)
    {
        var engine = new SystemNNNEngine();
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, engine);
        if (Unpacked.TryGetValue(id, out string? expected))
        {
            StringAssert.Contains(pipeline.Unpack.Out, expected);
        }

        await pipeline.TranslateAndRepackAsync();

        Assert.IsNotNull(pipeline.Speaker, "SystemNNN stories have speaker names.");
        Assert.IsTrue(pipeline.Translated.Values.SelectMany(t => t.Values).Contains(GamePipeline.Choice), "Every test game has a choice.");
        foreach (string file in pipeline.Translated.Keys)
        {
            pipeline.AssertTranslated(file, await ReadPatchAsync(pipeline, file), Text);
        }

        string settings = SystemNNNEngine.SettingsPath(pipeline.Game.Folder, "printmessage");
        StringAssert.Contains(pipeline.Repack.Out, settings.Replace('/', Path.DirectorySeparatorChar));
        byte[] window = await ReadPatchAsync(pipeline, settings);
        StringAssert.Contains(SystemNNNText(window), $"space {SystemNNNEngine.EnglishSpace}\r\n");
        pipeline.AssertNothingInstalled();
    }

    /// <summary>
    /// <c>repack --test</c> right after <c>unpack</c> (dev-docs/TEST-PATCH.md): the built-in cases go into the first story
    /// script, and the patched files hold the ruler, the narration case, the speaker's test name and the choice case.
    /// Nothing changes in the project's store.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task TestPatch_PutsTheBuiltInCasesIntoTheGame(string id)
    {
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, new SystemNNNEngine());
        (CliResult test, string story) = await pipeline.RepackTestAsync();

        await pipeline.AssertTestPatchAsync(test, story, file => ReadPatchAsync(pipeline, file), Text);
    }

    /// <summary>
    /// <c>repack --flag-scripts</c> right after <c>unpack</c>: every script with messages is in the patch, with its name
    /// as its first message and every other message as before.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task FlagScripts_ShowEachScriptsNameOnItsFirstLine(string id)
    {
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, new SystemNNNEngine());

        await pipeline.AssertFlaggedScriptsAsync(file => ReadPatchAsync(pipeline, file), name => name);
    }
}
