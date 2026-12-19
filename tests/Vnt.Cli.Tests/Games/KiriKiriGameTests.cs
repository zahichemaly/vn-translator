using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core.Engines;
using Vnt.Core.Images;
using Vnt.Core.Models;
using Vnt.KiriKiri;
using Vnt.KiriKiri.Ks;
using Vnt.KiriKiri.Psb;
using Vnt.KiriKiri.Scn;
using Vnt.KiriKiri.Text;
using Vnt.KiriKiri.Xp3;
using Vnt.Testing;

namespace Vnt.Cli.Tests.Games;

/// <summary>
/// The whole pipeline on every KiriKiri game of the game map (tests/games.json), with the real KiriKiri engine, then
/// what each game taught. A game that isn't on this PC is skipped. Projects live in temporary folders, and nothing is
/// installed into a game.
/// </summary>
[TestClass]
public sealed class KiriKiriGameTests
{
    public static IEnumerable<object[]> Games => TestGames.Rows(TestGames.KiriKiri);

    /// <summary>
    /// What <c>vnt unpack</c> reports for each game: lines and scripts, then interface images.
    /// <list type="bullet">
    /// <item><b>beyond-clouds:</b> 50,373 scenario lines in 108 .scn files, 131 lines of help and config pages in 2
    /// .ks scripts, and 473 interface lines in 50 .tjs scripts (320 of the first 346 confirmed by an independent regex
    /// probe; the rest are calls split over several lines and @"…" strings, which the probe can't see; the 61 KAGEX
    /// settings menus, messages and buttons added in 2026-12 by tjs_ui_probe.py, which finds 62, the 62nd being
    /// "オーバーレイ", which Tool_function.tjs compares, so unpack leaves it out; and the 66 of KAGEX's dialogs,
    /// samples and notices added on 2026-12-18, on the 58 lines tjs_ui_probe.py finds). 232 images in uipsd/,
    /// 74 in image/, 12 in main/ and main/ui/, 12 in sysscn/, 5 in system/, and 2 new pictures at the root of the
    /// official patch.xp3, which has no folders.</item>
    /// <item><b>nikuniku:</b> decrypted with the keys in GARbro's database. 17,417 scenario lines in 69 .scn files, 167
    /// lines in 6 .ks scripts (help, config and test scenes), and 430 interface lines in 44 .tjs scripts (261 of the first
    /// 307 confirmed by an independent regex probe; the rest are calls split over several lines and @"…" strings; the 62
    /// added in 2026-12 confirmed by tjs_ui_probe.py, which also finds the "InfoApplyOnRestart:…" notice that vnt leaves
    /// out because the game looks up its key; and the 61 of KAGEX's dialogs, speed samples and notices added on
    /// 2026-12-18, on the 53 lines tjs_ui_probe.py finds). They include the
    /// 16 dialog messages of main/nocfchkdialog.tjs that aren't also lookup keys (19, less 3 that MyYesNoDialog.tjs
    /// and backlog.tjs look up) and the help line of main/ezsave.tjs, which a second probe counts. The 308th, in
    /// startup.tjs, is left out because the game reads that file before any patch (from its extracted folder, which
    /// doesn't show that, it's counted). 366 interface images: 292 in uipsd/, 47 in image/, 12 in sysscn/, 7 in main/,
    /// 5 in system/ and 3 in scenario/.</item>
    /// <item><b>meiki:</b> 24,538 story lines in 97 .ks scripts, and 97 interface lines in 7 .tjs scripts (74 confirmed
    /// by an independent regex probe, and the delete question of others/AfterInit.tjs, held in a variable, and the font
    /// dialog's title and prompt and the "already running" message added on 2026-12-18, by tjs_ui_probe.py). 214 images
    /// in image/ and 5 in system/.</item>
    /// <item><b>tsukikage:</b> 13,806 scenario lines in 87 .scn files (13,780 dialogue lines and 26 choices, as the
    /// scn_survey.py probe counts them), 137 lines of help and config pages in 3 .ks scripts, and 349 interface lines in
    /// the 6 of its plain .tjs scripts that have any (179 others are compiled): 12 menu lines (the 12th a settings menu
    /// of main/default.tjs, which tjs_ui_probe.py finds); the embedded font's hint and two save errors joined with
    /// code in main/custom.tjs (added on 2026-12-18, tjs_ui_probe.py); 16 question messages, 4
    /// help lines and the flowchart's note for an unread scene in main/custom.tjs and default.tjs; and 313 lines of the
    /// flowchart in main/scnchartdata.tjs, as a line-by-line probe counts them (27 dates, 85 headings, 88 summaries
    /// of 227 literals, 9 chapters, 81 box labels and 23 choices; the 24th is only "…"). And the sprite viewer's 173
    /// outfit and expression names in fgimage.xp3's 13 info/*_info.txt files (info_count.py), which main/custom.tjs
    /// draws as text. Beyond Clouds has such files too, but draws their names in a way vnt doesn't recognize, so they
    /// aren't offered. 421 interface images: 122
    /// PNG files (88 in image/) and the 299 layers with a picture of the 12 menus in uipsd/*.pimg, as the
    /// pimg_survey.py probe counts them.</item>
    /// <item><b>sinclient:</b> decrypted with the keys vnt works out. 33,453 story lines in 239 line-mode .ks scripts
    /// (the ks_survey.py probe counts 33,447: the 6 more are in test.ks, a developer test scene no script loads, with
    /// line continuations and click tags at line starts), 132 lines of the help and settings pages of its in-game
    /// browser (sysscn/brows_help.ks, brows_conf.ks), and 398 interface lines in 32 .tjs scripts (the 62 added in 2026-12,
    /// the KAGEX settings menus and their options, messages and buttons, and the 66 added on 2026-12-18, KAGEX's
    /// dialogs, speed samples and notices, on the 58 lines tjs_ui_probe.py finds). 406 interface images:
    /// 298 in uipsd/, 62 in main/, 29 in image/, 12 in sysscn/ and 5 in system/.</item>
    /// </list>
    /// </summary>
    private static readonly Dictionary<string, string[]> Unpacked = new()
    {
        ["beyond-clouds"] = ["Found 50,977 lines in 160 scripts.", "Found 337 interface images to edit"],
        ["nikuniku"] = ["Found 18,014 lines in 119 scripts.", "Found 366 interface images to edit"],
        ["meiki"] = ["Found 24,635 lines in 104 scripts.", "Found 219 interface images to edit"],
        ["tsukikage"] = ["Found 14,465 lines in 109 scripts.", "Found 421 interface images to edit"],
        ["sinclient"] = ["Found 33,983 lines in 273 scripts.", "Found 406 interface images to edit"],
    };

