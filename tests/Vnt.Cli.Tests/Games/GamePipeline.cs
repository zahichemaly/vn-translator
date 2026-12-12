using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core.Engines;
using Vnt.Core.Images;
using Vnt.Core.Models;
using Vnt.Testing;

namespace Vnt.Cli.Tests.Games;

/// <summary>
/// The whole pipeline on a real test game, as a translator runs it: <c>init</c>, <c>unpack</c>, <c>export</c>, a few
/// translations, <c>import</c>, <c>validate</c> and <c>repack</c>. The engine's game tests check what ends up in the
/// patch. The project lives in a temporary folder, and nothing is installed into the game.
/// </summary>
internal sealed class GamePipeline : IDisposable
{
    /// <summary>A dialogue line long enough to wrap in every test game's window, and short enough to stay one message.</summary>
    public const string Dialogue = "The check line shows how vnt wraps English text in this game's own message window.";

    public const string Interface = "Interface check";

    /// <summary>The interface check as one word, for texts that can't hold a space (SystemNNN's settings files).</summary>
    public const string InterfaceWord = "Interface_check";

    public const string Choice = "The first choice";

    /// <summary>Under the 18 bytes a Shiina Rio name plate shows.</summary>
    public const string Name = "Hero";

    private static readonly GameProfile Profile = new(new JsonObject());

    private GamePipeline(TestGame game, IEngine engine)
    {
        Game = game;
        Engine = engine;
        Cli = new TestCli(engine);
        GameFiles = Snapshot(game.Folder);
    }

    public TestGame Game { get; }

    public IEngine Engine { get; }

    public TestCli Cli { get; }

    public string Project => Cli.ProjectDirectory(Game.Id);

    public CliResult Unpack { get; private set; } = new(0, "", "");

    public CliResult Import { get; private set; } = new(0, "", "");

    public CliResult Repack { get; private set; } = new(0, "", "");

    /// <summary>The translations made, by script path: line ID → English.</summary>
    public Dictionary<string, Dictionary<string, string>> Translated { get; } = new(StringComparer.Ordinal);

    /// <summary>The script with the most dialogue, whose first spoken line was translated.</summary>
    public string StoryScript { get; private set; } = "";

    /// <summary>The ID of that line.</summary>
    public string DialogueId { get; private set; } = "";

    /// <summary>The speaker of that line, translated to <see cref="Name"/>; null when the game has no speaker names.</summary>
    public string? Speaker { get; private set; }

    /// <summary>
    /// The first interface image offered as it is (a PNG, JPEG or BMP file), edited: its path in the game and its new
    /// bytes; null when there's none.
    /// </summary>
    public (string Path, byte[] Bytes)? EditedImage { get; private set; }

    /// <summary>
    /// The first picture inside a file in the engine's own format (a Shiina Rio <c>.S25</c>, a KiriKiri <c>.pimg</c>),
    /// edited: that file's path in the game, the picture's name in it, and its new pixels; null when there's none.
    /// </summary>
    public (string Container, string Picture, RgbaImage Pixels)? EditedPicture { get; private set; }

    /// <summary>How many interface images were edited: <see cref="EditedImage"/> and <see cref="EditedPicture"/>.</summary>
    public int EditedImages => (EditedImage is null ? 0 : 1) + (EditedPicture is null ? 0 : 1);

    /// <summary>The game's files and their sizes and times, before the pipeline ran.</summary>
    public IReadOnlyList<string> GameFiles { get; }

    /// <summary>
    /// Creates the project and unpacks the game: from its extracted files for an encrypted game that has them, otherwise
    /// from its archives, working out their keys when vnt can.
    /// </summary>
    public static async Task<GamePipeline> UnpackAsync(string id, IEngine engine)
    {
        var pipeline = new GamePipeline(TestGames.Get(id), engine);
        await pipeline.Cli.RunOkAsync("init", pipeline.Game.Folder, "--name", pipeline.Game.Id);
        pipeline.Unpack = pipeline.Game.FromFolder is { } folder
            ? await pipeline.Cli.RunOkAsync("unpack", "--from-folder", folder)
            : await pipeline.Cli.RunOkAsync("unpack", "--decrypt");
        return pipeline;
    }

