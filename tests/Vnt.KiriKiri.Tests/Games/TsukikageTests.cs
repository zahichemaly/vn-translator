using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Images;
using Vnt.Core.Models;
using Vnt.Core.Text;
using Vnt.KiriKiri.Psb;
using Vnt.KiriKiri.Scn;
using Vnt.KiriKiri.Stand;
using Vnt.KiriKiri.Text;
using Vnt.KiriKiri.Xp3;
using Vnt.Testing;

namespace Vnt.KiriKiri.Tests;

/// <summary>
/// Checks against Tsukikage (dev-docs/games/tsukikage.md), a KiriKiri Z game with compiled .scn scenarios and mostly
/// compiled system scripts. Its folder comes from the game map (tests/games.json); the tests are skipped when it isn't
/// on this PC. Nothing in the game folder is changed. The counts come from the independent probe
/// (.claude/skills/new-game-bringup/scripts/scn_survey.py).
/// </summary>
[TestClass]
public sealed class TsukikageTests
{
    private static readonly GameProfile Profile = new(new System.Text.Json.Nodes.JsonObject());

    private static string GameOrSkip() => TestGames.FolderOrSkip("tsukikage");

    /// <summary>
    /// The files of data.xp3, or another archive, whose names end with <paramref name="extension"/>. The other archives
    /// hold pictures, movies and voices, and fgimage.xp3 the sprites' information files too.
    /// </summary>
    private static async Task<Dictionary<string, byte[]>> ReadFilesAsync(string game, string extension, string archive = "data.xp3")
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using Xp3Reader reader = Xp3Reader.Open(Path.Combine(game, archive));
        foreach (Xp3Entry entry in reader.Xp3Entries.Where(e => e.Path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
        {
            using var buffer = new MemoryStream();
            await reader.ExtractAsync(entry, buffer, CancellationToken.None);
            files[entry.Path] = buffer.ToArray();
        }

        return files;
    }

    [TestMethod]
    public async Task Inspect_DescribesTheGame()
    {
        string game = GameOrSkip();
        var engine = new KiriKiriEngine();

        InspectionReport report = await engine.InspectAsync(game, null, CancellationToken.None);
        string findings = string.Join("\n", report.Findings);

        Assert.AreEqual(1.0, engine.Detect(game));
        Assert.AreEqual("KiriKiri Z (tuki2.exe)", report.Engine, "The fan patch's tuki2_EN.exe is listed too, but the game's own exe names it.");
        StringAssert.Contains(findings, "The archives aren't encrypted");
        StringAssert.Contains(findings, "Found 87 compiled .scn scenarios");
        StringAssert.Contains(findings, "3 files at the root of data.xp3 (AppConfig.tjs, currev.ini, startup.tjs) can't be replaced by a patch");
        Assert.AreEqual("patch.xp3", engine.ChoosePatchFileName(game));
        StringAssert.Contains(findings, "Our patch will be named patch.xp3.");
    }

    [TestMethod]
    public async Task EveryScnFile_SurvivesARoundTrip()
    {
        Dictionary<string, byte[]> files = await ReadFilesAsync(GameOrSkip(), ".scn");

        foreach ((string name, byte[] data) in files)
        {
            PsbDocument document = PsbDocument.Load(data);
            PsbDocument again = PsbDocument.Load(document.Save());
            Assert.IsTrue(PsbValue.StructuralEquals(document.File.Root, again.File.Root), name);
        }

        Assert.AreEqual(87, files.Count);
    }

    [TestMethod]
    public async Task Scenarios_HoldTheExpectedLines()
    {
        var format = new ScnScriptFormat();
        var units = new List<TextUnit>();
        int scripts = 0;
        foreach ((string name, byte[] data) in await ReadFilesAsync(GameOrSkip(), ".scn"))
        {
            IReadOnlyList<TextUnit> extracted = format.Extract(name, data, Profile);
            units.AddRange(extracted);
            scripts += extracted.Count > 0 ? 1 : 0;
        }

        Assert.AreEqual(87, scripts, "Every scenario has text; there are no data tables.");
        Assert.AreEqual(13_780, units.Count(u => u.Kind == TextKind.Dialogue));
        Assert.AreEqual(26, units.Count(u => u.Kind == TextKind.Choice));
        Assert.AreEqual(units.Count, units.Select(u => u.Id).Distinct().Count(), "IDs are unique.");
        Assert.AreEqual(4_908, units.Sum(u => u.Source.Count(c => c == '\n')), "The \\n escapes show as line breaks.");
        Assert.AreEqual(21, units.Select(u => u.Speaker).OfType<string>().Distinct().Count(), "Display names win over the 389 lines' internal names.");
        Assert.IsFalse(units.Any(u => ScnText.FindCodes(ScnText.WithoutPlaceholders(u.Source)).Any()), "No code is left outside a placeholder.");
    }

    [TestMethod]
    public async Task PuttingTheJapaneseBack_ChangesNoScenario()
    {
        var format = new ScnScriptFormat();
        foreach ((string name, byte[] data) in await ReadFilesAsync(GameOrSkip(), ".scn"))
        {
            IReadOnlyList<TextUnit> units = format.Extract(name, data, Profile);
            byte[] same = format.Inject(name, data, new PatchContent(units.ToDictionary(u => u.Id, u => u.Source), PatchContent.NoNames), Profile);
            Assert.IsTrue(PsbValue.StructuralEquals(PsbReader.Read(data).Root, PsbReader.Read(same).Root), name);
        }
    }

    /// <summary>
    /// 179 of the 221 .tjs scripts are compiled TJS2 bytecode, which vnt doesn't read, so the interface lines it offers
    /// come from the 42 plain ones (dev-docs/games/tsukikage.md).
    /// </summary>
    [TestMethod]
    public async Task MostSystemScripts_AreCompiled()
    {
        Dictionary<string, byte[]> scripts = await ReadFilesAsync(GameOrSkip(), ".tjs");

        Assert.AreEqual(221, scripts.Count);
        Assert.AreEqual(179, scripts.Values.Count(s => s.AsSpan().StartsWith("TJS2"u8)));
    }

    /// <summary>
    /// The text a player saw left in Japanese by the first patch (dev-docs/games/tsukikage.md): the flowchart in
    /// main/scnchartdata.tjs, as a line-by-line probe counts it, and the question dialogs' messages, the edit modes'
    /// help lines and the flowchart's note for an unread scene in main/custom.tjs and default.tjs.
    /// </summary>
    [TestMethod]
    public async Task TheFlowchartAndDialogMessages_AreOffered()
    {
        Dictionary<string, byte[]> scripts = await ReadFilesAsync(GameOrSkip(), ".tjs");
        var format = new Vnt.KiriKiri.Tjs.TjsScriptFormat();
        IReadOnlyList<TextUnit> Units(string path) => format.Extract(path, scripts[path], Profile);

        IReadOnlyList<TextUnit> chart = Units("main/scnchartdata.tjs");
        string[] kinds = [.. chart.GroupBy(u => u.Context.Note!.Split(' ')[1].TrimEnd(':')).Select(g => $"{g.Key} {g.Count()}")];
        CollectionAssert.AreEquivalent(
            new[] { "date 27", "heading 85", "scene 88", "chapter 9", "box 81", "choice 23" }, kinds,
            "Dates, headings, scene summaries (227 literals), chapters, box labels and choices, less one of only \"…\": "
            + string.Join(", ", kinds));
        StringAssert.StartsWith(
            chart.Single(u => u.Id == "main/scnchartdata.tjs#10.0").Source,
            "子供の頃を過ごした街に帰ってきた。久しぶりに再会した零は身体が成長していても零のままだった",
            "A summary is one line, its literals joined where each filled up.");

        IReadOnlyList<TextUnit> custom = Units("main/custom.tjs");
        Assert.AreEqual(16, custom.Count(u => u.Context.Line is >= 182 and <= 197 && u.Context.Note == "yes/no question"), "AskTitle … AskMove.");
        Assert.AreEqual(4, custom.Count(u => u.Context.Line is >= 1080 and <= 1083 && u.Context.Note == "help text"), "_editHelpText.");
        Assert.AreEqual("※未読シナリオです", Units("main/default.tjs").Single(u => u.Context.Note == "message").Source);
    }

    /// <summary>
    /// The sprite viewer's outfit and expression names (dev-docs/games/tsukikage.md): KAGEX's sprite information files in
    /// fgimage.xp3, 173 names in 13 files as an independent probe (info_count.py) counts them. They're offered because
    /// main/custom.tjs draws them as text, through drawDressText and drawFaceText, which look up their translations.
    /// </summary>
    [TestMethod]
    public async Task TheSpriteViewersNames_AreOffered()
    {
        string game = GameOrSkip();
        var format = new StandInfoFormat();
        Dictionary<string, byte[]> info = await ReadFilesAsync(game, "_info.txt", "fgimage.xp3");
        List<TextUnit> units = [.. info.SelectMany(f => format.Extract(f.Key, f.Value, Profile))];

        Assert.AreEqual(13, info.Count);
        Assert.AreEqual(173, units.Count);
        string[] names = [.. units.Select(u => u.Source).Distinct()];
        Assert.AreEqual(40, names.Length, "10 outfits and 30 expressions.");
        CollectionAssert.IsSubsetOf(new[] { "私服", "制服", "着物", "裸", "通常", "ジト目", "爆笑", "笑顔２" }, names);

        const string Custom = "main/custom.tjs";
        byte[] custom = (await ReadFilesAsync(game, ".tjs"))[Custom];
        var tjs = new Vnt.KiriKiri.Tjs.TjsScriptFormat();
        Assert.IsTrue(tjs.ShowsKeys(Custom, custom));
        string patched = KiriKiriText.Decode(tjs.Inject(Custom, custom, new PatchContent(
            new Dictionary<string, string>(), PatchContent.NoNames, null, new Dictionary<string, string> { ["ジト目"] = "Half-lidded" }), Profile)).Text;
        StringAssert.Contains(patched, "function drawDressText(lay, text) { text = global.vntShownKey(text);\r\n");
        StringAssert.Contains(patched, "function drawFaceText(lay, text) { text = global.vntShownKey(text);\r\n");
        Assert.AreEqual(2, patched.Split("global.vntShownKey(text)").Length - 1, "Only the viewer's two.");
        StringAssert.Contains(patched, "\r\nvar vntShownKeys = %[\r\n\t\"ジト目\" => \"Half-lidded\",\r\n");
    }

    [TestMethod]
    public async Task WrapDefaults_ComeFromConfigTjs()
    {
        string game = GameOrSkip();
        using var temp = new TempDirectory();
        var engine = new KiriKiriEngine();

        WrapSettings? wrap = await engine.SuggestWrapAsync(game, temp.Root, null, CancellationToken.None);

        Assert.IsNotNull(wrap);
        Assert.AreEqual(WrapMode.Proportional, wrap.Mode);
        Assert.AreEqual("fonts/SourceHanSansJP-Bold.otf", wrap.Font, "Config.tjs: 源ノ角ゴシックB.");
        Assert.AreEqual(26, wrap.FontSize);
        Assert.AreEqual(700, wrap.Width, "Config.tjs: 768 px window − 2 × 8 px margins − 2 characters of 26 px.");
        Assert.AreEqual(80, wrap.MinScale, "Long lines may shrink to 80%.");
        Assert.IsTrue(wrap.CreateMeasurer(temp.Root, engine.LoadFont).Width('A') > 0, "The OpenType (CFF) font loads.");
    }

    /// <summary>
    /// Every menu is a .pimg in uipsd/ (dev-docs/games/tsukikage.md, "Menu pictures"), and every layer with a picture is
    /// offered, named by its groups like the .func files name it. The counts, sizes and pixels come from the independent
    /// probe (pimg_survey.py, survey and hashes): 299 TLG5 pictures in 12 files.
    /// </summary>
    [TestMethod]
    public async Task MenuPictures_AreOfferedLayerByLayer()
    {
        Dictionary<string, byte[]> files = await ReadFilesAsync(GameOrSkip(), ".pimg");
        IImageContainerFormat format = new KiriKiriEngine().ImageContainers.Single();

        Dictionary<string, IImageContainer> menus = files.ToDictionary(f => Path.GetFileName(f.Key), f => format.Open(f.Value));

        var expected = new Dictionary<string, int>
        {
            ["backlog.pimg"] = 17, ["dialog.pimg"] = 5, ["extra.pimg"] = 80, ["extra_stand.pimg"] = 24, ["flowchart.pimg"] = 32,
            ["message.pimg"] = 5, ["novel.pimg"] = 4, ["option.pimg"] = 53, ["quickmenu.pimg"] = 7, ["saveload.pimg"] = 60,
            ["shortcuthelp.pimg"] = 3, ["title.pimg"] = 9,
        };
        CollectionAssert.AreEquivalent(expected, menus.ToDictionary(m => m.Key, m => m.Value.Pictures.Count));
        Assert.IsTrue(files.Keys.All(path => path.StartsWith("uipsd/", StringComparison.Ordinal)));

        (string Name, string Size, string Sha256)[] title =
        [
            ("title/ロゴ", "614x111", "6c27349463c9ef02"),
            ("title/クリア後", "614x170", "3e36a735fb6e3cd0"),
            ("title/解放の羽", "590x134", "b566128a0cbe7708"),
            ("title/buttons/main/off", "178x330", "2c1df7d3bd1692f8"),
            ("title/buttons/main/over", "178x330", "faf476437ef77669"),
            ("title/buttons/main/on", "178x330", "48eca854b3d4713d"),
            ("title/buttons/extra/off", "205x229", "dd355af60d9be4cd"),
            ("title/buttons/extra/over", "205x229", "cf31573f24af9d7a"),
            ("title/buttons/extra/on", "205x229", "bb5d14d0edb526a0"),
        ];
        IImageContainer titleMenu = menus["title.pimg"];
        CollectionAssert.AreEqual(title.Select(t => t.Name).ToArray(), titleMenu.Pictures.ToArray());
        foreach ((string name, string size, string sha256) in title)
        {
            RgbaImage picture = titleMenu.Decode(name);
            Assert.AreEqual(size, $"{picture.Width}x{picture.Height}", name);
            Assert.AreEqual(sha256, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(picture.Pixels))[..16], name);
        }
    }

