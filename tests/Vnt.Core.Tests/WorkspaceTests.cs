using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Projects;
using Vnt.Testing;

namespace Vnt.Core.Tests;

[TestClass]
public sealed class WorkspaceTests
{
    private static VntPaths PathsIn(TempDirectory temp, string? toolDirectory = null) => new(
        toolDirectory ?? temp.CreateDirectory("tool"), temp.CreateDirectory("appdata"), temp.CreateDirectory("documents"));

    [TestMethod]
    public async Task WritableToolFolder_KeepsSettingsAndProjectsNextToTheTool()
    {
        using var temp = new TempDirectory();
        VntPaths paths = PathsIn(temp);

        Workspace workspace = await Workspace.LoadAsync(paths, CancellationToken.None);
        await workspace.SetActiveProjectAsync("Game", CancellationToken.None);

        Assert.AreEqual(Path.Combine(paths.ToolDirectory, Workspace.SettingsFileName), workspace.SettingsPath);
        Assert.IsTrue(File.Exists(workspace.SettingsPath));
        Assert.AreEqual(Path.Combine(paths.ToolDirectory, "projects"), workspace.ProjectsDirectory);
    }

    [TestMethod]
    public async Task UnwritableToolFolder_FallsBackToAppDataAndDocuments()
    {
        using var temp = new TempDirectory();
        // A file where the tool folder should be can't hold new files, like a read-only Program Files folder.
        string notAFolder = temp.WriteFile("tool-is-a-file", "");
        VntPaths paths = PathsIn(temp, notAFolder);

        Workspace workspace = await Workspace.LoadAsync(paths, CancellationToken.None);
        await workspace.SetActiveProjectAsync("Game", CancellationToken.None);

        Assert.AreEqual(Path.Combine(paths.AppDataDirectory, "vnt", Workspace.SettingsFileName), workspace.SettingsPath);
        Assert.IsTrue(File.Exists(workspace.SettingsPath));
        Assert.AreEqual(Path.Combine(paths.DocumentsDirectory, "VN Translator", "projects"), workspace.ProjectsDirectory);
    }

    [TestMethod]
    public async Task SettingsInAppData_AreUsedWhenNoneSitNextToTheTool()
    {
        using var temp = new TempDirectory();
        VntPaths paths = PathsIn(temp);
        string custom = temp.Combine("custom projects").Replace(@"\", @"\\", StringComparison.Ordinal);
        temp.WriteFile(Path.Combine("appdata", "vnt", Workspace.SettingsFileName), $"{{ \"workspace\": \"{custom}\", \"activeProject\": \"Game\" }}");

        Workspace workspace = await Workspace.LoadAsync(paths, CancellationToken.None);

        Assert.AreEqual(temp.Combine("custom projects"), workspace.ProjectsDirectory);
        Assert.AreEqual("Game", workspace.ActiveProjectName);
    }

    [TestMethod]
    public async Task ProjectsAreFoundByNameAndByGameFolder()
    {
        using var temp = new TempDirectory();
        Workspace workspace = await Workspace.LoadAsync(PathsIn(temp), CancellationToken.None);
        string game = temp.CreateDirectory("games", "Some Game");
        await workspace.CreateProjectAsync("Some Game", "fake", game, CancellationToken.None);

        Assert.AreEqual("Some Game", (await workspace.FindProjectAsync("some game", CancellationToken.None))?.Name);
        Assert.AreEqual("Some Game", (await workspace.FindProjectForGameAsync(game.ToUpperInvariant() + @"\", CancellationToken.None))?.Name);
        Assert.IsNull(await workspace.FindProjectAsync("..", CancellationToken.None));
        Assert.AreEqual(1, (await workspace.LoadProjectsAsync(CancellationToken.None)).Count);
    }

    [TestMethod]
    public async Task ResolveProject_ExplainsWhatIsMissing()
    {
        using var temp = new TempDirectory();
        Workspace workspace = await Workspace.LoadAsync(PathsIn(temp), CancellationToken.None);

        VntException noActive = await Assert.ThrowsExactlyAsync<VntException>(() => workspace.ResolveProjectAsync(null, CancellationToken.None));
        StringAssertions.Mentions(noActive.Message, "No active project");

        VntException unknown = await Assert.ThrowsExactlyAsync<VntException>(() => workspace.ResolveProjectAsync("Nope", CancellationToken.None));
        StringAssertions.Mentions(unknown.Message, "No project named 'Nope'");

        await workspace.SetActiveProjectAsync("Gone", CancellationToken.None);
        VntException gone = await Assert.ThrowsExactlyAsync<VntException>(() => workspace.ResolveProjectAsync(null, CancellationToken.None));
        StringAssertions.Mentions(gone.Message, "The active project 'Gone' wasn't found");
    }
}

internal static class StringAssertions
{
    public static void Mentions(string text, string expected) =>
        Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), $"Expected '{expected}' in:\n{text}");
}
