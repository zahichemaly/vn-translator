using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.ShiinaRio;
using Vnt.ShiinaRio.Warc;
using Vnt.Testing;

namespace Vnt.Cli.Tests.Games;

/// <summary>
/// The whole pipeline on every Shiina Rio game of the game map (tests/games.json), with the real Shiina Rio engine. A
/// game that isn't on this PC is skipped. Projects live in temporary folders, and nothing is installed into a game.
/// </summary>
[TestClass]
public sealed class ShiinaRioGameTests
{
    public static IEnumerable<object[]> Games => TestGames.Rows(TestGames.ShiinaRio);

    /// <summary>
    /// What <c>vnt unpack</c> reports for each game: the story's messages, as the rio_txt_survey.py probe counts them,
    /// and the options of the choice menus in SRC_MAIN.SCN, as a scan for the menu instruction counts them.
    /// <list type="bullet">
    /// <item><b>bloody-rondo:</b> 32,709 messages in 80 of the 88 .TXT scripts, and 16 menus of 2 options.</item>
    /// <item><b>libra:</b> 31,875 messages in 131 of the 132 .TXT scripts (DUMMY.TXT has none), and 36 options in 17
    /// menus.</item>
    /// <item><b>nukitashi:</b> 49,079 messages in 133 of the 134 .TXT scripts (DUMMY.TXT has none), and 5 options in 2
    /// menus.</item>
    /// </list>
    /// </summary>
    private static readonly Dictionary<string, string> Unpacked = new()
    {
        ["bloody-rondo"] = "Found 32,741 lines in 81 scripts.",
        ["libra"] = "Found 31,911 lines in 132 scripts.",
        ["nukitashi"] = "Found 49,084 lines in 134 scripts.",
    };

    /// <summary>
    /// Every script vnt reads comes back byte for byte when nothing is translated, and gives the same lines back after
    /// its Japanese is put back in, with unique IDs.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task EveryScript_TakesItsJapaneseBack_Unchanged(string id)
    {
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, new ShiinaRioEngine());
        var profile = new GameProfile(new System.Text.Json.Nodes.JsonObject());
        string raw = Path.Combine(pipeline.Project, "raw");
        int scripts = 0;

        foreach (string file in Directory.EnumerateFiles(raw))
        {
            string path = Path.GetFileName(file);
            if (pipeline.Engine.ScriptFormats.FirstOrDefault(f => f.CanHandle(path)) is not { } format)
            {
                continue;
            }

            byte[] data = File.ReadAllBytes(file);
            IReadOnlyList<TextUnit> units = format.Extract(path, data, profile);
            byte[] untouched = format.Inject(path, data, new PatchContent(new Dictionary<string, string>(), PatchContent.NoNames), profile);
            byte[] same = format.Inject(path, data, new PatchContent(units.ToDictionary(u => u.Id, u => u.Source), PatchContent.NoNames), profile);

            CollectionAssert.AreEqual(data, untouched, path);
            CollectionAssert.AreEqual(Lines(units), Lines(format.Extract(path, same, profile)), path);
            Assert.AreEqual(units.Count, units.Select(u => u.Id).Distinct().Count(), $"{path}: IDs are unique.");
            scripts += units.Count > 0 ? 1 : 0;
        }

        StringAssert.Contains(pipeline.Unpack.Out, $" lines in {scripts:N0} scripts.", "Every script with text was checked.");
        static string[] Lines(IEnumerable<TextUnit> units) => [.. units.Select(u => $"{u.Id} {u.Speaker} {u.Source}")];
    }

    /// <summary>
    /// A dialogue line and its speaker's name, and an option of a choice menu, go from <c>export</c> through
    /// <c>import</c>, <c>validate</c> and <c>repack</c> into the patched archives. Read back through the game's own keys
    /// and extra steps, as the game reads them, each is translated, and the archive keeps every other entry.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task DialogueNamesAndChoices_EndUpInThePatch(string id)
    {
        var engine = new ShiinaRioEngine();
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, engine);
        if (Unpacked.TryGetValue(id, out string? expected))
        {
            StringAssert.Contains(pipeline.Unpack.Out, expected);
        }

        await pipeline.TranslateAndRepackAsync();

        Assert.IsNotNull(pipeline.Speaker, "Shiina Rio stories have speaker names.");
        Assert.IsTrue(pipeline.Translated.Values.SelectMany(t => t.Values).Contains(GamePipeline.Choice), "Every test game has a menu.");
        string build = Path.Combine(pipeline.Project, "build");
        IReadOnlyDictionary<string, string> owners = ((IEngine)engine).AssignPatchArchives(pipeline.Game.Folder, [.. pipeline.Translated.Keys]);
        foreach ((string script, string archive) in owners)
        {
            string original = Installer.FindOriginal(pipeline.Game.Folder, archive);
            using var keys = (WarcReader)engine.Archive!.Open(original);
            using WarcReader patch = WarcReader.Open(Path.Combine(build, archive));
            patch.Scheme = keys.Scheme;
            patch.EngineVersion = keys.EngineVersion;
            using var output = new MemoryStream();
            await patch.ExtractAsync(patch.WarcEntries.Single(e => e.Path.Equals(script, StringComparison.OrdinalIgnoreCase)), output, CancellationToken.None);

            pipeline.AssertTranslated(script, output.ToArray(), RioText.LenientShiftJis.GetString);
            CollectionAssert.AreEqual(
                keys.WarcEntries.Select(e => e.Path).ToArray(), patch.WarcEntries.Select(e => e.Path).ToArray(), $"{archive} keeps every entry.");
        }

        pipeline.AssertNothingInstalled();
    }
}
