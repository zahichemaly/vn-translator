using System.Text.Json.Nodes;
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

    /// <summary>The interface image edited, as its path in the game, and its new bytes; null when there's none.</summary>
    public (string Path, byte[] Bytes)? EditedImage { get; private set; }

    /// <summary>
    /// The picture edited when the first interface image is one inside a file in the engine's own format: that file's
    /// path in the game, the picture's name in it, and its new pixels.
    /// </summary>
    public (string Container, string Picture, RgbaImage Pixels)? EditedPicture { get; private set; }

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
    /// image. Then imports, validates (no errors) and repacks.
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

        // Interface lines the format takes this translation for. With a patch that's a new archive, only in a subfolder:
        // a file at the archive's root may be one the patch can't replace.
        if (files.SelectMany(f => Units(f.Root).Select(u => (f.File, Script: f.Root["script"]!.GetValue<string>(), Unit: u)))
                .FirstOrDefault(x => Kind(x.Unit) == "system" && Usable(x.Unit) && Takes(x.Script, x.Unit, Interface)
                    && (Engine.Patch == PatchKind.ReplacesArchive || x.Script.Contains('/', StringComparison.Ordinal))) is { Unit: not null } ui)
        {
            Translate(ui.File, ui.Script, ui.Unit, Interface);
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

        string images = Path.Combine(translation, "images");
        if (Directory.Exists(images) && Directory.EnumerateFiles(images, "*.png", SearchOption.AllDirectories).Order(StringComparer.Ordinal).FirstOrDefault() is { } picture)
        {
            string path = Path.GetRelativePath(images, picture).Replace('\\', '/');
            JsonObject entry = JsonNode.Parse(File.ReadAllText(Path.Combine(Project, "store", "images.json")))!["images"]!.AsArray()
                .Select(i => i!.AsObject()).Single(i => i["path"]!.GetValue<string>() == path);
            if (entry["container"] is { } container)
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
            else
            {
                byte[] edited = [.. File.ReadAllBytes(picture), 0];
                File.WriteAllBytes(picture, edited);
                EditedImage = (path, edited);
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
