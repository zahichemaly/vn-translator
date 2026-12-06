using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Translation;
using Vnt.Workflows.Context;
using Vnt.Workflows.Pipeline;
using Vnt.Workflows.Projects;
using Vnt.Workflows.Translation;

namespace Vnt.Workflows.Tests;

/// <summary>A project's steps, as the app's overview shows them, read from the project folder.</summary>
[TestClass]
public sealed class OverviewWorkflowTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static StepStatus Step(ProjectOverview overview, ProjectStep step) => overview.Steps.Single(s => s.Step == step);

    private static void AssertStates(ProjectOverview overview, params StepState[] expected) =>
        CollectionAssert.AreEqual(expected, overview.Steps.Select(s => s.State).ToArray(), string.Join("\n", overview.Steps));

    [TestMethod]
    public async Task NewProject_HasCheckedTheGame_AndUnpackIsNext()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();

        ProjectOverview overview = await OverviewWorkflow.LoadAsync(workspace.Services, project, None);

        AssertStates(overview, StepState.Done, StepState.Next, StepState.Waiting, StepState.Waiting,
            StepState.Waiting, StepState.Waiting, StepState.Waiting, StepState.Waiting);
        Assert.AreEqual("Fake, 2 archives", Step(overview, ProjectStep.CheckGame).Summary);
        Assert.AreEqual("Not built yet · the patch will be patch2.fakearc", Step(overview, ProjectStep.Build).Summary);
        Assert.AreEqual(ProjectStep.Unpack, overview.Next?.Step);
        Assert.IsNull(overview.Status);
        Assert.IsNull(await OverviewWorkflow.ProgressAsync(project, None));
    }

    [TestMethod]
    public async Task ExportedProject_AsksForTheModel_AndCountsWhatIsLeft()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();

        ProjectOverview overview = await OverviewWorkflow.LoadAsync(workspace.Services, project, None);

        AssertStates(overview, StepState.Done, StepState.Done, StepState.Done, StepState.Next,
            StepState.Waiting, StepState.Waiting, StepState.Waiting, StepState.Waiting);
        Assert.AreEqual("2 scripts unpacked", Step(overview, ProjectStep.Unpack).Summary);
        Assert.AreEqual("Choose the AI model · No game context yet", Step(overview, ProjectStep.ContextAndModel).Summary);
        StringAssert.EndsWith(Step(overview, ProjectStep.Translate).Summary, "lines translated · 2 speaker names to go");
        ProjectProgress? progress = await OverviewWorkflow.ProgressAsync(project, None);
        Assert.AreEqual(0, progress?.Translated);
        Assert.AreEqual(overview.Status!.Lines, progress?.Lines);
    }

    [TestMethod]
    public async Task ContextAndModel_NameTheGameAndTheModel()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        await ContextWorkflow.SaveAsync(project, await ContextWorkflow.FetchAsync(workspace.Services, "v17", None), replace: false, None);
        await ModelWorkflow.SaveAsync(project, workspace.Provider, null, new ModelChoice("fake-small"), null, None);

        ProjectOverview overview = await OverviewWorkflow.LoadAsync(workspace.Services, project, None);

        Assert.AreEqual("Summer Days", overview.Game?.Title);
        Assert.AreEqual("夏の日", overview.Game?.Original);
        Assert.AreEqual(StepState.Done, Step(overview, ProjectStep.ContextAndModel).State);
        Assert.AreEqual("fake-small · Summer Days, from VNDB", Step(overview, ProjectStep.ContextAndModel).Summary);
        Assert.AreEqual(ProjectStep.Translate, overview.Next?.Step);
    }

    [TestMethod]
    public async Task BuiltAndInstalledPatch_CountsAsDone_EvenWithLinesLeft()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        FakeGame.Translate(TestWorkspace.Chapter1File(project), new() { ["scenario/ch01.fakescript#0001"] = "Good morning!" });
        await PipelineWorkflow.ImportAsync(project, None);
        await PipelineWorkflow.RepackAsync(workspace.Services, project, new RepackOptions(), None);
        await PipelineWorkflow.InstallAsync(workspace.Services, project, None);

        ProjectOverview overview = await OverviewWorkflow.LoadAsync(workspace.Services, project, None);

        AssertStates(overview, StepState.Done, StepState.Done, StepState.Done, StepState.Next,
            StepState.Waiting, StepState.Done, StepState.Done, StepState.Done);
        StringAssert.StartsWith(Step(overview, ProjectStep.Build).Summary, "Built ");
        StringAssert.EndsWith(Step(overview, ProjectStep.Build).Summary, " · patch2.fakearc");
        StringAssert.StartsWith(Step(overview, ProjectStep.Install).Summary, "Installed ");

        await PipelineWorkflow.UninstallAsync(project, None);
        Assert.AreEqual("Not installed", Step(await OverviewWorkflow.LoadAsync(workspace.Services, project, None), ProjectStep.Install).Summary);
    }

    [TestMethod]
    public async Task Patch_NamesThePatch_ThenTheBuiltFile_ThenWhatIsInstalled()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();

        PatchState before = OverviewWorkflow.Patch(workspace.Services, project);
        Assert.AreEqual("patch2.fakearc", before.PatchName);
        Assert.IsNull(before.Built);
        Assert.IsNull(before.BuiltAt);
        Assert.IsNull(before.Installed);

        FakeGame.Translate(TestWorkspace.Chapter1File(project), new() { ["scenario/ch01.fakescript#0001"] = "Good morning!" });
        await PipelineWorkflow.ImportAsync(project, None);
        await PipelineWorkflow.RepackAsync(workspace.Services, project, new RepackOptions(), None);
        PatchState built = OverviewWorkflow.Patch(workspace.Services, project);
        CollectionAssert.AreEqual(new[] { Path.Combine(project.BuildDirectory, "patch2.fakearc") }, built.Built!.ToArray());
        Assert.IsNotNull(built.BuiltAt);
        Assert.IsNull(built.Installed);

        await PipelineWorkflow.InstallAsync(workspace.Services, project, None);
        PatchState installed = OverviewWorkflow.Patch(workspace.Services, project);
        CollectionAssert.AreEqual(new[] { "patch2.fakearc" }, installed.Installed!.Files.Select(f => f.FileName).ToArray());
    }

    [TestMethod]
    public async Task MovedGame_IsAProblemToFixFirst()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        Directory.Delete(project.Config.GameDirectory, recursive: true);

        ProjectOverview overview = await OverviewWorkflow.LoadAsync(workspace.Services, project, None);

        Assert.AreEqual(StepState.Problem, Step(overview, ProjectStep.CheckGame).State);
        Assert.AreEqual($"The game folder wasn't found: {project.Config.GameDirectory}", Step(overview, ProjectStep.CheckGame).Summary);
        Assert.AreEqual(ProjectStep.CheckGame, overview.Next?.Step);
        Assert.AreEqual(StepState.Done, Step(overview, ProjectStep.Export).State, "What's in the project folder still counts.");
    }

    [TestMethod]
    public async Task InitPlan_ListsTheArchives_AndTheEnginesWarning()
    {
        using var workspace = new TestWorkspace();
        workspace.Engine.GameFolderProblem = "This copy of the game isn't the one Windows starts.";

        InitPlan plan = await InitWorkflow.PlanAsync(workspace.Services, FakeGame.Create(workspace.Temp), None);

        CollectionAssert.AreEqual(new[] { "data.fakearc", "patch.fakearc" }, plan.Archives.ToArray());
        Assert.AreEqual("This copy of the game isn't the one Windows starts.", plan.FolderWarning);
    }

    [TestMethod]
    public async Task LoadGame_WithoutAFetch_OrFromAnEditedFile_IsNull()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();
        Assert.IsNull(await ContextWorkflow.LoadGameAsync(project, None));

        string folder = Path.Combine(project.Root, PromptInputs.ContextFolder);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ContextWorkflow.VndbFile), "not json");
        Assert.IsNull(await ContextWorkflow.LoadGameAsync(project, None));
    }
}