    /// <summary>
    /// Exports, then translates like a translator would: the first spoken line of the story script with the most
    /// dialogue and its speaker's name, the first interface line and the first choice, and edits the first interface
    /// image offered as it is and the first picture inside a file of the engine's own format (see
    /// <see cref="EditedImage"/>, <see cref="EditedPicture"/>). Then imports, validates (no errors) and repacks.
    /// </summary>
    public async Task TranslateAndRepackAsync()
    {
        await Cli.RunOkAsync("export");
        string translation = Path.Combine(Project, "translation");
        List<(string File, JsonObject Root)> files = [.. Directory.EnumerateFiles(translation, "*.json", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) is not ("names.json" or "glossary.json"))
            .Order(StringComparer.Ordinal)
            .Select(f => (f, JsonNode.Parse(File.ReadAllText(f))!.AsObject()))];

        (string storyFile, JsonObject story) = files.MaxBy(f => Units(f.Root).Count(u => Kind(u) == "dialogue"));
        StoryScript = story["script"]!.GetValue<string>();
        JsonObject line = Units(story).FirstOrDefault(u => Kind(u) == "dialogue" && u["speaker"] is not null && Usable(u))
            ?? Units(story).First(u => Kind(u) == "dialogue" && Usable(u));
        Speaker = line["speaker"]?.GetValue<string>();
        Translate(storyFile, StoryScript, line, Dialogue);
        DialogueId = line["id"]!.GetValue<string>();

        // Interface lines the format takes this translation for, or its one-word form. With a patch that's a new archive,
        // only in a subfolder: a file at the archive's root may be one the patch can't replace. Not names the game looks
        // things up by, whose files never go into the patch (Tsukikage's sprite viewer names).
        string? InterfaceFor(string script, JsonObject unit) =>
            new[] { Interface, InterfaceWord }.FirstOrDefault(english => Takes(script, unit, english));
        if (files.SelectMany(f => Units(f.Root).Select(u => (f.File, Script: f.Root["script"]!.GetValue<string>(), Unit: u)))
                .FirstOrDefault(x => Kind(x.Unit) == "system" && Usable(x.Unit) && InterfaceFor(x.Script, x.Unit) is not null
                    && !Engine.ScriptFormats.First(f => f.CanHandle(x.Script)).HasShownKeys
                    && (Engine.Patch == PatchKind.ReplacesArchive || x.Script.Contains('/', StringComparison.Ordinal))) is { Unit: not null } ui)
        {
            Translate(ui.File, ui.Script, ui.Unit, InterfaceFor(ui.Script, ui.Unit)!);
        }

        if (files.SelectMany(f => Units(f.Root).Select(u => (f.File, Script: f.Root["script"]!.GetValue<string>(), Unit: u)))
                .FirstOrDefault(x => Kind(x.Unit) == "choice" && Usable(x.Unit)) is { Unit: not null } choice)
        {
            Translate(choice.File, choice.Script, choice.Unit, Choice);
        }

        foreach ((string file, Dictionary<string, string> translations) in ByFile)
        {
            FakeGame.Translate(file, translations);
        }

        if (Speaker is not null)
        {
            string namesFile = Path.Combine(translation, "names.json");
            JsonNode names = JsonNode.Parse(File.ReadAllText(namesFile))!;
            names["names"]!.AsArray().Single(n => n!["source"]!.GetValue<string>() == Speaker)!["translation"] = Name;
            File.WriteAllText(namesFile, names.ToJsonString());
        }

        // The first PNG offered as it is, and the first picture inside a file of the engine's own format.
        string images = Path.Combine(translation, "images");
        if (Directory.Exists(images))
        {
            Dictionary<string, JsonObject> entries = JsonNode.Parse(File.ReadAllText(Path.Combine(Project, "store", "images.json")))!["images"]!
                .AsArray().Select(i => i!.AsObject()).ToDictionary(i => i["path"]!.GetValue<string>(), StringComparer.Ordinal);
            foreach (string picture in Directory.EnumerateFiles(images, "*.png", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string path = Path.GetRelativePath(images, picture).Replace('\\', '/');
                JsonObject entry = entries[path];
                if (entry["container"] is { } container && EditedPicture is null)
                {
                    // A picture vnt converted from the engine's own format counts as edited only when its pixels change.
                    RgbaImage pixels = Png.Decode(File.ReadAllBytes(picture));
                    for (int i = 0; i < Math.Min(pixels.Pixels.Length, 4 * 16); i += 4)
                    {
                        (pixels.Pixels[i], pixels.Pixels[i + 1], pixels.Pixels[i + 2], pixels.Pixels[i + 3]) = (255, 0, (byte)i, 255);
                    }

                    File.WriteAllBytes(picture, Png.Encode(pixels));
                    EditedPicture = (container.GetValue<string>(), entry["picture"]!.GetValue<string>(), pixels);
                }
                else if (entry["container"] is null && EditedImage is null)
                {
                    byte[] edited = [.. File.ReadAllBytes(picture), 0];
                    File.WriteAllBytes(picture, edited);
                    EditedImage = (path, edited);
                }
            }
        }

        Import = await Cli.RunOkAsync("import");
        StringAssert.Contains((await Cli.RunOkAsync("validate")).Out, ": 0 errors");
        Repack = await Cli.RunOkAsync("repack");
    }

