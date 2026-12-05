using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Projects;
using Vnt.Translation;
using Vnt.Translation.Context;
using Vnt.Workflows.Context;

namespace Vnt.Workflows.Tests;

/// <summary>
/// <c>vnt context</c>: VNDB's answers come from <see cref="Testing.VndbFixtures"/>, "Summer Days" (v17), whose Satou
/// Haruka is also called ハル.
/// </summary>
[TestClass]
public sealed class ContextWorkflowTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static string ContextFile(Project project, string name) => Path.Combine(project.Root, PromptInputs.ContextFolder, name);

    [TestMethod]
    public async Task Search_ListsVndbsMatches_ForTheGameFolderName()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();
        Assert.AreEqual("Some Game", ContextWorkflow.DefaultTitle(project));

        IReadOnlyList<VndbEntry> entries = await ContextWorkflow.SearchAsync(workspace.Services, "Summer", None);

        CollectionAssert.AreEqual(new[] { "v17", "v2" }, entries.Select(e => e.Id).ToArray());
    }

    [TestMethod]
    public async Task Save_WritesTheContextFiles_FillsNames_AndRemembersTheGame()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        Assert.IsFalse(ContextWorkflow.HasContextFiles(project));

        VndbFetch fetch = await ContextWorkflow.FetchAsync(workspace.Services, "v17", None);
        Assert.AreEqual("Summer Days", fetch.Game.Title);
        Assert.AreEqual(3, fetch.Characters.Count);

        ContextSaved saved = await ContextWorkflow.SaveAsync(project, fetch, replace: false, None);

        Assert.IsTrue(saved.WroteFiles, "There were no context files to keep.");
        Assert.IsTrue(ContextWorkflow.HasContextFiles(project));
        StringAssert.Contains(File.ReadAllText(ContextFile(project, PromptInputs.StoryFile)), "# Summer Days");
        StringAssert.Contains(File.ReadAllText(ContextFile(project, "vndb.json")), "\"original\": \"佐藤 春香\"");
        Assert.AreEqual("v17", project.Config.VndbId);
        Assert.AreEqual("Haruka", saved.Names?.Filled.Single().English);
    }

    [TestMethod]
    public async Task Save_KeepsTheUsersContextFiles_UnlessTheyAreReplaced()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        Directory.CreateDirectory(Path.Combine(project.Root, PromptInputs.ContextFolder));
        File.WriteAllText(ContextFile(project, PromptInputs.StoryFile), "My own story.");
        VndbFetch fetch = await ContextWorkflow.FetchAsync(workspace.Services, "v17", None);

        ContextSaved kept = await ContextWorkflow.SaveAsync(project, fetch, replace: false, None);
        Assert.IsFalse(kept.WroteFiles);
        Assert.AreEqual("My own story.", File.ReadAllText(ContextFile(project, PromptInputs.StoryFile)));
        Assert.IsTrue(File.Exists(ContextFile(project, "vndb.json")), "VNDB's answer is always kept.");
        Assert.AreEqual("v17", project.Config.VndbId);

        ContextSaved replaced = await ContextWorkflow.SaveAsync(project, fetch, replace: true, None);
        Assert.IsTrue(replaced.WroteFiles);
        StringAssert.Contains(File.ReadAllText(ContextFile(project, PromptInputs.StoryFile)), "# Summer Days");
    }

    [TestMethod]
    public async Task Save_BeforeExport_HasNoNamesToFill()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.UnpackedAsync();

        ContextSaved saved = await ContextWorkflow.SaveAsync(
            project, await ContextWorkflow.FetchAsync(workspace.Services, "v17", None), replace: false, None);

        Assert.IsTrue(saved.WroteFiles);
        Assert.IsNull(saved.Names);
    }
}
