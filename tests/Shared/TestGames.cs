using System.Reflection;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Vnt.Testing;

/// <summary>A test game from the game map, <c>tests/games.json</c> (dev-docs/GAMES.md).</summary>
/// <param name="Id">The game's name in tests and in <c>dev-docs/games/</c>, such as <c>beyond-clouds</c>.</param>
/// <param name="Engine">
/// The engine's ID: <see cref="TestGames.KiriKiri"/>, <see cref="TestGames.ShiinaRio"/> or <see cref="TestGames.SystemNNN"/>.
/// </param>
/// <param name="Folder">The game's folder on this PC, as a full path.</param>
/// <param name="Notes">The full path of the game's notes in <c>dev-docs/games/</c>.</param>
/// <param name="FromFolder">
/// For an encrypted game, the full path of the files another tool extracted, which <c>vnt unpack --from-folder</c>
/// reads; null for the others.
/// </param>
internal sealed record TestGame(string Id, string Title, string Engine, string Folder, string Notes, string? FromFolder)
{
    public override string ToString() => Id;
}

/// <summary>
/// The games real-game tests run on. Each test names its game, or runs once per game of an engine (<see cref="Rows"/>);
/// a game whose folder isn't on this PC is skipped. Nothing else needs setting: the map holds the paths.
/// </summary>
internal static class TestGames
{
    public const string KiriKiri = "kirikiri";
    public const string ShiinaRio = "shiinario";
    public const string SystemNNN = "systemnnn";

    private static readonly Lazy<IReadOnlyList<TestGame>> Map = new(Load);

    /// <summary>The repository's root, written into each test assembly by Directory.Build.props.</summary>
    public static string RepositoryRoot { get; } =
        typeof(TestGames).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "RepositoryRoot").Value!;

    public static string MapFile => Path.Combine(RepositoryRoot, "tests", "games.json");

    public static IReadOnlyList<TestGame> All => Map.Value;

    /// <summary>The ID of each game on <paramref name="engine"/>, one row of test data each.</summary>
    public static IEnumerable<object[]> Rows(string engine) => All.Where(g => g.Engine == engine).Select(g => new object[] { g.Id });

    /// <summary>The game, or the test is skipped (inconclusive) when its folder isn't on this PC.</summary>
    public static TestGame Get(string id)
    {
        TestGame game = All.SingleOrDefault(g => g.Id == id) ?? throw new AssertFailedException($"'{id}' isn't in {MapFile}.");
        if (!Directory.Exists(game.Folder))
        {
            Assert.Inconclusive($"{game.Title} isn't on this PC: {game.Folder} doesn't exist. Its path is in {MapFile}.");
        }

        return game;
    }

    /// <summary>The game's folder, or the test is skipped when it isn't on this PC.</summary>
    public static string FolderOrSkip(string id) => Get(id).Folder;

    private static IReadOnlyList<TestGame> Load()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(MapFile));
        var games = new List<TestGame>();
        foreach (JsonElement game in document.RootElement.GetProperty("games").EnumerateArray())
        {
            string folder = Resolve(RepositoryRoot, game.GetProperty("path").GetString()!);
            string? fromFolder = game.TryGetProperty("fromFolder", out JsonElement extracted) ? Resolve(folder, extracted.GetString()!) : null;
            games.Add(new TestGame(
                game.GetProperty("id").GetString()!, game.GetProperty("title").GetString()!, game.GetProperty("engine").GetString()!,
                folder, Resolve(RepositoryRoot, game.GetProperty("notes").GetString()!), fromFolder));
        }

        return games;
    }

    private static string Resolve(string root, string path) =>
        Path.GetFullPath(Path.Combine(root, Environment.ExpandEnvironmentVariables(path)));
}
