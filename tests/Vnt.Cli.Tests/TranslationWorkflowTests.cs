using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core.Models;
using Vnt.Core.Text;

namespace Vnt.Cli.Tests;

/// <summary>Names, word wrap, status, validate and the wrap test, on the fake engine.</summary>
[TestClass]
public sealed class TranslationWorkflowTests
{
    private const string Ch01 = "scenario/ch01.fakescript";
    private const string Ch02 = "scenario/ch02.fakescript";

    private static void AssertMentions(string text, string expected) =>
        Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), $"Expected '{expected}' in:\n{text}");

    private static string TranslationFile(string project, string script) =>
        Path.Combine(project, "translation", script.Replace('/', Path.DirectorySeparatorChar) + ".json");

    private static async Task<(TestCli Cli, string Game, string Project)> ExportedAsync(FakeEngine? engine = null)
    {
        var cli = new TestCli(engine);
        string game = FakeGame.Create(cli.Temp);
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        return (cli, game, cli.ProjectDirectory("Some Game"));
    }

    private static void TranslateName(string project, string source, string translation)
    {
        string path = Path.Combine(project, "translation", "names.json");
        JsonNode root = JsonNode.Parse(File.ReadAllText(path))!;
        foreach (JsonNode? entry in root["names"]!.AsArray())
        {
            if (entry!["source"]!.GetValue<string>() == source)
            {
                entry["translation"] = translation;
            }
        }

        File.WriteAllText(path, root.ToJsonString());
    }

    private static void SetWrap(string project, WrapSettings wrap)
    {
        string path = Path.Combine(project, "project.json");
        JsonNode root = JsonNode.Parse(File.ReadAllText(path))!;
        root["wrap"] = new JsonObject
        {
            ["mode"] = wrap.Mode.ToString().ToLowerInvariant(),
            ["width"] = wrap.Width,
            ["maxLines"] = wrap.MaxLines,
            ["minScale"] = wrap.MinScale,
            ["kinds"] = new JsonArray("dialogue"),
        };
        File.WriteAllText(path, root.ToJsonString());
    }

    [TestMethod]
    public async Task Names_AreListedTranslatedOnceAndAppliedEverywhere()
    {
        (TestCli cli, string game, string project) = await ExportedAsync();
        using (cli)
        {
            string names = File.ReadAllText(Path.Combine(project, "translation", "names.json"));
            AssertMentions(names, "\"source\": \"ハル\"");
            AssertMentions(names, "\"lines\": 2");
            Assert.IsTrue(File.Exists(Path.Combine(project, "glossary.json")), "export creates an empty glossary.");

            TranslateName(project, "ハル", "Haru");
            AssertMentions((await cli.RunOkAsync("import")).Out, "Speaker names: 1 of 2 translated.");

            CliResult repack = await cli.RunOkAsync("repack");
            AssertMentions(repack.Out, "Patched 1 script with 0 translated lines and 1 speaker name.");

            await cli.RunOkAsync("install");
            Dictionary<string, string> files = FakeGame.ReadArchive(Path.Combine(game, "patch2.fakearc"));
            Assert.AreEqual("*start\nHaru: おはよう！\n今日はいい天気だ。\n# not a line\nHaru: 行こう。\n", files[Ch01]);
            Assert.IsFalse(files.ContainsKey(Ch02), "Chapter 2 has no Haru and no translations, so it isn't patched.");

            // A second export keeps the name translation.
            await cli.RunOkAsync("export");
            AssertMentions(File.ReadAllText(Path.Combine(project, "translation", "names.json")), "\"translation\": \"Haru\"");
        }
    }

    [TestMethod]
    public async Task Init_SavesTheDetectedWordWrap_AndRepackWrapsDialogue()
    {
        var engine = new FakeEngine { SuggestedWrap = new WrapSettings { Mode = WrapMode.Fixed, Width = 16, MaxLines = 2, Kinds = [TextKind.Dialogue] } };
        using var cli = new TestCli(engine);
        string game = FakeGame.Create(cli.Temp);
        string project = cli.ProjectDirectory("Some Game");

        AssertMentions((await cli.RunOkAsync("init", game)).Out, "Word wrap: 16 columns, up to 2 lines (detected from the game");
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, Ch01), new() { [$"{Ch01}#0002"] = "What lovely weather we have today." });
        await cli.RunOkAsync("import");
        await cli.RunOkAsync("repack");
        await cli.RunOkAsync("install");

        string patched = FakeGame.ReadArchive(Path.Combine(game, "patch2.fakearc"))[Ch01];
        AssertMentions(patched, "What lovely / weather we have / today.");
    }

    [TestMethod]
    public async Task LinesTooLongForTheWindow_AreDrawnSmaller()
    {
        // 16 columns and 1 line: "What lovely weather" (19 columns) fits at 80%, the next size down from 85%.
        var engine = new FakeEngine
        {
            SuggestedWrap = new WrapSettings { Mode = WrapMode.Fixed, Width = 16, MaxLines = 1, MinScale = 50, Kinds = [TextKind.Dialogue] },
        };
        using var cli = new TestCli(engine);
        string game = FakeGame.Create(cli.Temp);
        string project = cli.ProjectDirectory("Some Game");
        AssertMentions((await cli.RunOkAsync("init", game)).Out, "up to 1 lines, longer ones drawn down to 50%");
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, Ch01), new()
        {
            [$"{Ch01}#0002"] = "What lovely weather",
            [$"{Ch01}#0003"] = "Let's go, there is so much to see and so little time today.",
        });

        CliResult validate = await cli.RunOkAsync("validate");
        AssertMentions(validate.Out, $"warning: {Ch01}#0003: needs 5 lines even drawn at 50%, but the message window shows 1");
        AssertMentions(validate.Out, "1 line too long for the message window at the normal size will be drawn smaller to fit.");

        await cli.RunOkAsync("import");
        AssertMentions((await cli.RunOkAsync("repack")).Out, "1 line too long for the message window at the normal size is drawn smaller to fit (down to 80%).");
        await cli.RunOkAsync("install");

        string patched = FakeGame.ReadArchive(Path.Combine(game, "patch2.fakearc"))[Ch01];
        AssertMentions(patched, "{size 80%}What lovely weather");
        AssertMentions(patched, "Let's go, there / is so much to / see and so / little time / today."); // Too long even shrunk: full size.
    }

    [TestMethod]
    public async Task ConfigWrapMinScale_SetsTheSmallestSize()
    {
        var engine = new FakeEngine { SuggestedWrap = new WrapSettings { Mode = WrapMode.Fixed, Width = 40 } };
        using var cli = new TestCli(engine);
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));

        AssertMentions((await cli.RunOkAsync("config", "wrap-min-scale", "85%")).Out, "longer ones drawn down to 85%");
        Assert.IsFalse((await cli.RunOkAsync("config", "wrap-min-scale", "100")).Out.Contains("drawn down", StringComparison.Ordinal));
        Assert.AreEqual(ExitCodes.Usage, (await cli.RunAsync("config", "wrap-min-scale", "20")).Code);
    }

    [TestMethod]
    public async Task Status_ShowsProgressPerScript()
    {
        (TestCli cli, _, string project) = await ExportedAsync();
        using (cli)
        {
            FakeGame.Translate(TranslationFile(project, Ch01), new() { [$"{Ch01}#0001"] = "Good morning!" });

            CliResult status = await cli.RunOkAsync("status");

            AssertMentions(status.Out, "SCRIPT  ");
            AssertMentions(status.Out, "  LINES  TRANSLATED  REVIEWED  MACHINE");
            AssertMentions(status.Out, Ch01);
            AssertMentions(status.Out, "Total: 1 of 5 lines translated (20.0%).");
            AssertMentions(status.Out, "Speaker names: 0 of 2 translated.");
        }
    }

    [TestMethod]
    public async Task Validate_ReportsErrorsAndWarnings()
    {
        (TestCli cli, _, string project) = await ExportedAsync();
        using (cli)
        {
            SetWrap(project, new WrapSettings { Mode = WrapMode.Fixed, Width = 10, MaxLines = 1 });
            File.WriteAllText(Path.Combine(project, "glossary.json"),
                """{ "terms": [ { "source": "天気", "translation": "weather" } ] }""");
            FakeGame.Translate(TranslationFile(project, Ch01), new()
            {
                [$"{Ch01}#0001"] = "# Good morning!",
                [$"{Ch01}#0002"] = "The sky is so nice and blue today.",
            });

            CliResult validate = await cli.RunAsync("validate");

            Assert.AreEqual(ExitCodes.Error, validate.Code);
            AssertMentions(validate.Out, $"error: {Ch01}#0001: starts with '#'");
            AssertMentions(validate.Out, $"warning: {Ch01}#0002: needs 4 lines, but the message window shows 1");
            AssertMentions(validate.Out, $"warning: {Ch01}#0002: the Japanese has '天気', but the translation doesn't use 'weather'");
            AssertMentions(validate.Out, $"warning: {Ch01}#0001: needs 2 lines, but the message window shows 1");
            AssertMentions(validate.Out, "Checked 2 translated lines: 1 error, 3 warnings.");
            AssertMentions(validate.Out, "Not translated yet: 3 lines and 2 speaker names.");
        }
    }

    [TestMethod]
    public async Task Validate_WarnsAboutLinesWithAnError_AndNotesInPlaceOfTheEnglish()
    {
        (TestCli cli, _, string project) = await ExportedAsync();
        using (cli)
        {
            FakeGame.SetErrors(TranslationFile(project, Ch01), new() { [$"{Ch01}#0001"] = "The model refused (policy)." });
            FakeGame.Translate(TranslationFile(project, Ch01), new() { [$"{Ch01}#0002"] = "[Not translated]" });

            CliResult validate = await cli.RunOkAsync("validate");

            AssertMentions(validate.Out, $"warning: {Ch01}#0001: the last 'vnt translate' couldn't translate it. The model refused (policy).");
            AssertMentions(validate.Out, $"warning: {Ch01}#0002: the English is only the note \"[Not translated]\", not a translation, and the game would show it");
            AssertMentions(validate.Out, "Checked 1 translated line: 0 errors, 2 warnings.");
            AssertMentions(validate.Out, "1 line has an error from 'vnt translate', in its \"error\" field.");
        }
    }

    [TestMethod]
    public async Task Validate_AcceptsAGlossaryTermBrokenAcrossLines()
    {
        (TestCli cli, _, string project) = await ExportedAsync();
        using (cli)
        {
            File.WriteAllText(Path.Combine(project, "glossary.json"),
                """{ "terms": [ { "source": "天気", "translation": "fine weather" } ] }""");
            FakeGame.Translate(TranslationFile(project, Ch01), new() { [$"{Ch01}#0002"] = "Such fine\nweather today." });

            CliResult validate = await cli.RunOkAsync("validate");

            AssertMentions(validate.Out, "Checked 1 translated line: 0 errors, 0 warnings.");
        }
    }

    [TestMethod]
    public async Task Validate_WithoutProblems_Succeeds()
    {
        (TestCli cli, _, string project) = await ExportedAsync();
        using (cli)
        {
            FakeGame.Translate(TranslationFile(project, Ch01), new() { [$"{Ch01}#0001"] = "Good morning!" });

            CliResult validate = await cli.RunOkAsync("validate");

            AssertMentions(validate.Out, "Checked 1 translated line: 0 errors, 0 warnings.");
        }
    }

    [TestMethod]
    public async Task WrapTest_ReplacesTheFirstLinesWithARulerAndASample()
    {
        var engine = new FakeEngine { SuggestedWrap = new WrapSettings { Mode = WrapMode.Fixed, Width = 40 } };
        using var cli = new TestCli(engine);
        string game = FakeGame.Create(cli.Temp);
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");

        CliResult test = await cli.RunOkAsync("repack", "--wrap-test");

        AssertMentions(test.Out, "Built a word-wrap test patch");
        AssertMentions(test.Out, "Set wrap.width in project.json to that count x 1 columns.");
        await cli.RunOkAsync("install");
        string patched = FakeGame.ReadArchive(Path.Combine(game, "patch2.fakearc"))[Ch01];
        AssertMentions(patched, "ハル: 1234567890123456789012345678901234567890");
        AssertMentions(patched, "This line shows how vnt wraps English / text");
        AssertMentions(patched, "End of the word-wrap test.");
    }

    [TestMethod]
    public async Task WrapTest_UsesTheFirstStoryScript_OrTheOneAskedFor()
    {
        // Games also have menu and demo scripts, which may sort first but aren't shown when a new game starts.
        var engine = new FakeEngine { SuggestedWrap = new WrapSettings { Mode = WrapMode.Fixed, Width = 40 } };
        using var cli = new TestCli(engine);
        string game = FakeGame.Create(cli.Temp);
        FakeGame.WriteArchive(Path.Combine(game, "patch2.fakearc"), new() { ["a/menu.fakescript"] = "設定\n音量\n画面\n" });
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");

        AssertMentions((await cli.RunOkAsync("repack", "--wrap-test")).Out, $"the first lines of {Ch01} are replaced");
        AssertMentions(
            (await cli.RunOkAsync("repack", "--wrap-test", "--script", "a/menu.fakescript")).Out,
            "the first lines of a/menu.fakescript are replaced");
        AssertMentions((await cli.RunAsync("repack", "--wrap-test", "--script", "missing.fakescript")).Err, "No script named 'missing.fakescript'");
    }

    [TestMethod]
    public async Task WrapTest_KeepsTheSampleInTheWindow_AndShowsAShrunkLine()
    {
        var engine = new FakeEngine { SuggestedWrap = new WrapSettings { Mode = WrapMode.Fixed, Width = 40, MaxLines = 2, MinScale = 80 } };
        using var cli = new TestCli(engine);
        string game = FakeGame.Create(cli.Temp);
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");

        CliResult test = await cli.RunOkAsync("repack", "--wrap-test");

        AssertMentions(test.Out, "The third line is too long for the window at the normal size, so it's drawn at ");
        await cli.RunOkAsync("install");
        string[] lines = FakeGame.ReadArchive(Path.Combine(game, "patch2.fakearc"))[Ch01].Split('\n');
        string sample = lines.Single(l => l.Contains("This line shows", StringComparison.Ordinal));
        Assert.AreEqual(2, sample.Split(" / ").Length, $"The sample is cut to the window's 2 lines: {sample}");
        string shrunk = lines.Single(l => l.Contains("{size ", StringComparison.Ordinal));
        StringAssert.Contains(shrunk, "This line is too long for the window");
        Assert.IsTrue(shrunk.Split(" / ").Length <= 2, shrunk);
    }

    [TestMethod]
    public async Task ConfigWrap_RedetectsSetsTheWidthAndTurnsWrapOff()
    {
        var engine = new FakeEngine { SuggestedWrap = new WrapSettings { Mode = WrapMode.Fixed, Width = 40 } };
        using var cli = new TestCli(engine);
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));

        AssertMentions((await cli.RunOkAsync("config", "wrap-width", "36")).Out, "Word wrap: 36 columns");
        AssertMentions((await cli.RunOkAsync("config", "wrap", "auto")).Out, "Word wrap: 40 columns");
        AssertMentions((await cli.RunOkAsync("config", "wrap", "off")).Out, "Word wrap: off");
        AssertMentions((await cli.RunAsync("config", "wrap-width", "36")).Err, "Word wrap is off");
        Assert.AreEqual(ExitCodes.Usage, (await cli.RunAsync("config", "wrap-width", "wide")).Code);
    }

    [TestMethod]
    public async Task Import_SkipsLinesWithBrokenPlaceholders()
    {
        using var cli = new TestCli();
        string game = FakeGame.Create(cli.Temp);
        FakeGame.WriteArchive(Path.Combine(game, "patch.fakearc"), new() { [Ch02] = "ナツ: 待って{%D500}行かないで\n" });
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, Ch02), new() { [$"{Ch02}#0001"] = "Wait, don't go" });

        CliResult import = await cli.RunOkAsync("import");

        AssertMentions(import.Err, "placeholders don't match the Japanese (missing {%D500})");
        AssertMentions(import.Out, "0 of 4 lines translated");
    }

    [TestMethod]
    public async Task LongLines_AreSplitIntoMessages_ByFormatsThatCan()
    {
        var engine = new FakeEngine();
        engine.Format.CanSplitMessages = true;
        (TestCli cli, string game, string project) = await ExportedAsync(engine);
        using TestCli owned = cli;
        SetWrap(project, new WrapSettings { Mode = WrapMode.Fixed, Width = 10, MaxLines = 2 });
        FakeGame.Translate(TranslationFile(project, Ch01), new()
        {
            [$"{Ch01}#0001"] = "one two three four five six",
            [$"{Ch01}#0003"] = "short",
        });

        CliResult validate = await cli.RunOkAsync("validate");
        AssertMentions(validate.Out, "0 warnings");
        AssertMentions(validate.Out, "1 line too long for the message window will be split into several messages");

        await cli.RunOkAsync("import");
        AssertMentions((await cli.RunOkAsync("repack")).Out, "1 line too long for the message window is split into several messages");
        await cli.RunOkAsync("install");
        string chapter = FakeGame.ReadArchive(Path.Combine(game, "patch2.fakearc"))[Ch01];
        AssertMentions(chapter, "ハル: one two / three four || five six\n");
        AssertMentions(chapter, "ハル: short\n");
    }

    [TestMethod]
    public async Task Validate_ReportsNamesTheFormatCantShow()
    {
        (TestCli cli, _, string project) = await ExportedAsync();
        using TestCli owned = cli;
        TranslateName(project, "ハル", "Haru #1");

        CliResult validate = await cli.RunAsync("validate");

        Assert.AreEqual(1, validate.Code);
        AssertMentions(validate.Out + validate.Err, "the name 'Haru #1': '#' would start a comment");
    }

    /// <summary>
    /// A table the game looks speakers up in by name, like Shiina Rio's faces, takes the translated names, in the archive
    /// it came from (here the official patch's). It stays out of the patch while no name of it is translated, and
    /// validate reports a name it has no room for.
    /// </summary>
    [TestMethod]
    public async Task TranslatedNames_GoIntoTheTablesTheGameLooksSpeakersUpIn()
    {
        using var cli = new TestCli(new FakeEngine { ReplacesArchive = true });
        string game = FakeGame.Create(cli.Temp);
        const string table = "tables/faces.fakenames";
        FakeGame.AddToArchive(Path.Combine(game, "patch.fakearc"), new() { [table] = System.Text.Encoding.UTF8.GetBytes("ハル=HARU\nアキ=AKI\n") });
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);
        await cli.RunOkAsync("unpack");
        await cli.RunOkAsync("export");
        string build = Path.Combine(project, "build");

        TranslateName(project, "ナツ", "Natsu");
        await cli.RunOkAsync("import");
        CliResult untouched = await cli.RunOkAsync("repack");
        Assert.IsFalse(untouched.Out.Contains(table, StringComparison.Ordinal), untouched.Out);
        Assert.AreEqual("ハル=HARU\nアキ=AKI\n", FakeGame.ReadArchive(Path.Combine(build, "patch.fakearc"))[table], "No name of the table is translated.");

        TranslateName(project, "ハル", "Haruhiko-sama");
        CliResult validate = await cli.RunAsync("validate");
        Assert.AreEqual(1, validate.Code);
        AssertMentions(validate.Out, $"error: ハル: the name 'Haruhiko-sama': longer than {FakeNameTableFormat.Room} characters, the room in faces.fakenames");

        TranslateName(project, "ハル", "Haru");
        await cli.RunOkAsync("import");
        StringAssert.Contains((await cli.RunOkAsync("validate")).Out, ": 0 errors");
        CliResult repack = await cli.RunOkAsync("repack");

        AssertMentions(repack.Out, $"Wrote the translated names into {table} too, where the game looks speakers up by name.");
        Assert.AreEqual("Haru=HARU\nアキ=AKI\n", FakeGame.ReadArchive(Path.Combine(build, "patch.fakearc"))[table]);
        Assert.IsFalse(FakeGame.ReadArchive(Path.Combine(build, "data.fakearc")).ContainsKey(table), "The table goes where the game reads it from.");
    }

    /// <summary>
    /// Names the game looks sprites up by and a viewer draws, like KAGEX's outfits and expressions, are offered only when
    /// a script draws them. Their own files stay out of the patch: the script that draws them takes their translations,
    /// even with no translated line of its own, and validate warns when two files translate a name differently.
    /// </summary>
    [TestMethod]
    public async Task ShownNames_GoToTheScriptThatDrawsThem()
    {
        using var cli = new TestCli();
        string game = FakeGame.Create(cli.Temp);
        string data = Path.Combine(game, "data.fakearc");
        const string Rei = "sprites/rei.fakekeys", Kurenai = "sprites/kurenai.fakekeys", Viewer = "system/viewer.fakescript";
        static byte[] Utf8(string text) => System.Text.Encoding.UTF8.GetBytes(text);
        FakeGame.AddToArchive(data, new() { [Rei] = Utf8("私服\n笑顔\n"), [Kurenai] = Utf8("私服\n") });
        string project = cli.ProjectDirectory("Some Game");
        await cli.RunOkAsync("init", game);

        AssertMentions((await cli.RunOkAsync("unpack")).Out, "Found 5 lines in 2 scripts.");

        FakeGame.AddToArchive(data, new() { [Viewer] = Utf8("# shows keys\n") });
        AssertMentions((await cli.RunOkAsync("unpack")).Out, "Found 8 lines in 4 scripts.");
        await cli.RunOkAsync("export");
        FakeGame.Translate(TranslationFile(project, Rei), new() { [$"{Rei}#1"] = "Casual", [$"{Rei}#2"] = "Smile" });
        FakeGame.Translate(TranslationFile(project, Kurenai), new() { [$"{Kurenai}#1"] = "Plain clothes" });

        CliResult validate = await cli.RunOkAsync("validate");
        AssertMentions(validate.Out,
            $"warning: {Rei}#1: '私服' is translated as 'Plain clothes' in {Kurenai}, and the game shows that one everywhere");

        await cli.RunOkAsync("import");
        CliResult repack = await cli.RunOkAsync("repack");

        AssertMentions(repack.Out, "Patched 1 script with 3 translated lines.");
        Dictionary<string, string> patch = FakeGame.ReadArchive(Path.Combine(project, "build", "patch2.fakearc"));
        Assert.AreEqual("# shows keys\n# keys: 私服=Plain clothes, 笑顔=Smile\n", patch[Viewer]);
        Assert.IsFalse(patch.ContainsKey(Rei) || patch.ContainsKey(Kurenai), "The scripts still find the sprites by their Japanese.");
    }
}