    /// <summary>
    /// Every script vnt reads gives the same lines back after its Japanese is put back in, with unique IDs: what
    /// <c>repack</c> does to every line nobody translated.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task EveryScript_TakesItsJapaneseBack_Unchanged(string id)
    {
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, new KiriKiriEngine());
        var profile = new GameProfile(new System.Text.Json.Nodes.JsonObject());
        string raw = Path.Combine(pipeline.Project, "raw");
        int scripts = 0;
        List<(string Path, IScriptFormat Format, byte[] Data)> files = [];
        foreach (string file in Directory.EnumerateFiles(raw, "*", SearchOption.AllDirectories))
        {
            string path = Path.GetRelativePath(raw, file).Replace('\\', '/');
            if (pipeline.Engine.ScriptFormats.FirstOrDefault(f => f.CanHandle(path)) is { } format)
            {
                files.Add((path, format, File.ReadAllBytes(file)));
            }
        }

        // Names the game looks sprites up by count only when a script draws them (Tsukikage's sprite viewer).
        bool keysShown = files.Any(f => f.Format.CanShowKeys && f.Format.ShowsKeys(f.Path, f.Data));
        foreach ((string path, IScriptFormat format, byte[] data) in files)
        {
            IReadOnlyList<TextUnit> units = format.Extract(path, data, profile);
            byte[] same = format.Inject(path, data, new PatchContent(units.ToDictionary(u => u.Id, u => u.Source), PatchContent.NoNames), profile);

            CollectionAssert.AreEqual(Lines(units), Lines(format.Extract(path, same, profile)), path);
            Assert.AreEqual(units.Count, units.Select(u => u.Id).Distinct().Count(), $"{path}: IDs are unique.");

            // A script the game reads before any patch is left out with a warning (SINCLIENT's startup.tjs).
            bool leftOut = pipeline.Unpack.Err.Contains($" in {path}: the game reads it before any patch", StringComparison.Ordinal)
                || (format.HasShownKeys && !keysShown);
            scripts += units.Count > 0 && !leftOut ? 1 : 0;
        }

