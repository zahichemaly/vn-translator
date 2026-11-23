using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.KiriKiri.Ks;
using Vnt.KiriKiri.Text;
using Vnt.KiriKiri.Xp3;

namespace Vnt.KiriKiri.Tests;

/// <summary>
/// Checks against the third test game (dev-docs/TEST-GAME3.md), whose story is in KAG .ks scripts. They run only when
/// VNT_TEST_GAME3 points to its folder; nothing in the game folder is changed.
/// </summary>
[TestClass]
public sealed class ThirdGameTests
{
    private static readonly GameProfile Profile = new(new System.Text.Json.Nodes.JsonObject());

    private static string GameOrSkip()
    {
        string? game = Environment.GetEnvironmentVariable("VNT_TEST_GAME3");
        if (string.IsNullOrEmpty(game))
        {
            Assert.Inconclusive("Set VNT_TEST_GAME3 to the third test game's folder to run this test.");
            return "";
        }

        return game;
    }

    private static async Task<Dictionary<string, byte[]>> ReadKsFilesAsync(string game)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using Xp3Reader reader = Xp3Reader.Open(Path.Combine(game, "data.xp3"));
        foreach (Xp3Entry entry in reader.Xp3Entries.Where(e => e.Path.EndsWith(".ks", StringComparison.OrdinalIgnoreCase)))
        {
            using var buffer = new MemoryStream();
            await reader.ExtractAsync(entry, buffer, CancellationToken.None);
            files[entry.Path] = buffer.ToArray();
        }

        return files;
    }

    [TestMethod]
    public async Task Inspect_FindsTheKsScripts()
    {
        string game = GameOrSkip();

        InspectionReport report = await new KiriKiriEngine().InspectAsync(game, null, CancellationToken.None);
        string findings = string.Join("\n", report.Findings);

        StringAssert.Contains(findings, "The archives aren't encrypted");
        StringAssert.Contains(findings, "Found 135 .ks scripts: the story text is in these.");
        StringAssert.Contains(findings, "loads patch.xp3 and numbered patches");
        StringAssert.Contains(findings, "Our patch will be named patch.xp3.");
    }

    [TestMethod]
    public async Task Scripts_HoldTheExpectedMessages()
    {
        string game = GameOrSkip();
        var format = new KsScriptFormat();
        var units = new List<TextUnit>();
        foreach ((string path, byte[] data) in await ReadKsFilesAsync(game))
        {
            units.AddRange(format.Extract(path, data, Profile));
        }

        // Checked independently: 24,505 label sections with text, 23 of them holding a second page; 24,514 [ps].
        Assert.AreEqual(24_527, units.Count(u => u.Id.StartsWith("scenario/", StringComparison.Ordinal)));
        Assert.AreEqual(24_538, units.Count, "Plus 11 lines of demo text in others/LayerMotionPlugin.ks.");
        Assert.AreEqual(14_271, units.Count(u => u.Speaker is not null), "Speakers from [name fn=…].");
        Assert.AreEqual(2_521, units.Sum(u => u.Source.Count(c => c == '\n')), "[r] shows as a line break.");
        Assert.AreEqual(23, units.Sum(u => u.Source.Split("{[l]}").Length - 1), "[l] inside a message is a placeholder.");
        Assert.AreEqual(units.Count, units.Select(u => u.Id).Distinct().Count(), "IDs are unique.");
        Assert.IsFalse(units.Any(u => u.Source.Contains("[rireki", StringComparison.Ordinal)), "Tags with a stray quote aren't text.");
    }

    [TestMethod]
    public async Task PuttingTheJapaneseBack_ChangesNoScript()
    {
        string game = GameOrSkip();
        var format = new KsScriptFormat();

        foreach ((string path, byte[] data) in await ReadKsFilesAsync(game))
        {
            IReadOnlyList<TextUnit> units = format.Extract(path, data, Profile);
            byte[] same = format.Inject(path, data, new PatchContent(units.ToDictionary(u => u.Id, u => u.Source), PatchContent.NoNames), Profile);
            Assert.AreSame(data, same, path);
        }
    }

    [TestMethod]
    public async Task TranslatingAMessage_ChangesOnlyItsTextAndTheNames()
    {
        string game = GameOrSkip();
        const string path = "scenario/scenario02-3.ks";
        byte[] original = (await ReadKsFilesAsync(game))[path];
        var format = new KsScriptFormat();
        IReadOnlyList<TextUnit> units = format.Extract(path, original, Profile);
        const string id = path + "#label002730.0";
        Assert.AreEqual("　いざ、スタートの合図が始まった瞬間。\n　双葉は凍りついてしまった。", units.Single(u => u.Id == id).Source);

        byte[] patched = format.Inject(
            path, original,
            new PatchContent(
                new Dictionary<string, string> { [id] = "The moment the signal to start came,\nFutaba froze." },
                new Dictionary<string, string> { ["双葉"] = "Futaba" }),
            Profile);

        IReadOnlyList<TextUnit> after = format.Extract(path, patched, Profile);
        Assert.AreEqual(units.Count, after.Count);
        for (int i = 0; i < units.Count; i++)
        {
            string expected = units[i].Id == id ? "The moment the signal to start came,\nFutaba froze." : units[i].Source;
            Assert.AreEqual(expected, after[i].Source, units[i].Id);
            Assert.AreEqual(units[i].Speaker == "双葉" ? "Futaba" : units[i].Speaker, after[i].Speaker, units[i].Id);
        }

        string text = KiriKiriText.Decode(patched).Text;
        StringAssert.Contains(text, "The moment the signal to start came,[r]Futaba froze.[ps]");
        StringAssert.Contains(text, "[name fn=\"Futaba\"]「…………！」[ps]");
        StringAssert.Contains(text, "[kao fn=\"倉科双葉_制服_8_恥ずかしがるkao\"]", "Only name tags change.");
    }
}