    /// <summary>
    /// Checks the translations are in the patched script, as the game would read it from the patch. The dialogue line
    /// and the speaker's name are read back with the engine's own format. Interface lines and choices are looked for in
    /// the script's <paramref name="text"/> when the format doesn't read them back: the .tjs format offers only
    /// Japanese interface lines, and a translated Shiina Rio menu goes to the end of its script, where the format no
    /// longer finds it.
    /// </summary>
    public void AssertTranslated(string script, byte[] patched, Func<byte[], string> text)
    {
        IScriptFormat format = Engine.ScriptFormats.First(f => f.CanHandle(script));
        Dictionary<string, TextUnit> units = format.Extract(script, patched, Profile).ToDictionary(u => u.Id);
        foreach ((string id, string english) in Translated[script])
        {
            if (id == DialogueId)
            {
                Assert.AreEqual(english, units[id].Source.Replace('\n', ' '), $"{id}: line breaks are where vnt wrapped it.");
            }
            else if (!(units.TryGetValue(id, out TextUnit? unit) && unit.Source == english))
            {
                StringAssert.Contains(text(patched), english, id);
            }
        }

        if (script == StoryScript && Speaker is not null)
        {
            IReadOnlyList<TextUnit> original = format.Extract(script, File.ReadAllBytes(Path.Combine(Project, "raw", script)), Profile);
            List<string> ids = [.. original.Where(u => u.Speaker == Speaker).Select(u => u.Id)];
            Assert.IsTrue(ids.Count > 0);
            Assert.IsTrue(ids.All(id => units[id].Speaker == Name), $"Every line of {Speaker} in {script} has the translated name.");
        }
    }

    /// <summary>The cases of the built-in test-run.json, by name.</summary>
    private static readonly string[] TestCases =
        ["ruler", "narrator", "speaker", "long-name", "wrap", "overflow", "symbols", "typography", "short", "choice", "long-choice", "title", "interface"];

    /// <summary>
    /// Runs <c>repack --test</c> with the built-in cases, right after <c>unpack</c>, and checks it changed nothing in the
    /// project's <c>store/</c>, wrote no translation files and reported every case. Returns its output and the script
    /// the dialogue cases went into.
    /// </summary>
    public async Task<(CliResult Result, string Story)> RepackTestAsync()
    {
        string store = Path.Combine(Project, "store");
        Dictionary<string, string> before = Hashes(store);
        CliResult result = await Cli.RunOkAsync("repack", "--test");

        CollectionAssert.AreEquivalent(before.ToArray(), Hashes(store).ToArray(), "repack --test changes nothing in store/.");
        Assert.IsFalse(Directory.Exists(Path.Combine(Project, "translation")), "repack --test writes no translation files.");
        foreach (string testCase in TestCases)
        {
            Assert.IsTrue(Regex.IsMatch(result.Out, $@"^  (T\d+ )?{Regex.Escape(testCase)} ", RegexOptions.Multiline), $"{testCase} is reported:\n{result.Out}");
        }

        Match story = Regex.Match(result.Out, @"^In (.+?) \(start a new game\)", RegexOptions.Multiline);
        Assert.IsTrue(story.Success, result.Out);
        return (result, story.Groups[1].Value);
    }

