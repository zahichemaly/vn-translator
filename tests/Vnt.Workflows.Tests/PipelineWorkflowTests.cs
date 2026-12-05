using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Workflows.Pipeline;
using TestRun = Vnt.Workflows.Pipeline.TestRun;

namespace Vnt.Workflows.Tests;

/// <summary><c>vnt unpack</c> to <c>vnt uninstall</c>, and the fixes offered when a step is skipped.</summary>
[TestClass]
public sealed class PipelineWorkflowTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [TestMethod]
    public async Task EveryStep_RunsInTurn_FromUnpackToUninstall()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();

        UnpackOutcome unpacked = await UnpackWorkflow.RunAsync(workspace.Services, project, new UnpackRequest(), null, None);
        Assert.IsNull(unpacked.NeedsKeys);
        Assert.AreEqual(2, unpacked.Result?.ScriptCount);

        ExportOutcome exported = await PipelineWorkflow.ExportAsync(workspace.Services, project, None);
        Assert.AreEqual(2, exported.Result.FileCount);
        Assert.IsTrue(exported.CreatedPrompt, "prompt.md is created the first time.");
        Assert.IsFalse((await PipelineWorkflow.ExportAsync(workspace.Services, project, None)).CreatedPrompt);

        FakeGame.Translate(TestWorkspace.Chapter1File(project), new() { ["scenario/ch01.fakescript#0001"] = "Good morning!" });
        ImportResult imported = await PipelineWorkflow.ImportAsync(project, None);
        Assert.AreEqual(1, imported.TranslatedCount);
        Assert.AreEqual(1, (await PipelineWorkflow.StatusAsync(project, None)).Scripts.Sum(s => s.Translated));
        Assert.AreEqual(0, (await PipelineWorkflow.ValidateAsync(workspace.Services, project, None)).Errors);

        RepackResult repacked = await PipelineWorkflow.RepackAsync(workspace.Services, project, new RepackOptions(), None);
        Assert.AreEqual(1, repacked.LineCount);

        InstallResult installed = await PipelineWorkflow.InstallAsync(workspace.Services, project, None);
        Assert.AreEqual(1, installed.Installed.Count);
        UninstallResult uninstalled = await PipelineWorkflow.UninstallAsync(project, None);
        CollectionAssert.AreEquivalent(installed.Installed.ToList(), uninstalled.Removed.ToList());
    }

    [TestMethod]
    public async Task Unpack_OfEncryptedArchives_AsksFirst_ThenReportsTheKeySearch()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();
        workspace.Engine.ArchiveKeysQuestion = "The archives are encrypted with fake keys.";
        var reports = new List<UnpackProgress>();
        var progress = new SynchronousProgress<UnpackProgress>(reports.Add);

        UnpackOutcome asked = await UnpackWorkflow.RunAsync(workspace.Services, project, new UnpackRequest(), progress, None);
        Assert.AreEqual("The archives are encrypted with fake keys.", asked.NeedsKeys);
        Assert.IsNull(asked.Result, "Nothing is unpacked until the user agrees to the key search.");
        Assert.AreEqual(0, workspace.Engine.KeySearches);

        UnpackOutcome unpacked = await UnpackWorkflow.RunAsync(
            workspace.Services, project, new UnpackRequest(FindKeys: true), progress, None);
        Assert.IsNull(unpacked.NeedsKeys);
        Assert.IsNotNull(unpacked.Result);
        Assert.AreEqual(1, workspace.Engine.KeySearches);
        CollectionAssert.AreEqual(
            new UnpackProgress[] { new FindingKeys("The archives are encrypted with fake keys."), new KeysFound("Found the fake keys.") },
            reports);
    }

    [TestMethod]
    public async Task StepsRunTooEarly_OfferTheStepBefore()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();

        Assert.AreEqual(VntFixAction.Unpack, (await TestWorkspace.FixOfAsync(() => PipelineWorkflow.ExportAsync(workspace.Services, project, None))).Action);
        Assert.AreEqual(VntFixAction.Unpack, (await TestWorkspace.FixOfAsync(() => PipelineWorkflow.StatusAsync(project, None))).Action);
        Assert.AreEqual(VntFixAction.Repack, (await TestWorkspace.FixOfAsync(() => PipelineWorkflow.InstallAsync(workspace.Services, project, None))).Action);

        await UnpackWorkflow.RunAsync(workspace.Services, project, new UnpackRequest(), null, None);
        Assert.AreEqual(VntFixAction.Export, (await TestWorkspace.FixOfAsync(() => PipelineWorkflow.ImportAsync(project, None))).Action);
        Assert.AreEqual(VntFixAction.Export, (await TestWorkspace.FixOfAsync(() => PipelineWorkflow.ValidateAsync(workspace.Services, project, None))).Action);

        await PipelineWorkflow.ExportAsync(workspace.Services, project, None);
        VntFix repack = await TestWorkspace.FixOfAsync(() => PipelineWorkflow.RepackAsync(workspace.Services, project, new RepackOptions(), None));
        Assert.AreEqual(VntFixAction.Import, repack.Action);
    }

    [TestMethod]
    public async Task Unpack_WithoutTheGameFolder_OffersToSetIt()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();
        Directory.Delete(project.Config.GameDirectory, recursive: true);

        VntFix fix = await TestWorkspace.FixOfAsync(() => UnpackWorkflow.RunAsync(workspace.Services, project, new UnpackRequest(), null, None));

        Assert.AreEqual(VntFixAction.SetGameFolder, fix.Action);
        Assert.AreEqual("If the game moved, run 'vnt config game <path>'.", fix.Text);
    }

    [TestMethod]
    public async Task TestRun_IsCreatedOnce()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();

        TestRun first = await PipelineWorkflow.LoadTestRunAsync(workspace.Services, project, None);
        TestRun second = await PipelineWorkflow.LoadTestRunAsync(workspace.Services, project, None);

        Assert.IsTrue(first.Created);
        Assert.IsFalse(second.Created);
        Assert.AreNotEqual(0, second.Cases.Count);
    }
}
