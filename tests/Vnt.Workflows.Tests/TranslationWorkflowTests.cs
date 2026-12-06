using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Projects;
using Vnt.Testing;
using Vnt.Translation;
using Vnt.Workflows.Translation;

namespace Vnt.Workflows.Tests;

/// <summary>API keys, the model, and <c>vnt translate</c> up to the run, with the fake AI provider.</summary>
[TestClass]
public sealed class TranslationWorkflowTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [TestMethod]
    public async Task ApiKeys_AreSaved_Listed_OverriddenByTheVariable_AndRemoved()
    {
        using var workspace = new TestWorkspace();
        VntServices services = workspace.Services;
        ITranslationProvider provider = ApiKeyWorkflow.ProviderWithKey(services, "fake");
        Assert.IsNull(ApiKeyWorkflow.List(services).Single().Key);

        ApiKeyWorkflow.Save(services, provider, $"  {TestWorkspace.Key}  ");
        ApiKey saved = ApiKeyWorkflow.List(services).Single().Key!;
        Assert.AreEqual(TestWorkspace.Key, saved.Value);
        Assert.AreEqual(ApiKeySource.Saved, saved.Source);
        Assert.IsNull(ApiKeyWorkflow.OverridingVariable(services, provider));

        workspace.EnvironmentVariables["FAKE_API_KEY"] = "sk-from-the-variable";
        Assert.AreEqual("FAKE_API_KEY", ApiKeyWorkflow.OverridingVariable(services, provider));
        Assert.AreEqual("sk-from-the-variable", ApiKeyWorkflow.Find(services, provider, null)?.Value);

        Assert.IsTrue(ApiKeyWorkflow.Remove(services, provider));
        Assert.IsFalse(ApiKeyWorkflow.Remove(services, provider));
        Assert.ThrowsExactly<VntException>(() => ApiKeyWorkflow.Save(services, provider, " "));
    }

    [TestMethod]
    public void ApiKeys_OfAProviderWithoutOne_AreTurnedAway()
    {
        using var workspace = new TestWorkspace();
        var local = new FakeTranslationProvider { Id = "local", DisplayName = "Local server", IsLocal = true, ApiKeyVariable = null };
        VntServices services = workspace.Services with { Providers = new ProviderRegistry([local]) };

        VntException error = Assert.ThrowsExactly<VntException>(() => ApiKeyWorkflow.ProviderWithKey(services, "local"));
        Assert.AreEqual("Local server doesn't need an API key.", error.Message);
    }

    [TestMethod]
    public void MissingKey_OffersToSaveOne_ForThatProvider()
    {
        VntException error = ApiKeyWorkflow.Missing(new FakeTranslationProvider());

        Assert.AreEqual("No Fake AI API key. Save one with 'vnt config api-key fake', or set FAKE_API_KEY.", error.Message);
        Assert.AreEqual(VntFixAction.SetApiKey, error.Fix?.Action);
        Assert.AreEqual("fake", error.Fix?.Value);
    }

    [TestMethod]
    public void Menu_ListsNewestFirst_AndSetsAsideModelsThatCantTranslate()
    {
        ModelMenu menu = ModelWorkflow.Menu(new FakeTranslationProvider().Models);

        CollectionAssert.AreEqual(new[] { "claude-opus-5-5", "fake-small" }, menu.Translating.Select(m => m.Id).ToArray());
        Assert.AreEqual(3, menu.All.Count);
        Assert.IsTrue(menu.HasHidden);
        Assert.AreEqual("1M", ModelWorkflow.FormatTokens(1_000_000));
        Assert.AreEqual("Fake AI", ModelWorkflow.ShortName(new FakeTranslationProvider()));
    }

    [TestMethod]
    public async Task Check_UsesTheProvidersList_OnlyWithAKey()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();

        ModelCheck withoutKey = await ModelWorkflow.CheckAsync(workspace.Services, project, workspace.Provider, null, "fake-small", None);
        Assert.IsNull(withoutKey.Choice.DisplayName, "Without a key the list can't be read; the model is taken as typed.");
        Assert.IsNull(withoutKey.Warning);

        workspace.EnvironmentVariables["FAKE_API_KEY"] = TestWorkspace.Key;
        ModelCheck listed = await ModelWorkflow.CheckAsync(workspace.Services, project, workspace.Provider, null, "FAKE-SMALL", None);
        Assert.AreEqual("Fake Small", listed.Choice.DisplayName);
        Assert.IsNull(listed.Warning);

        ModelCheck typed = await ModelWorkflow.CheckAsync(workspace.Services, project, workspace.Provider, null, "fake-new", None);
        Assert.AreEqual("fake-new", typed.Choice.Id);
        Assert.AreEqual("'fake-new' isn't in Fake AI's list of models; it was saved as typed.", typed.Warning);
    }

    [TestMethod]
    public void Settings_ForANewModel_KeepTheTuningThatDoesntDependOnIt()
    {
        var previous = new TranslationSettings
        {
            Provider = "fake",
            Model = "fake-small",
            MaxCost = 5,
            BatchLines = 40,
            Concurrency = 2,
            ApiKeyEnv = "MY_KEY",
        };
        var other = new FakeTranslationProvider { Id = "other" };

        TranslationSettings sameProvider = ModelWorkflow.Settings(previous, new FakeTranslationProvider(), null, new ModelChoice("claude-opus-5-5"), null);
        TranslationSettings otherProvider = ModelWorkflow.Settings(previous, other, null, new ModelChoice("x"), null);

        Assert.AreEqual("claude-opus-5-5", sameProvider.Model);
        Assert.AreEqual(2, sameProvider.Concurrency);
        Assert.AreEqual("MY_KEY", sameProvider.ApiKeyEnv);
        Assert.AreEqual(5m, otherProvider.MaxCost, "The maximum cost doesn't depend on the provider.");
        Assert.AreEqual(40, otherProvider.BatchLines);
        Assert.IsNull(otherProvider.Concurrency, "Concurrency is the provider's.");
        Assert.IsNull(otherProvider.ApiKeyEnv);
    }

    [TestMethod]
    public async Task Preflight_SaysWhatIsMissing_UntilARunCanStart()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.CreateProjectAsync();
        VntFix noFiles = await TestWorkspace.FixOfAsync(() =>
        {
            TranslateWorkflow.RequireTranslationFiles(project);
            return Task.CompletedTask;
        });
        Assert.AreEqual(VntFixAction.Export, noFiles.Action);

        project = await ExportedAsync(workspace, project);
        TranslatePreflight noModel = await TranslateWorkflow.PreflightAsync(workspace.Services, project, None);
        Assert.IsTrue(noModel.NeedsModel);
        Assert.IsFalse(noModel.Ready);
        Assert.IsTrue(noModel.Advice.NoContext);
        Assert.AreEqual(2, noModel.Advice.UntranslatedNames);
        Assert.AreEqual(VntFixAction.ChooseModel, (await TestWorkspace.FixOfAsync(() => Task.FromResult(ModelWorkflow.Require(project)))).Action);

        await ModelWorkflow.SaveAsync(project, workspace.Provider, null, new ModelChoice("fake-small"), null, None);
        TranslatePreflight noKey = await TranslateWorkflow.PreflightAsync(workspace.Services, project, None);
        Assert.IsFalse(noKey.NeedsModel);
        Assert.IsTrue(noKey.NeedsKey);

        workspace.EnvironmentVariables["FAKE_API_KEY"] = TestWorkspace.Key;
        TranslatePreflight ready = await TranslateWorkflow.PreflightAsync(workspace.Services, project, None);
        Assert.IsTrue(ready.Ready);
        Assert.AreEqual(TestWorkspace.Key, ready.Key?.Value);
    }

    [TestMethod]
    public async Task Preview_ShowsTheFirstRequest_WithoutSendingIt()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        PreparedPrompt prepared = await TranslateWorkflow.PreparePromptAsync(workspace.Services, project, None);
        Assert.IsNull(prepared.LengthProblem);

        PromptPreview lines = await TranslateWorkflow.PreviewAsync(project, prepared, new TranslateOptions(), namesOnly: false, None);
        PromptPreview names = await TranslateWorkflow.PreviewAsync(project, prepared, new TranslateOptions(), namesOnly: true, None);

        Assert.AreEqual(prepared.Prompt.System, lines.System);
        Assert.IsTrue(lines.Requests > 0);
        StringAssert.Contains(lines.FirstRequest, "おはよう");
        Assert.IsNull(names.Requests);
        StringAssert.Contains(names.FirstRequest, "ハル");
        Assert.AreEqual(0, workspace.Provider.RequestCount);
    }

    [TestMethod]
    public async Task Run_ReportsEachRequest_AsItFinishes()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        TranslationSettings settings = await ModelWorkflow.SaveAsync(project, workspace.Provider, null, new ModelChoice("fake-small"), null, None);
        PreparedPrompt prepared = await TranslateWorkflow.PreparePromptAsync(workspace.Services, project, None);
        var key = new ApiKey(TestWorkspace.Key, ApiKeySource.Saved, null);
        TranslateSetup setup = TranslateWorkflow.CreateSetup(workspace.Services, project, settings, key, null, prepared);
        var reports = new List<TranslationProgress>();

        var runner = new TranslationRunner(setup, useCache: false, new SynchronousProgress<TranslationProgress>(reports.Add));
        TranslateResult result = await runner.RunAsync(new TranslateOptions(UseCache: false), None);

        Assert.AreEqual(result.Selected, result.Translated);
        List<RequestDone> done = reports.OfType<RequestDone>().ToList();
        Assert.AreNotEqual(0, done.Count);
        CollectionAssert.AreEqual(Enumerable.Range(1, done.Count).ToList(), done.Select(d => d.Done).ToList(), "One report per planned request, in order.");
        Assert.IsTrue(done.All(d => d.Total == done.Count));
        Assert.AreEqual(result.Translated, done.Sum(d => d.Translated));
        Assert.AreEqual(TestWorkspace.Key, workspace.Provider.Keys.Distinct().Single());
    }

    [TestMethod]
    public async Task Start_SetsUpARun_AndARunCancelledMidwayResumesWhereItStopped()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        Assert.AreEqual(VntFixAction.ChooseModel, (await TestWorkspace.FixOfAsync(() =>
            TranslateWorkflow.StartAsync(workspace.Services, project, null, requireKey: true, None))).Action);

        // Requests of two lines, one at a time, so a run has several and stops between two of them.
        await ModelWorkflow.SaveAsync(project, workspace.Provider, null, new ModelChoice("fake-small"), null, None);
        await project.UpdateAsync(c => c with { Translation = c.Translation! with { BatchLines = 2, Concurrency = 1 } }, None);
        Assert.AreEqual(VntFixAction.SetApiKey, (await TestWorkspace.FixOfAsync(() =>
            TranslateWorkflow.StartAsync(workspace.Services, project, null, requireKey: true, None))).Action);
        File.Delete(Path.Combine(project.Root, GoldenPrompt.FileName)); // Export wrote it; deleted by hand.
        TranslateStart forEstimate = await TranslateWorkflow.StartAsync(workspace.Services, project, null, requireKey: false, None);
        Assert.IsTrue(forEstimate.CreatedPrompt);
        Assert.IsNull(forEstimate.Setup.Connection.ApiKey);

        workspace.EnvironmentVariables["FAKE_API_KEY"] = TestWorkspace.Key;
        TranslateStart start = await TranslateWorkflow.StartAsync(workspace.Services, project, null, requireKey: true, None);
        Assert.IsFalse(start.CreatedPrompt);
        var options = new TranslateOptions(UseCache: false);
        int total = await TranslateWorkflow.CountLinesAsync(project, start.Prepared, options, None);
        Assert.IsTrue(total > 4, $"{total} lines.");

        // Cancelled while the second request is answered: the first one's lines are saved, the second's are not.
        using var cancel = new CancellationTokenSource();
        int answered = 0;
        workspace.Provider.Answer = (_, _) =>
        {
            if (++answered == 2)
            {
                cancel.Cancel();
            }

            return null;
        };
        var reports = new List<RequestDone>();
        TranslationRunner runner = TranslateWorkflow.CreateRunner(start.Setup, options, new SynchronousProgress<TranslationProgress>(p =>
        {
            if (p is RequestDone done)
            {
                reports.Add(done);
            }
        }));
        await Assert.ThrowsAsync<OperationCanceledException>(() => runner.RunAsync(options, cancel.Token));
        RequestDone first = reports.Single();
        int left = await TranslateWorkflow.CountLinesAsync(project, start.Prepared, options, None);
        Assert.AreEqual(total - first.Translated, left);

        workspace.Provider.Answer = null;
        TranslateResult resumed = await TranslateWorkflow.CreateRunner(start.Setup, options, null).RunAsync(options, None);
        Assert.AreEqual(left, resumed.Selected);
        Assert.AreEqual(left, resumed.Translated);
        Assert.AreEqual(0, await TranslateWorkflow.CountLinesAsync(project, start.Prepared, options, None));
        Assert.IsNull(BatchWorkflow.Waiting(project));
    }

    [TestMethod]
    public async Task Batches_NeedABatchApi_AndOnlyTheModelThatSubmittedOneCollectsIt()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        TranslationSettings settings = await ModelWorkflow.SaveAsync(project, workspace.Provider, null, new ModelChoice("fake-small"), null, None);
        PreparedPrompt prepared = await TranslateWorkflow.PreparePromptAsync(workspace.Services, project, None);
        var key = new ApiKey(TestWorkspace.Key, ApiKeySource.Saved, null);
        TranslateSetup setup = TranslateWorkflow.CreateSetup(workspace.Services, project, settings, key, null, prepared);
        Assert.IsNull(BatchWorkflow.FindWaiting(setup));

        BatchWorkflow.RequireBatchMode(setup);
        BatchJob? job = await new TranslationRunner(setup, useCache: false).SubmitBatchAsync(new TranslateOptions(), None);
        Assert.IsNotNull(job);
        Assert.AreEqual(job.BatchId, BatchWorkflow.FindWaiting(setup)?.BatchId);
        Assert.AreEqual(job.BatchId, BatchWorkflow.Waiting(project)?.BatchId);

        TranslateSetup otherModel = TranslateWorkflow.CreateSetup(workspace.Services, project, settings, key, "claude-opus-5-5", prepared);
        VntException error = Assert.ThrowsExactly<VntException>(() => BatchWorkflow.FindWaiting(otherModel));
        StringAssert.StartsWith(error.Message, "A batch for fake-small (fake) is waiting.");

        TranslateSetup local = setup with { Provider = new FakeTranslationProvider { IsLocal = true } };
        Assert.AreEqual(VntFixAction.Translate, (await TestWorkspace.FixOfAsync(() =>
        {
            BatchWorkflow.RequireBatchMode(local);
            return Task.CompletedTask;
        })).Action);
    }

    private static async Task<Project> ExportedAsync(TestWorkspace workspace, Project project)
    {
        await Pipeline.UnpackWorkflow.RunAsync(workspace.Services, project, new Pipeline.UnpackRequest(), null, None);
        await Pipeline.PipelineWorkflow.ExportAsync(workspace.Services, project, None);
        return project;
    }
}
