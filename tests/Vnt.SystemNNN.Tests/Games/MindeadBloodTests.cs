using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.SystemNNN.Spt;
using Vnt.Testing;

namespace Vnt.SystemNNN.Tests.Games;

/// <summary>
/// Checks against MinDeaD BlooD (dev-docs/games/mindead-blood.md), the SystemNNN game of the game map. Its folder comes
/// from the map (tests/games.json); the tests are skipped when it isn't on this PC. Nothing in the game folder is
/// changed. The counts come from the evaluation's probes (spt.py and survey_for_notes.py), which read the scripts on
/// their own.
/// </summary>
[TestClass]
public sealed class MindeadBloodTests
{
    private static string GameOrSkip() => TestGames.FolderOrSkip("mindead-blood");

    private static IEnumerable<(string Name, byte[] Data)> Scripts(string game) =>
        Directory.EnumerateFiles(Path.Combine(game, "spt"), "*.spt").Order(StringComparer.Ordinal).Select(f => (Path.GetFileName(f), File.ReadAllBytes(f)));

    /// <summary>
    /// 40 scripts, 28 with text: 38,285 messages (37,855 + 85 + 345 of the three message commands), and 41 choices with
    /// 93 options, 3 of them with a question.
    /// </summary>
    [TestMethod]
    public void TheScripts_HoldTheMessagesAndChoicesTheProbesCounted()
    {
        List<SptFile> scripts = [.. Scripts(GameOrSkip()).Select(s => SptFile.Read(s.Data))];

        Assert.AreEqual(40, scripts.Count);
        Assert.AreEqual(28, scripts.Count(s => s.Texts.Count > 0));
        Assert.AreEqual(38_285, scripts.Sum(s => s.Commands.OfType<SptMessage>().Count()));
        Assert.AreEqual(38_285, scripts.Sum(s => s.Texts.Count), "Every text is a message.");
        List<SptChoice> choices = [.. scripts.SelectMany(s => s.Commands.OfType<SptChoice>())];
        Assert.AreEqual(41, choices.Count);
        Assert.AreEqual(93, choices.Sum(c => c.Options.Count));
        Assert.AreEqual(3, choices.Count(c => c.Prompt is not null));
    }

    /// <summary>
    /// Every script rebuilds byte for byte when nothing changes, and reads back with the same code when every string
    /// changes length.
    /// </summary>
    [TestMethod]
    public void EveryScript_Rebuilds()
    {
        foreach ((string name, byte[] data) in Scripts(GameOrSkip()))
        {
            SptFile script = SptFile.Read(data);
            CollectionAssert.AreEqual(data, script.Build(script.Texts, script.Symbols), name);
            if (script.Texts.Count == 0)
            {
                continue;
            }

            List<byte[]> texts = [.. script.Texts.Select((t, i) => NnnText.ShiftJis.GetBytes($"Line {i} of {name}, longer than before.\r\n"))];
            SptFile rebuilt = SptFile.Read(script.Build(texts, script.Symbols));
            CollectionAssert.AreEqual(SptBuilder.Describe(script), SptBuilder.Describe(rebuilt), name);
            Assert.AreEqual($"Line 0 of {name}, longer than before.\r\n", NnnText.Decode(rebuilt.Texts[0]), name);
            Assert.AreEqual(script.Records.Count, rebuilt.Records.Count, name);
        }
    }

    /// <summary>
    /// The speakers: 218 names on 19,157 messages, しずる on 4,130, as name_counts.py counts them with vnt's rule. The
    /// notes' survey counted 220 on 19,159: it also took a row followed by an empty row, and the one narration row
    /// followed by speech (途端に…巻き起こり、).
    /// </summary>
    [TestMethod]
    public void TheSpeakers_AreTheMessagesFirstRows()
    {
        var format = new SptScriptFormat();
        var profile = new GameProfile(new JsonObject());
        List<TextUnit> units = [.. Scripts(GameOrSkip()).SelectMany(s => format.Extract("spt/" + s.Name, s.Data, profile))];

        List<string> speakers = [.. units.Select(u => u.Speaker).OfType<string>()];
        Assert.AreEqual(218, speakers.Distinct().Count());
        Assert.AreEqual(19_157, speakers.Count);
        Assert.AreEqual(4_130, speakers.Count(s => s == "しずる"));
        Assert.AreEqual(38_285, units.Count(u => u.Kind == TextKind.Dialogue));
        Assert.AreEqual(96, units.Count(u => u.Kind == TextKind.Choice), "93 options and 3 questions.");
    }

    /// <summary>
    /// The texts the engine draws from its settings files, which single-byte mode shows as garbage unless translated:
    /// the 8 values with Japanese under the keys it draws, as fxf_japanese.py lists every init2\*.fxf value with Japanese.
    /// The backlog's heading and its rule keep their colour codes.
    /// </summary>
    [TestMethod]
    public void TheSettingsFiles_HoldTheTextsTheEngineDraws()
    {
        string game = GameOrSkip();
        var format = new NnnSettingsTextFormat();
        var profile = new GameProfile(new JsonObject());
        List<TextUnit> units = [.. Directory.EnumerateFiles(Path.Combine(game, "init2"), "*.fxf").Order(StringComparer.Ordinal)
            .SelectMany(f => format.Extract("init2/" + Path.GetFileName(f), File.ReadAllBytes(f), profile))];

        CollectionAssert.AreEquivalent(
            new[]
            {
                "init2/backlog.fxf#barMessage", "init2/backlog.fxf#firstMessage1",
                "init2/config.fxf#windowMessage1", "init2/config.fxf#windowMessage3", "init2/config.fxf#windowMessage4",
                "init2/config.fxf#nameWindowMessage", "init2/listenBGM.fxf#cannotMusicName", "init2/selectmessage.fxf#backlogMessage",
            },
            units.Select(u => u.Id).ToArray());
        Assert.AreEqual("{#赤}" + new string('―', 25), units.Single(u => u.Id.EndsWith("#barMessage", StringComparison.Ordinal)).Source);
        Assert.AreEqual("{#心}選択肢", units.Single(u => u.Id.EndsWith("#backlogMessage", StringComparison.Ordinal)).Source);
    }
}
