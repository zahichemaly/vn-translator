using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Testing;

namespace Vnt.Cli.Tests.Games;

/// <summary>
/// The game map itself (tests/games.json), checked without any game: it's the only place game folders are set, so
/// each entry must be complete and point at its notes.
/// </summary>
[TestClass]
public sealed class GameMapTests
{
    [TestMethod]
    public void EveryGame_HasItsNotes_AndAKnownEngine()
    {
        IReadOnlyList<TestGame> games = TestGames.All;
        string notesFolder = Path.Combine(TestGames.RepositoryRoot, "dev-docs", "games");

        Assert.IsTrue(games.Count > 0);
        Assert.AreEqual(games.Count, games.Select(g => g.Id).Distinct().Count(), "IDs are unique.");
        foreach (TestGame game in games)
        {
            CollectionAssert.Contains(new[] { TestGames.KiriKiri, TestGames.ShiinaRio, TestGames.SystemNNN }, game.Engine, game.Id);
            Assert.AreEqual(Path.Combine(notesFolder, game.Id + ".md"), game.Notes, $"{game.Id}: notes are named after the game.");
            Assert.IsTrue(File.Exists(game.Notes), $"{game.Id}: {game.Notes} is missing.");
            Assert.IsFalse(string.IsNullOrWhiteSpace(game.Title), game.Id);
        }
    }

    /// <summary>The notes, CLAUDE.md and the skills never hold a game's folder: the map is the only place it's set.</summary>
    [TestMethod]
    public void TheNotesAndSkills_DontRepeatTheGamesFolders()
    {
        string root = TestGames.RepositoryRoot;
        string[] files =
        [
            .. Directory.EnumerateFiles(Path.Combine(root, "dev-docs"), "*.md", SearchOption.AllDirectories),
            .. Directory.EnumerateFiles(Path.Combine(root, ".claude", "skills"), "*.md", SearchOption.AllDirectories),
            Path.Combine(root, "CLAUDE.md"),
        ];
        string map = File.ReadAllText(TestGames.MapFile);
        string[] paths = [.. System.Text.RegularExpressions.Regex.Matches(map, "\"path\": \"([^\"]+)\"").Select(m => m.Groups[1].Value)];

        foreach (string file in files)
        {
            string text = File.ReadAllText(file).Replace('\\', '/');
            foreach (string path in paths)
            {
                Assert.IsFalse(text.Contains(path, StringComparison.OrdinalIgnoreCase), $"{file} repeats the path {path}.");
            }
        }
    }
}