    /// <summary>
    /// Checks a test patch, its files read as the game reads them:
    /// <list type="bullet">
    /// <item>the story script's test lines are its first lines, the ruler first and then the cases in their order, with
    /// no Japanese line between them;</item>
    /// <item>the ruler and the narration case have no speaker, and the two name cases show their dummy names, whoever
    /// spoke the game's lines;</item>
    /// <item>the first choice of the game (in the story script, else in the first script with one) has the choice case,
    /// or the output says the game has none.</item>
    /// </list>
    /// </summary>
    public async Task AssertTestPatchAsync(CliResult result, string story, Func<string, Task<byte[]>> read, Func<byte[], string> text)
    {
        List<TextUnit> dialogue = [.. Engine.ScriptFormats.First(f => f.CanHandle(story)).Extract(story, await read(story), Profile)
            .Where(u => u.Kind == TextKind.Dialogue)];
        static string Plain(TextUnit unit) => Regex.Replace(unit.Source, @"\{[^}]*\}", "").Replace('\n', ' ');
        string ruler = string.Concat(Enumerable.Repeat("1234567890", 10));

        int first = dialogue.FindIndex(u => Plain(u).Contains(ruler, StringComparison.Ordinal));
        Assert.AreEqual(0, first, $"{story}: the ruler is its first line.");
        List<(int Index, int Number)> markers = [.. dialogue
            .Select((u, i) => (Index: i, Match: Regex.Match(Plain(u), @"^T(\d+):")))
            .Where(x => x.Match.Success)
            .Select(x => (x.Index, int.Parse(x.Match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)))];
        Assert.IsTrue(markers.Count >= 5 && markers[0].Index > first, $"{story}: the cases come after the ruler.");
        CollectionAssert.AreEqual(markers.Select(m => m.Number).Order().ToArray(), markers.Select(m => m.Number).ToArray(), $"{story}: the cases are in order.");
        for (int i = first; i <= markers[^1].Index; i++)
        {
            Assert.IsFalse(
                Regex.IsMatch(Plain(dialogue[i]), @"[\p{IsHiragana}\p{IsCJKUnifiedIdeographs}]"),
                $"{story}: {dialogue[i].Id} lies between the test lines and is still Japanese: {dialogue[i].Source}");
        }

        // Every test game's story script can set a line's speaker, so each line shows its case's, whatever it was.
        Assert.IsFalse(result.Out.Contains("this script can't", StringComparison.Ordinal), result.Out);
        string? SpeakerOf(string marker) => dialogue.First(u => Plain(u).StartsWith(marker, StringComparison.Ordinal)).Speaker;
        Assert.IsNull(dialogue[first].Speaker, $"{story}: the ruler is narration.");
        Assert.IsNull(SpeakerOf("T1: "), $"{story}: the narration case has no speaker.");
        Assert.AreEqual("Testa", SpeakerOf("T2: "), $"{story}: the dummy speaker of T2.");
        Assert.AreEqual("Maximilian Testa", SpeakerOf("T3: "), $"{story}: the dummy speaker of T3.");

        if (FirstChoice(story) is { } choice)
        {
            byte[] patched = await read(choice);
            IScriptFormat format = Engine.ScriptFormats.First(f => f.CanHandle(choice));
            bool found = format.Extract(choice, patched, Profile).Any(u => u.Source == "T9: First choice")
                || text(patched).Contains("T9: First choice", StringComparison.Ordinal);
            Assert.IsTrue(found, $"{choice} has the choice case.");
        }
        else
        {
            StringAssert.Contains(result.Out, "no choices");
        }

        AssertNothingInstalled();
    }

    /// <summary>The script of the first choice, read from store/ the way repack --test looks: the story script first.</summary>
    private string? FirstChoice(string story) =>
        StoreFiles().OrderBy(f => f.Script == story ? 0 : 1).FirstOrDefault(f => Units(f.Root).Any(u => Kind(u) == "choice")).Script;

    /// <summary>The scripts in the project's store/, in order, with their files' contents.</summary>
    private List<(string Script, JsonObject Root)> StoreFiles()
    {
        string store = Path.Combine(Project, "store");
        return [.. Directory.EnumerateFiles(store, "*.json", SearchOption.AllDirectories)
            .Where(f => Path.GetDirectoryName(f) != store || Path.GetFileName(f) is not ("names.json" or "images.json"))
            .Order(StringComparer.Ordinal)
            .Select(f => JsonNode.Parse(File.ReadAllText(f))!.AsObject())
            .Select(root => (root["script"]!.GetValue<string>(), root))];
    }

    /// <summary>The scripts in the project's store/ that have a dialogue line.</summary>
    public IReadOnlyList<string> ScriptsWithDialogue() =>
        [.. StoreFiles().Where(f => Units(f.Root).Any(u => Kind(u) == "dialogue")).Select(f => f.Script)];