        StringAssert.Contains(pipeline.Unpack.Out, $" lines in {scripts:N0} scripts.", "Every script with text was checked.");
        static string[] Lines(IEnumerable<TextUnit> units) => [.. units.Select(u => $"{u.Id} {u.Speaker} {u.Source}")];
    }

    /// <summary>
    /// A dialogue line and its speaker's name, an interface line, a choice and an interface picture go from
    /// <c>export</c> through <c>import</c>, <c>validate</c> and <c>repack</c> into the patch, at its root where the game
    /// looks, encrypted to match the game when its archives are. Read back as the game reads it, each is translated.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task DialogueInterfaceTextAndImages_EndUpInThePatch(string id)
    {
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, new KiriKiriEngine());
        foreach (string expected in Unpacked.GetValueOrDefault(id, []))
        {
            StringAssert.Contains(pipeline.Unpack.Out, expected);
        }

        await pipeline.TranslateAndRepackAsync();

        string[] built = Directory.GetFiles(Path.Combine(pipeline.Project, "build"), "*.xp3");
        Assert.AreEqual(1, built.Length);
        Assert.AreEqual(new KiriKiriEngine().ChoosePatchFileName(pipeline.Game.Folder), Path.GetFileName(built[0]));
        // A game whose cxdec keys vnt worked out gets a patch encrypted with them, which the game decrypts like its own
        // archives; the reader does the same with the project's keys.
        CxdecCipher? cxdec = CxdecCipher.Load(pipeline.Project);
        Assert.AreEqual(pipeline.Unpack.Out.Contains("Found the keys", StringComparison.Ordinal), cxdec is not null);
        using Xp3Reader patch = Xp3Reader.Open(built[0], cxdec);
        Xp3PatchKey? key = Xp3PatchKey.Load(pipeline.Project);
        Assert.AreEqual(pipeline.Game.FromFolder is not null, key is not null, "An encrypted game's patch is encrypted to match.");
        async Task<byte[]> ReadAsync(string path)
        {
            string name = Path.GetFileName(path);
            Xp3Entry entry = patch.Xp3Entries.Single(e => e.Path == name);
            using var buffer = new MemoryStream();
            if (key is null)
            {
                await patch.ExtractAsync(entry, buffer, CancellationToken.None);
                return buffer.ToArray();
            }

            await patch.ExtractUncheckedAsync(entry, buffer, CancellationToken.None);
            byte[] data = buffer.ToArray();
            key.Apply(data, name);
            return data;
        }

        Assert.IsTrue(pipeline.Translated.Values.Sum(t => t.Count) >= 2, "A dialogue line, and an interface line or a choice.");
        StringAssert.Contains(pipeline.Import.Out, $"{pipeline.Translated.Values.Sum(t => t.Count)} of ");
        foreach (string script in pipeline.Translated.Keys)
        {
            pipeline.AssertTranslated(script, await ReadAsync(script), data => KiriKiriText.Decode(data).Text);
        }

        if (pipeline.EditedImage is ({ } image, byte[] bytes))
        {
            CollectionAssert.AreEqual(bytes, await ReadAsync(image), image);
        }

        // A .pimg layer: the patch holds the menu with that picture changed and every other one as it was.
        if (pipeline.EditedPicture is ({ } container, { } picture, { } pixels))
        {
            IImageContainerFormat format = pipeline.Engine.ImageContainers.Single(f => f.CanHandle(container));
            IImageContainer patched = format.Open(await ReadAsync(container));
            IImageContainer original = format.Open(File.ReadAllBytes(Path.Combine(pipeline.Project, "raw", container)));
            CollectionAssert.AreEqual(original.Pictures.ToArray(), patched.Pictures.ToArray());
            foreach (string name in original.Pictures)
            {
                Assert.IsTrue(patched.Decode(name).LooksLike(name == picture ? pixels : original.Decode(name)), name);
            }
        }

        if (pipeline.EditedImages > 0)
        {
            StringAssert.Contains(pipeline.Repack.Out, pipeline.EditedImages == 1 ? "Added 1 edited interface image." : $"Added {pipeline.EditedImages} edited interface images.");
        }

        pipeline.AssertNothingInstalled();
    }

    /// <summary>
    /// <c>repack --test</c> right after <c>unpack</c> (dev-docs/TEST-PATCH.md): the built-in cases go into the first story
    /// script, and the patch, read as the game reads it, holds the ruler, the narration case, the speaker's test name and
    /// the choice case (or the output says the game has no choices). Nothing changes in the project's store.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task TestPatch_PutsTheBuiltInCasesIntoTheGame(string id)
    {
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, new KiriKiriEngine());
        (CliResult test, string story) = await pipeline.RepackTestAsync();

        string built = Directory.GetFiles(Path.Combine(pipeline.Project, "build"), "*.xp3").Single();
        using Xp3Reader patch = Xp3Reader.Open(built, CxdecCipher.Load(pipeline.Project));
        Xp3PatchKey? key = Xp3PatchKey.Load(pipeline.Project);
        await pipeline.AssertTestPatchAsync(test, story, path => ReadFromPatchAsync(patch, key, path), data => KiriKiriText.Decode(data).Text);
    }

    /// <summary>
    /// <c>repack --flag-scripts</c> right after <c>unpack</c>: every script with dialogue is in the patch, read as the game
    /// reads it, with its path as its first dialogue line and every other line in Japanese as before. KiriKiri shows
    /// paths as they are.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Games))]
    public async Task FlagScripts_ShowEachScriptsNameOnItsFirstLine(string id)
    {
        using GamePipeline pipeline = await GamePipeline.UnpackAsync(id, new KiriKiriEngine());
        Xp3Reader? patch = null; // built by the repack the check runs first
        try
        {
            await pipeline.AssertFlaggedScriptsAsync(
                path =>
                {
                    patch ??= Xp3Reader.Open(
                        Directory.GetFiles(Path.Combine(pipeline.Project, "build"), "*.xp3").Single(), CxdecCipher.Load(pipeline.Project));
                    return ReadFromPatchAsync(patch, Xp3PatchKey.Load(pipeline.Project), path);
                },
                name => name);
        }
        finally
        {
            patch?.Dispose();
        }
    }

    /// <summary>A file of the patch as the game reads it, decrypted with the patch key when the patch has one.</summary>
    private static async Task<byte[]> ReadFromPatchAsync(Xp3Reader patch, Xp3PatchKey? key, string path)
    {
        string name = Path.GetFileName(path);
        Xp3Entry entry = patch.Xp3Entries.Single(e => e.Path == name);
        using var buffer = new MemoryStream();
        if (key is null)
        {
            await patch.ExtractAsync(entry, buffer, CancellationToken.None);
            return buffer.ToArray();
        }

        await patch.ExtractUncheckedAsync(entry, buffer, CancellationToken.None);
        byte[] data = buffer.ToArray();
        key.Apply(data, name);
        return data;
    }

    /// <summary>
    /// A caption of the game's menu bar (built in sysscn/Override.tjs) and the picture of the "quit the game?" question
    /// go through the pipeline into the patch (dev-docs/UI-TEXT-AND-IMAGES.md).
    /// </summary>
    [TestMethod]
    public async Task BeyondClouds_MenuBarCaptionAndQuestionPicture_EndUpInThePatch()
    {
        string game = TestGames.FolderOrSkip("beyond-clouds");
        using var cli = new TestCli(new KiriKiriEngine());
        await cli.RunOkAsync("init", game, "--name", "Test Game");
        string project = cli.ProjectDirectory("Test Game");

        CliResult unpack = await cli.RunOkAsync("unpack");
        // sysscn/MyYesNoDialog.tjs finds the picture for each question by its Japanese, so those questions stay (13,
        // and sysscn/backlog.tjs's _jumpMessage, which the map also has), and Tool_function.tjs compares the
        // "オーバーレイ" option of the Troubleshooting menu.
        StringAssert.Contains(unpack.Out, "Left out 15 interface lines that the game also uses to look things up");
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
    /// The route for encrypted games vnt can't decrypt, on Nikuniku (dev-docs/games/nikuniku.md): it's unpacked from
    /// extracted files, decrypted here as another tool would extract them, and the patch is encrypted with a key learned
    /// from one of them. The patch, decrypted the way the game does, holds the wrapped line, its file's own line-break
    /// escapes, and the speech and search copies.
    /// </summary>
    [TestMethod]
    public async Task Nikuniku_FromExtractedFiles_PatchDecryptsTheWayTheGameDoes()
    {
        string game = TestGames.FolderOrSkip("nikuniku");
        string[] gameArchives = Directory.GetFiles(game, "*.xp3");
        using var cli = new TestCli(new KiriKiriEngine());
        StringAssert.Contains((await cli.RunOkAsync("init", game, "--name", "Second Game")).Out, "Word wrap: not detected");
        string project = cli.ProjectDirectory("Second Game");
        string extracted = cli.Temp.Combine("extracted");
        await ExtractNikunikuAsync(game, extracted, ".scn", ".ks", ".tjs", ".otf", ".ttf");

        CliResult unpack = await cli.RunOkAsync("unpack", "--from-folder", extracted);
        // 17,417 scenario lines in 69 .scn files, 167 lines in 6 .ks scripts (help, config and test scenes), and 431
        // interface lines in 45 .tjs scripts (see Unpacked). A folder doesn't show that startup.tjs is read before any
        // patch, so its line counts here.
        StringAssert.Contains(unpack.Out, "Found 18,015 lines in 120 scripts.");
        StringAssert.Contains(unpack.Out, "Word wrap: 700 px with fonts/SourceHanSansJP-Bold.otf at 26 px");
        StringAssert.Contains(unpack.Out, "'vnt repack' will encrypt the patch to match, using the key of sysscn/SourceHanSansJP-Heavy.otf");

        await cli.RunOkAsync("export");
        const string id = "scn/s101.txt.scn#s0.t6";
        const string english = "By the laws of the human side, nearly every crime there is had been committed by their hands.";
        FakeGame.Translate(Path.Combine(project, "translation", "scn", "s101.txt.scn.json"), new() { [id] = english });
        StringAssert.Contains((await cli.RunOkAsync("import")).Out, "1 of 18,015 lines translated");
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

        byte[] donorPlain = File.ReadAllBytes(Path.Combine(extracted, "sysscn", "SourceHanSansJP-Heavy.otf"));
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
    /// Nikuniku's data.xp3 files with these extensions, decrypted with the keys in GARbro's database and laid out by
    /// their archive paths, as another tool would extract them.
    /// </summary>
    private static async Task ExtractNikunikuAsync(string game, string folder, params string[] extensions)
    {
        CxdecKnownBlock known = CxdecKnownBlocks.All.Single(k => k.Games.Any(g => g.Title == "Shiniyuku Kimi, Yakata ni Mebuku Zouo"));
        using Xp3Reader reader = Xp3Reader.Open(
            Path.Combine(game, "data.xp3"), new CxdecCipher(known.Scheme, known.ControlBlock, CxdecPlugin.Find(game)));
        foreach (Xp3Entry entry in reader.Xp3Entries.Where(e => extensions.Contains(Path.GetExtension(e.Path), StringComparer.OrdinalIgnoreCase)))
        {
            string file = Path.Combine(folder, entry.Path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await using FileStream output = File.Create(file);
            await reader.ExtractAsync(entry, output, CancellationToken.None);
        }
    }

    /// <summary>
    /// Meiki (dev-docs/games/meiki.md) keeps its story in KAG .ks scripts: the patched script stays UTF-16 with a byte
    /// order mark, and the wrapped line's breaks are written as [r].
    /// </summary>
    [TestMethod]
    public async Task Meiki_KsScripts_TranslatedLineIsWrappedWithKagLineBreaks()
    {
        string game = TestGames.FolderOrSkip("meiki");
        string[] gameArchives = Directory.GetFiles(game, "*.xp3");
        using var cli = new TestCli(new KiriKiriEngine());
        await cli.RunOkAsync("init", game, "--name", "Third Game");
        string project = cli.ProjectDirectory("Third Game");

        CliResult unpack = await cli.RunOkAsync("unpack");
        // 24,538 story lines in 97 .ks scripts, and 97 interface lines in 7 .tjs scripts (74 confirmed by an independent
        // regex probe; the rest are calls split over several lines, a question held in a variable, the font dialog's
        // title and prompt, and the "already running" message).
        StringAssert.Contains(unpack.Out, "Found 24,635 lines in 104 scripts.");
        // 214 in image/ and 5 in system/; faces (kao/), CGs (eff/) and gallery thumbnails (cg-sam/) are art.
        StringAssert.Contains(unpack.Out, "Found 219 interface images to edit");
        Assert.AreEqual("", unpack.Err, "No warnings for a normal unpack.");

        await cli.RunOkAsync("export");
        const string id = "scenario/scenario02-3.ks#label002730.0";
        const string english =
            "The moment the signal to start came, Futaba froze completely, unable to think of a single line to say on the stage.";
        FakeGame.Translate(Path.Combine(project, "translation", "scenario", "scenario02-3.ks.json"), new() { [id] = english });
        StringAssert.Contains((await cli.RunOkAsync("import")).Out, "1 of 24,635 lines translated");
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
