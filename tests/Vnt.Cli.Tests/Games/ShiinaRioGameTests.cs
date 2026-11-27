using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core.Engines;
using Vnt.Core.Images;
using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.ShiinaRio;
using Vnt.ShiinaRio.S25;
using Vnt.ShiinaRio.Txt;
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
    /// What <c>vnt unpack</c> reports for each game: the story's messages, as the rio_txt_survey.py probe counts them;
    /// the options of the choice menus in SRC_MAIN.SCN, as a scan for the menu instruction counts them; the interface
    /// texts of the .SCN scripts, as scn_ui_survey.py counts them; and the frames of the interface pictures, as
    /// s25_survey.py selects and counts them: the .S25 files of the data archive and those the .SCN scripts load.
    /// <list type="bullet">
    /// <item><b>bloody-rondo:</b> 32,709 messages in 80 of the 88 .TXT scripts, 16 menus of 2 options, 4 interface
    /// texts in START.SCN, and 2,705 frames in 13 .S25 files: 12 of BR_D.WAR and WORDDIC2.S25 of BR_U1.WAR.</item>
    /// <item><b>libra:</b> 31,875 messages in 131 of the 132 .TXT scripts (DUMMY.TXT has none), 36 options in 17 menus,
    /// 1 interface text in each of PLAUNCH.SCN and START.SCN, and 1,496 frames in 18 .S25 files: 15 of
    /// LIBRAES_D.WAR and the X-rated patch's TITLE2, SYS2 and SYS_HP of LIBRAES_P1.WAR.</item>
    /// <item><b>nukitashi:</b> 49,079 messages in 133 of the 134 .TXT scripts (DUMMY.TXT has none), 5 options in 2
    /// menus, 11 interface texts (9 in START.SCN, 1 in each of PLAUNCH.SCN and SRC_MAIN.SCN), and 1,180 frames in 12
    /// .S25 files of NUKITASHI_D.WAR.</item>
    /// </list>
    /// </summary>
    private static readonly Dictionary<string, (string Lines, string Images)> Unpacked = new()
    {
        ["bloody-rondo"] = ("Found 32,745 lines in 82 scripts.", "Found 2,705 interface images to edit"),
        ["libra"] = ("Found 31,913 lines in 134 scripts.", "Found 1,496 interface images to edit"),
        ["nukitashi"] = ("Found 49,095 lines in 136 scripts.", "Found 1,180 interface images to edit"),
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
    /// A dialogue line and its speaker's name, an option of a choice menu, a line of interface text and a frame of an
    /// interface picture go from <c>export</c> through <c>import</c>, <c>validate</c> and <c>repack</c> into the patched
    /// archives. Read back through the game's own keys and extra steps, as the game reads them, each is translated or
    /// edited, every other frame of the picture's file looks as before, and the archives keep every other entry.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task DialogueNamesChoicesInterfaceTextAndPictures_EndUpInThePatch(string id)
    {
        var engine = new ShiinaRioEngine();
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, engine);
        if (Unpacked.TryGetValue(id, out (string Lines, string Images) expected))
        {
            StringAssert.Contains(pipeline.Unpack.Out, expected.Lines);
            StringAssert.Contains(pipeline.Unpack.Out, expected.Images);
        }

        await pipeline.TranslateAndRepackAsync();

        Assert.IsNotNull(pipeline.Speaker, "Shiina Rio stories have speaker names.");
        Assert.IsTrue(pipeline.Translated.Values.SelectMany(t => t.Values).Contains(GamePipeline.Choice), "Every test game has a menu.");
        Assert.IsTrue(pipeline.Translated.Values.SelectMany(t => t.Values).Contains(GamePipeline.Interface), "Every test game has interface text.");
        (string container, string picture, RgbaImage pixels) = pipeline.EditedPicture ?? throw new AssertFailedException("Every test game has interface pictures.");
        StringAssert.Contains(pipeline.Repack.Out, "Added 1 edited interface image.");

        string build = Path.Combine(pipeline.Project, "build");
        IReadOnlyDictionary<string, string> owners = ((IEngine)engine).AssignPatchArchives(pipeline.Game.Folder, [.. pipeline.Translated.Keys, container]);
        foreach ((string file, string archive) in owners)
        {
            string original = Installer.FindOriginal(pipeline.Game.Folder, archive);
            using var keys = (WarcReader)engine.Archive!.Open(original);
            using WarcReader patch = WarcReader.Open(Path.Combine(build, archive));
            patch.Scheme = keys.Scheme;
            patch.EngineVersion = keys.EngineVersion;
            using var output = new MemoryStream();
            await patch.ExtractAsync(patch.WarcEntries.Single(e => e.Path.Equals(file, StringComparison.OrdinalIgnoreCase)), output, CancellationToken.None);

            if (file == container)
            {
                AssertPicture(S25Image.Open(output.ToArray()), S25Image.Open(File.ReadAllBytes(Path.Combine(pipeline.Project, "raw", container))), picture, pixels);
            }
            else
            {
                pipeline.AssertTranslated(file, output.ToArray(), RioText.LenientShiftJis.GetString);
            }

            CollectionAssert.AreEqual(
                keys.WarcEntries.Select(e => e.Path).ToArray(), patch.WarcEntries.Select(e => e.Path).ToArray(), $"{archive} keeps every entry.");
        }

        pipeline.AssertNothingInstalled();
    }

    /// <summary>
    /// <c>repack --test</c> right after <c>unpack</c> (dev-docs/TEST-PATCH.md): the built-in cases go into the first story
    /// script, and the patched archives, read through the game's own keys and extra steps, hold the ruler, the narration
    /// case, the speaker's test name and the choice case. Nothing changes in the project's store.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task TestPatch_PutsTheBuiltInCasesIntoTheGame(string id)
    {
        var engine = new ShiinaRioEngine();
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, engine);
        (CliResult test, string story) = await pipeline.RepackTestAsync();

        // Every built-in case fits Shift-JIS and the game's rooms (44 columns for an option), so none is skipped.
        Assert.IsFalse(test.Out.Contains("Skipped:", StringComparison.Ordinal), test.Out);
        async Task<byte[]> ReadAsync(string file)
        {
            string archive = ((IEngine)engine).AssignPatchArchives(pipeline.Game.Folder, [file])[file];
            using var keys = (WarcReader)engine.Archive!.Open(Installer.FindOriginal(pipeline.Game.Folder, archive));
            using WarcReader patch = WarcReader.Open(Path.Combine(pipeline.Project, "build", archive));
            patch.Scheme = keys.Scheme;
            patch.EngineVersion = keys.EngineVersion;
            using var output = new MemoryStream();
            await patch.ExtractAsync(patch.WarcEntries.Single(e => e.Path.Equals(file, StringComparison.OrdinalIgnoreCase)), output, CancellationToken.None);
            return output.ToArray();
        }

        await pipeline.AssertTestPatchAsync(test, story, ReadAsync, RioText.LenientShiftJis.GetString);
    }

    /// <summary>
    /// <c>repack --flag-scripts</c> right after <c>unpack</c>: every .TXT script is in the patched archives, read through
    /// the game's own keys and extra steps, with its name as its first message and every other message as before. The
    /// game reads '_' as the start of a code, so names show it full-width (Libra's E-KYO01＿01.TXT).
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task FlagScripts_ShowEachScriptsNameOnItsFirstLine(string id)
    {
        var engine = new ShiinaRioEngine();
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, engine);
        IReadOnlyDictionary<string, string> owners = ((IEngine)engine).AssignPatchArchives(pipeline.Game.Folder, pipeline.ScriptsWithDialogue());
        var patches = new Dictionary<string, WarcReader>(StringComparer.OrdinalIgnoreCase);
        try
        {
            async Task<byte[]> ReadAsync(string file)
            {
                string archive = owners[file];
                if (!patches.TryGetValue(archive, out WarcReader? patch))
                {
                    using var keys = (WarcReader)engine.Archive!.Open(Installer.FindOriginal(pipeline.Game.Folder, archive));
                    patch = patches[archive] = WarcReader.Open(Path.Combine(pipeline.Project, "build", archive));
                    patch.Scheme = keys.Scheme;
                    patch.EngineVersion = keys.EngineVersion;
                }

                using var output = new MemoryStream();
                await patch.ExtractAsync(patch.WarcEntries.Single(e => e.Path.Equals(file, StringComparison.OrdinalIgnoreCase)), output, CancellationToken.None);
                return output.ToArray();
            }

            CliResult flagged = await pipeline.AssertFlaggedScriptsAsync(ReadAsync, name => name.Replace('_', '＿'));
            Assert.AreEqual(
                pipeline.ScriptsWithDialogue().Any(s => s.Contains('_', StringComparison.Ordinal)),
                flagged.Out.Contains("full-width characters where the game can't show the plain ones", StringComparison.Ordinal),
                flagged.Out);
        }
        finally
        {
            foreach (WarcReader patch in patches.Values)
            {
                patch.Dispose();
            }
        }
    }

    /// <summary>
    /// The tables the game looks speakers up in by name, with a speaker in them and how many times: NUKITASHI's faces and
    /// BLOODY RONDO's standing pictures (one per picture of the character). Libra has none.
    /// </summary>
    private static readonly Dictionary<string, (string Table, string Archive, string Speaker, int Copies)> NameTables = new()
    {
        ["bloody-rondo"] = ("WINTBL.BIN", "BR_T.WAR", "ルナ", 4),
        ["nukitashi"] = ("FAUTOTBL.BIN", "NUKITASHI_T.WAR", "麻沙音", 1),
    };

    /// <summary>
    /// A speaker translated in names.json is translated in the table the game looks speakers up in too, in the archive
    /// the game reads the table from. Read back through the game's own keys and extra steps, every copy of the name in
    /// the table is the translation.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task TranslatedSpeakers_GoIntoTheTablesTheGameLooksThemUpIn(string id)
    {
        var engine = new ShiinaRioEngine();
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, engine);
        await pipeline.Cli.RunOkAsync("export");
        bool hasTable = NameTables.TryGetValue(id, out var expected);
        string namesFile = Path.Combine(pipeline.Project, "translation", "names.json");
        JsonNode names = JsonNode.Parse(File.ReadAllText(namesFile))!;
        JsonNode entry = names["names"]!.AsArray().First(n => !hasTable || n!["source"]!.GetValue<string>() == expected.Speaker)!;
        entry["translation"] = GamePipeline.Name;
        File.WriteAllText(namesFile, names.ToJsonString());

        await pipeline.Cli.RunOkAsync("import");
        StringAssert.Contains((await pipeline.Cli.RunOkAsync("validate")).Out, ": 0 errors");
        CliResult repack = await pipeline.Cli.RunOkAsync("repack");

        if (!hasTable)
        {
            Assert.IsFalse(repack.Out.Contains("Wrote the translated names into", StringComparison.Ordinal), repack.Out);
            return;
        }

        StringAssert.Contains(repack.Out, $"Wrote the translated names into {expected.Table} too, where the game looks speakers up by name.");
        using var keys = (WarcReader)engine.Archive!.Open(Installer.FindOriginal(pipeline.Game.Folder, expected.Archive));
        using WarcReader patch = WarcReader.Open(Path.Combine(pipeline.Project, "build", expected.Archive));
        patch.Scheme = keys.Scheme;
        patch.EngineVersion = keys.EngineVersion;
        using var output = new MemoryStream();
        await patch.ExtractAsync(patch.WarcEntries.Single(e => e.Path == expected.Table), output, CancellationToken.None);
        string[] speakers = [.. RioNameTableFormat.Fields(expected.Table, output.ToArray())!.Select(f => f.Name)];

        Assert.AreEqual(expected.Copies, speakers.Count(s => s == GamePipeline.Name));
        Assert.IsFalse(speakers.Contains(expected.Speaker));
        pipeline.AssertNothingInstalled();
    }

    /// <summary>The edited frame is in the patched file, and every other frame looks as in the game's.</summary>
    private static void AssertPicture(S25Image patched, S25Image original, string edited, RgbaImage pixels)
    {
        CollectionAssert.AreEqual(original.Pictures.ToArray(), patched.Pictures.ToArray());
        foreach (string name in original.Pictures)
        {
            Assert.IsTrue(patched.Decode(name).LooksLike(name == edited ? pixels : original.Decode(name)), name);
        }
    }
}
