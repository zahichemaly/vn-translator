using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core.Engines;
using Vnt.Core.Images;
using Vnt.Core.Models;
using Vnt.SystemNNN;
using Vnt.SystemNNN.Gpk;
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
    /// the evaluation's spt.py probe counts them, and 8 texts the engine draws from 4 settings files (the backlog's
    /// heading and its entry for a choice, the settings screen's help, the music room's locked track), as a probe of
    /// every <c>init2\*.fxf</c> value with Japanese lists them, and the 27 titles of <c>nya\listenbgmlist.xtx</c>, the
    /// music room's list, whose lines all start with a full-width title.</item>
    /// </list>
    /// </summary>
    private static readonly Dictionary<string, string> Unpacked = new()
    {
        ["mindead-blood"] = "Found 38,416 lines in 33 scripts.",
    };

    /// <summary>
    /// The interface pictures <c>vnt unpack</c> offers for each game.
    /// <list type="bullet">
    /// <item><b>mindead-blood:</b> all 325 pictures of <c>sys0</c> and the 43 its back script draws from other packs: 189
    /// stored as PNG, JPEG or BMP, and 179 with a mask, offered as PNG, as gpkprobe.py lists the packs' kinds.</item>
    /// </list>
    /// </summary>
    private static readonly Dictionary<string, string> Pictures = new()
    {
        ["mindead-blood"] = "Found 368 interface images to edit",
    };

    /// <summary>The script a new game opens with, which test patches use: the first with text in <c>spt/project.xtx</c>.</summary>
    private static readonly Dictionary<string, string> FirstScript = new()
    {
        ["mindead-blood"] = "spt/op.spt",
    };

    private static Func<byte[], string> Text => SystemNNNText;

    /// <summary>
    /// A script's text as the game reads it, unscrambled, for finding a translation in it. Settings texts hold byte
    /// 0x80 for a space, which decodes to U+0080 and draws as one.
    /// </summary>
    private static string SystemNNNText(byte[] data) => NnnText.Decode(NnnText.Scramble(data)).Replace('\u0080', ' ');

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
    /// A dialogue line and its speaker's name, a choice option and two interface pictures go from <c>export</c> through
    /// <c>import</c>, <c>validate</c> and <c>repack</c> into the patch's files. Each is translated, every line of the
    /// speaker in that script shows the translated name, the patch switches the game to single-byte mode for English,
    /// and the pictures are in their rebuilt packs, whose new indexes the patch carries too: one offered as it is, in
    /// its entry unchanged but for its bytes, and one vnt converted to PNG, with the edited pixels: a plain BMP left
    /// opaque still a BMP entry, and one stored with a mask now a PNG entry.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task DialogueNamesChoicesAndPictures_EndUpInThePatch(string id)
    {
        var engine = new SystemNNNEngine();
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, engine);
        if (Unpacked.TryGetValue(id, out string? expected))
        {
            StringAssert.Contains(pipeline.Unpack.Out, expected);
        }

        if (Pictures.TryGetValue(id, out string? pictures))
        {
            StringAssert.Contains(pipeline.Unpack.Out, pictures);
        }

        await pipeline.TranslateAndRepackAsync();

        Assert.IsNotNull(pipeline.Speaker, "SystemNNN stories have speaker names.");
        Assert.IsTrue(pipeline.Translated.Values.SelectMany(t => t.Values).Contains(GamePipeline.Choice), "Every test game has a choice.");
        Assert.IsTrue(
            pipeline.Translated.Values.SelectMany(t => t.Values).Contains(GamePipeline.Interface),
            "Every test game has settings text.");
        foreach (string file in pipeline.Translated.Keys)
        {
            pipeline.AssertTranslated(file, await ReadPatchAsync(pipeline, file), Text);
        }

        string settings = SystemNNNEngine.SettingsPath(pipeline.Game.Folder, "game");
        StringAssert.Contains(pipeline.Repack.Out, settings.Replace('/', Path.DirectorySeparatorChar));
        byte[] game = await ReadPatchAsync(pipeline, settings);
        StringAssert.Contains(SystemNNNText(game), $"\ncodeByte {SystemNNNEngine.SingleByteMode}\r\n");

        // The pictures, read from the patch's packs through the patch's indexes as the game reads them.
        (string picture, byte[] edited) = pipeline.EditedImage ?? throw new AssertFailedException("Every test game has interface pictures in its packs.");
        byte[] entry = await ReadEntryAsync(pipeline, picture);
        CollectionAssert.AreEqual(edited, entry[GpkHeader.Size..], picture);

        (string converted, _, RgbaImage pixels) = pipeline.EditedPicture ?? throw new AssertFailedException("Every test game has interface pictures vnt converts.");
        StringAssert.Contains(pipeline.Repack.Out, "Added 2 edited interface images.");
        GpkKind original = NnnPictures.ReadPacks(pipeline.Game.Folder).SelectMany(p => p.Pictures).Single(p => p.Path == converted).Kind;
        byte[] replaced = await ReadEntryAsync(pipeline, converted);
        GpkHeader header = GpkHeader.Read(replaced);
        if (original == GpkKind.Bmp)
        {
            Assert.AreEqual(GpkKind.Bmp, header.Kind, $"{converted}, a plain BMP edited but still opaque, is still a BMP entry.");
            CollectionAssert.AreEqual(pixels.Pixels, DwqPicture.Decode(replaced).Pixels, $"{converted}: the edited pixels, as the engine reads them.");
        }
        else
        {
            Assert.AreEqual(GpkKind.Png, header.Kind, $"{converted}, stored with a mask, is now a PNG entry.");
            Assert.AreEqual((0, 0, 0, 0), header.Margins);
            Assert.AreEqual((pixels.Width, pixels.Height, replaced.Length - GpkHeader.Size), (header.Width, header.Height, header.DataSize));
            RgbaImage drawn = Png.Decode(replaced[GpkHeader.Size..]);
            CollectionAssert.AreEqual(pixels.Pixels, drawn.Pixels, $"{converted}: the edited pixels, with the mask as their alpha.");
        }

        pipeline.AssertNothingInstalled();
    }

    /// <summary>
    /// A picture's whole entry in the patch: its pack and index are both in the build folder, the index named in the
    /// repack's output.
    /// </summary>
    private static async Task<byte[]> ReadEntryAsync(GamePipeline pipeline, string picture)
    {
        string pack = NnnPictures.PackOf(picture) ?? throw new AssertFailedException($"{picture} is in a pack.");
        string index = Path.ChangeExtension(pack, NnnPictures.IndexExtension);
        StringAssert.Contains(pipeline.Repack.Out, $"Built {Path.Combine(pipeline.Project, "build", index.Replace('/', Path.DirectorySeparatorChar))}");
        byte[] built = await ReadPatchAsync(pipeline, pack);
        GpkEntry entry = GpkPack.Read(await ReadPatchAsync(pipeline, index), built.Length).Entries
            .Single(e => e.Name == Path.GetFileNameWithoutExtension(picture));
        return built.AsSpan((int)entry.Offset, (int)entry.Length).ToArray();
    }

    /// <summary>
    /// <c>repack --test</c> right after <c>unpack</c> (dev-docs/TEST-PATCH.md): the built-in cases go into the script a new
    /// game opens with, and the patched files hold the ruler, the narration case, the speaker's test name and the choice case.
    /// Nothing changes in the project's store.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task TestPatch_PutsTheBuiltInCasesIntoTheGame(string id)
    {
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, new SystemNNNEngine());
        (CliResult test, string story) = await pipeline.RepackTestAsync();
        if (FirstScript.TryGetValue(id, out string? first))
        {
            Assert.AreEqual(first, story);
        }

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