    /// <summary>
    /// Runs <c>repack --flag-scripts</c> right after <c>unpack</c>, and checks every script of store/, read from the patch
    /// as the game reads it: one with dialogue has its name (as <paramref name="shown"/> writes it for the game) as its
    /// first dialogue line, which keeps its speaker, and every other line as before; one without is reported as not
    /// flagged. Returns the output.
    /// </summary>
    public async Task<CliResult> AssertFlaggedScriptsAsync(Func<string, Task<byte[]>> read, Func<string, string> shown)
    {
        CliResult result = await Cli.RunOkAsync("repack", "--flag-scripts");
        int flagged = 0, without = 0;
        foreach ((string script, JsonObject root) in StoreFiles())
        {
            List<JsonObject> before = [.. Units(root).Where(u => Kind(u) == "dialogue")];
            if (before.Count == 0)
            {
                without++;
                continue;
            }

            IScriptFormat format = Engine.ScriptFormats.First(f => f.CanHandle(script));
            List<TextUnit> after = [.. format.Extract(script, await read(script), Profile).Where(u => u.Kind == TextKind.Dialogue)];
            Assert.AreEqual(shown(script), after[0].Source, $"{script}: its first dialogue line shows its name.");
            Assert.AreEqual(before[0]["speaker"]?.GetValue<string>(), after[0].Speaker, $"{script}: the line keeps its speaker.");
            CollectionAssert.AreEqual(
                before.Skip(1).Select(u => $"{u["id"]!.GetValue<string>()} {u["speaker"]?.GetValue<string>()} {u["source"]!.GetValue<string>()}").ToArray(),
                after.Skip(1).Select(u => $"{u.Id} {u.Speaker} {u.Source}").ToArray(),
                $"{script}: the other lines are as before.");
            flagged++;
        }

        Assert.IsTrue(flagged > 0, result.Out);
        StringAssert.Contains(result.Out, $"Flagged {flagged:N0} scripts: ");
        StringAssert.Contains(result.Out, without == 0 ? "" : $"Not flagged, no dialogue line: {without:N0} script");
        Assert.IsFalse(result.Out.Contains("can't show the name", StringComparison.Ordinal), result.Out);
        AssertNothingInstalled();
        return result;
    }

    private static Dictionary<string, string> Hashes(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(folder, f), f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));

    /// <summary>Checks the game folder still holds exactly the files it had: nothing was installed.</summary>
    public void AssertNothingInstalled() =>
        CollectionAssert.AreEqual(GameFiles.ToArray(), Snapshot(Game.Folder).ToArray(), "Nothing is installed by this test.");

    public void Dispose() => Cli.Dispose();

    private Dictionary<string, Dictionary<string, string>> ByFile { get; } = new(StringComparer.Ordinal);

    private void Translate(string file, string script, JsonObject unit, string english)
    {
        string id = unit["id"]!.GetValue<string>();
        (ByFile.TryGetValue(file, out var forFile) ? forFile : ByFile[file] = [])[id] = english;
        (Translated.TryGetValue(script, out var forScript) ? forScript : Translated[script] = [])[id] = english;
    }

    private static IEnumerable<JsonObject> Units(JsonObject root) => root["units"]!.AsArray().Select(u => u!.AsObject());

    private static string Kind(JsonObject unit) => unit["kind"]!.GetValue<string>();

    /// <summary>A line without codes, which a translation must keep as placeholders.</summary>
    private static bool Usable(JsonObject unit) => !unit["source"]!.GetValue<string>().Contains('{', StringComparison.Ordinal);

    /// <summary>Whether the script's format takes <paramref name="english"/> as the line's translation, for its room.</summary>
    private bool Takes(string script, JsonObject unit, string english) =>
        Engine.ScriptFormats.First(f => f.CanHandle(script)).CheckTranslation(
            new TextUnit
            {
                Id = unit["id"]!.GetValue<string>(),
                Kind = TextKind.System,
                Source = unit["source"]!.GetValue<string>(),
                Context = new TextContext(0),
            },
            english).Count == 0;

    private static List<string> Snapshot(string folder) =>
        [.. new DirectoryInfo(folder).EnumerateFiles().OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => $"{f.Name} {f.Length} {f.LastWriteTimeUtc:O}")];
}