    /// <summary>
    /// Each menu written back: with nothing edited it's the same file; with one picture edited, every other picture
    /// keeps its bytes and the value tree is unchanged; with every picture written again, each has the same pixels.
    /// </summary>
    [TestMethod]
    public async Task MenuPictures_SurviveARoundTrip()
    {
        IImageContainerFormat format = new KiriKiriEngine().ImageContainers.Single();
        foreach ((string path, byte[] data) in await ReadFilesAsync(GameOrSkip(), ".pimg"))
        {
            IImageContainer menu = format.Open(data);
            CollectionAssert.AreEqual(data, menu.Replace(new Dictionary<string, RgbaImage>()), path);

            string first = menu.Pictures[0];
            RgbaImage edited = menu.Decode(first);
            Array.Reverse(edited.Pixels);
            byte[] one = menu.Replace(new Dictionary<string, RgbaImage> { [first] = edited });
            PsbFile before = PsbReader.Read(data), after = PsbReader.Read(one);
            Assert.IsTrue(PsbValue.StructuralEquals(before.Root, after.Root), path);
            int changed = Enumerable.Range(0, before.Resources.Count).Count(i => !before.Resources[i].AsSpan().SequenceEqual(after.Resources[i]));
            Assert.AreEqual(1, changed, path);
            CollectionAssert.AreEqual(edited.Pixels, format.Open(one).Decode(first).Pixels, path);

            Dictionary<string, RgbaImage> all = menu.Pictures.ToDictionary(n => n, menu.Decode);
            IImageContainer again = format.Open(menu.Replace(all));
            CollectionAssert.AreEqual(menu.Pictures.ToArray(), again.Pictures.ToArray(), path);
            foreach ((string name, RgbaImage picture) in all)
            {
                CollectionAssert.AreEqual(picture.Pixels, again.Decode(name).Pixels, $"{path}: {name}");
            }
        }
    }
}
