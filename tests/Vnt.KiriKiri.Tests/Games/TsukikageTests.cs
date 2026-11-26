using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Text;
using Vnt.KiriKiri.Psb;
using Vnt.KiriKiri.Scn;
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

    /// <summary>The files of data.xp3 with the extension; the other archives hold pictures, movies and voices.</summary>
    private static async Task<Dictionary<string, byte[]>> ReadFilesAsync(string game, string extension)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using Xp3Reader reader = Xp3Reader.Open(Path.Combine(game, "data.xp3"));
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
}
