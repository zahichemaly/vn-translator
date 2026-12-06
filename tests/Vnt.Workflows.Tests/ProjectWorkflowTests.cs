using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Text;
using Vnt.Workflows.Pipeline;
using Vnt.Workflows.Projects;

namespace Vnt.Workflows.Tests;

/// <summary>
/// Creating, listing, choosing and deleting projects, and their settings: <c>vnt init</c>, <c>projects</c>, <c>use</c>,
/// <c>config</c>, and the app's Delete.
/// </summary>
[TestClass]
public sealed class ProjectWorkflowTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [TestMethod]
    public async Task Init_PlansFromTheGameFolder_ThenCreatesTheActiveProject()
    {
        using var workspace = new TestWorkspace();
        string game = FakeGame.Create(workspace.Temp);

        InitPlan plan = await InitWorkflow.PlanAsync(workspace.Services, game, None);
        Assert.IsNull(plan.Existing);
        Assert.AreEqual("fake", plan.Engine?.Id);
        Assert.AreEqual("Some Game", plan.SuggestedName);

        InitResult result = await InitWorkflow.RunAsync(workspace.Services, plan, "My Game", None);
        Assert.AreEqual("My Game", result.Project.Name);
        Assert.IsFalse(result.AlreadyExisted);
        Assert.IsNotNull(result.Wrap, "A new project's word wrap is detected.");

        ProjectList list = await ProjectWorkflow.ListAsync(workspace.Services, None);
        ProjectSummary only = list.Projects.Single();
        Assert.AreEqual("My Game", only.Project.Name);
        Assert.AreEqual("Fake", only.EngineName);
        Assert.IsTrue(only.IsActive);
    }

    [TestMethod]
    public async Task Init_OnAGameWithAProject_ReusesIt()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();

        InitPlan plan = await InitWorkflow.PlanAsync(workspace.Services, project.Config.GameDirectory, None);
        Assert.AreEqual(project.Name, plan.Existing?.Name);

        InitResult again = await InitWorkflow.RunAsync(workspace.Services, plan, "ignored", None);
        Assert.IsTrue(again.AlreadyExisted);
        Assert.AreEqual(1, (await ProjectWorkflow.ListAsync(workspace.Services, None)).Projects.Count);
    }

    [TestMethod]
    public async Task CheckName_CleansTheName_AndSaysWhenItIsTaken()
    {
        using var workspace = new TestWorkspace();
        await workspace.CreateProjectAsync();

        ProjectNameCheck cleaned = await InitWorkflow.CheckNameAsync(workspace.Services, "A/B", None);
        Assert.IsTrue(cleaned.Changed);
        Assert.IsFalse(cleaned.Taken);
        Assert.IsFalse(cleaned.Name.Contains('/', StringComparison.Ordinal));

        ProjectNameCheck taken = await InitWorkflow.CheckNameAsync(workspace.Services, "Some Game", None);
        Assert.IsFalse(taken.Changed);
        Assert.IsTrue(taken.Taken);
    }

    [TestMethod]
    public async Task Projects_ThatCantBeFound_OfferAFix()
    {
        using var workspace = new TestWorkspace();

        VntFix none = await TestWorkspace.FixOfAsync(() => ProjectWorkflow.OpenAsync(workspace.Services, null, None));
        Assert.AreEqual(VntFixAction.CreateProject, none.Action);

        await workspace.CreateProjectAsync();
        VntFix unknown = await TestWorkspace.FixOfAsync(() => ProjectWorkflow.UseAsync(workspace.Services, "Nope", None));
        Assert.AreEqual(VntFixAction.ChooseProject, unknown.Action);
        VntFix delete = await TestWorkspace.FixOfAsync(() => ProjectWorkflow.DeleteAsync(workspace.Services, "Nope", None));
        Assert.AreEqual(VntFixAction.ChooseProject, delete.Action);
    }

    [TestMethod]
    public async Task Delete_RecyclesTheProjectsFolder_AndClearsTheActiveProject()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();
        string[] gameFiles = Directory.GetFiles(project.Config.GameDirectory);

        DeletePlan plan = await ProjectWorkflow.PlanDeleteAsync(workspace.Services, project.Name, None);
        Assert.IsTrue(plan.IsActive);
        Assert.IsFalse(plan.PatchInstalled);
        Assert.IsTrue(plan.GameFolderFound);
        Assert.IsNull(plan.Progress, "Nothing is unpacked yet.");

        DeleteResult result = await ProjectWorkflow.DeleteAsync(workspace.Services, project.Name, None);

        Assert.IsTrue(result.Deleted);
        Assert.IsTrue(result.WasActive);
        Assert.IsNull(result.Uninstalled);
        CollectionAssert.AreEqual(new[] { project.Root }, workspace.Recycled);
        Assert.AreEqual(0, (await ProjectWorkflow.ListAsync(workspace.Services, None)).Projects.Count);
        VntFix none = await TestWorkspace.FixOfAsync(() => ProjectWorkflow.OpenAsync(workspace.Services, null, None));
        Assert.AreEqual(VntFixAction.CreateProject, none.Action, "No project is active any more.");
        CollectionAssert.AreEqual(gameFiles, Directory.GetFiles(project.Config.GameDirectory), "The game folder isn't touched.");
    }

    [TestMethod]
    public async Task Delete_UninstallsTheProjectsPatchFirst()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        string[] gameFiles = Directory.GetFiles(project.Config.GameDirectory).Order(StringComparer.Ordinal).ToArray();
        FakeGame.Translate(TestWorkspace.Chapter1File(project), new() { ["scenario/ch01.fakescript#0001"] = "Good morning!" });
        await PipelineWorkflow.ImportAsync(project, None);
        await PipelineWorkflow.RepackAsync(workspace.Services, project, new RepackOptions(), None);
        InstallResult installed = await PipelineWorkflow.InstallAsync(workspace.Services, project, None);

        DeletePlan plan = await ProjectWorkflow.PlanDeleteAsync(workspace.Services, project.Name, None);
        Assert.IsTrue(plan.PatchInstalled);
        Assert.AreEqual(1, plan.Progress?.Translated);

        DeleteResult result = await ProjectWorkflow.DeleteAsync(workspace.Services, project.Name, None);

        Assert.IsTrue(result.Deleted);
        CollectionAssert.AreEquivalent(installed.Installed.ToList(), result.Uninstalled?.Removed.ToList());
        CollectionAssert.AreEqual(
            gameFiles, Directory.GetFiles(project.Config.GameDirectory).Order(StringComparer.Ordinal).ToArray(), "The game is as it was.");
        Assert.IsFalse(Directory.Exists(project.Root));
    }

    [TestMethod]
    public async Task Delete_ThatTheUserCallsOff_KeepsTheProject()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();
        workspace.KeepFoldersThatCantBeRecycled = true;

        DeleteResult result = await ProjectWorkflow.DeleteAsync(workspace.Services, project.Name, None);

        Assert.IsFalse(result.Deleted);
        Assert.IsTrue(File.Exists(project.ConfigPath));
        Assert.AreEqual(project.Name, (await ProjectWorkflow.OpenAsync(workspace.Services, null, None)).Name, "It's still active.");
    }

    [TestMethod]
    public async Task Delete_OfAProjectHoldingItsGame_IsRefused()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();
        string inside = Path.Combine(project.Root, "game");
        Directory.Move(project.Config.GameDirectory, inside);
        await SettingsWorkflow.SetGameFolderAsync(workspace.Services, project, inside, None);

        await Assert.ThrowsExactlyAsync<VntException>(() => ProjectWorkflow.DeleteAsync(workspace.Services, project.Name, None));

        Assert.AreEqual(0, workspace.Recycled.Count);
        Assert.IsTrue(Directory.Exists(inside));
    }

    [TestMethod]
    public async Task Use_MakesTheProjectActive()
    {
        using var workspace = new TestWorkspace();
        Project first = await workspace.CreateProjectAsync();
        InitPlan plan = await InitWorkflow.PlanAsync(workspace.Services, FakeGame.Create(workspace.Temp, "Other Game"), None);
        await InitWorkflow.RunAsync(workspace.Services, plan, null, None);
        Assert.AreEqual("Other Game", (await ProjectWorkflow.OpenAsync(workspace.Services, null, None)).Name);

        await ProjectWorkflow.UseAsync(workspace.Services, first.Name, None);

        Assert.AreEqual(first.Name, (await ProjectWorkflow.OpenAsync(workspace.Services, null, None)).Name);
    }

    [TestMethod]
    public async Task GameFolder_ThatMoved_OffersToSetItAgain()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();
        Directory.Move(project.Config.GameDirectory, project.Config.GameDirectory + " moved");

        VntFix fix = await TestWorkspace.FixOfAsync(() => Pipeline.PipelineWorkflow.InspectAsync(workspace.Services, project, None));
        Assert.AreEqual(VntFixAction.SetGameFolder, fix.Action);

        await SettingsWorkflow.SetGameFolderAsync(workspace.Services, project, project.Config.GameDirectory + " moved", None);
        Assert.AreEqual(project.Config.GameDirectory, project.RequireGameDirectory());
        StringAssert.EndsWith(project.Config.GameDirectory, " moved");
    }

    [TestMethod]
    public async Task WrapSettings_NeedWrapOn_AndCheckWhatIsTyped()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();
        await SettingsWorkflow.TurnWrapOffAsync(project, None);

        VntFix fix = await TestWorkspace.FixOfAsync(() => SettingsWorkflow.SetWrapWidthAsync(project, 30, None));
        Assert.AreEqual(VntFixAction.DetectWrap, fix.Action);

        Assert.IsFalse(SettingsWorkflow.TryParseWrapWidth("wide", out _, out string? widthError));
        Assert.IsNotNull(widthError);
        Assert.IsFalse(SettingsWorkflow.TryParseWrapMinScale("0", out _, out string? scaleError));
        Assert.IsNotNull(scaleError);

        workspace.Engine.SuggestedWrap = new WrapSettings { Mode = WrapMode.Fixed, Width = 24, MaxLines = 3 };
        WrapSetup detected = await SettingsWorkflow.DetectWrapAsync(workspace.Services, project, None);
        Assert.AreEqual(24, detected.Settings?.Width);
        Assert.AreEqual(28, (await SettingsWorkflow.SetWrapWidthAsync(project, 28, None)).Width);
    }

    [TestMethod]
    public async Task ProjectsFolder_CanMove_AndSaysWhatWasLeftBehind()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();
        string folder = workspace.Temp.CreateDirectory("elsewhere");

        ProjectsFolderChange change = await SettingsWorkflow.SetProjectsFolderAsync(workspace.Services, folder, None);

        Assert.AreEqual(SettingsWorkflow.FullPath(folder), change.Folder);
        Assert.AreEqual(SettingsWorkflow.FullPath(Path.GetDirectoryName(project.Root)!), change.Previous);
        Assert.AreEqual(1, change.LeftBehind);
        Assert.AreEqual(0, (await ProjectWorkflow.ListAsync(workspace.Services, None)).Projects.Count);
    }
}
