using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Projects;
using Vnt.Testing;
using Vnt.Translation;
using Vnt.Translation.Context;
using Vnt.Translation.Http;
using Vnt.Workflows.Pipeline;
using Vnt.Workflows.Projects;

namespace Vnt.Workflows.Tests;

/// <summary>
/// Workflow services over temporary tool, app data and documents folders, with only the fake engine, the fake AI
/// provider, VNDB's recorded answers and an empty set of environment variables.
/// </summary>
internal sealed class TestWorkspace : IDisposable
{
    public const string Key = "sk-fake-key-1234";

    /// <param name="engine">The fake engine with other options, such as interface images; by default, the plain one.</param>
    public TestWorkspace(FakeEngine? engine = null)
    {
        Engine = engine ?? new FakeEngine();
        Temp = new TempDirectory();
        Services = new VntServices(
            new VntPaths(
                Temp.CreateDirectory("tool"), Temp.CreateDirectory("appdata"), Temp.CreateDirectory("documents"), Temp.CreateDirectory("localappdata")),
            new EngineRegistry([Engine]))
        {
            Providers = new ProviderRegistry([Provider]),
            Environment = name => EnvironmentVariables.GetValueOrDefault(name),
            Vndb = new VndbClient(JsonHttp.Create(VndbFixtures.Handler())),
            MoveToRecycleBin = MoveToFakeRecycleBin,
        };
    }

    public TempDirectory Temp { get; }

    public FakeEngine Engine { get; }

    public FakeTranslationProvider Provider { get; } = new();

    /// <summary>What the workflows see as environment variables, such as FAKE_API_KEY.</summary>
    public Dictionary<string, string> EnvironmentVariables { get; } = new(StringComparer.Ordinal);

    public VntServices Services { get; }

    /// <summary>Folders the workflows moved to the Recycle Bin. The tests never use the real one: the folders are deleted.</summary>
    public List<string> Recycled { get; } = [];

    /// <summary>Plays the user who, asked whether to delete a folder for good, keeps it.</summary>
    public bool KeepFoldersThatCantBeRecycled { get; set; }

    /// <summary>A project for a new fake game, as <c>vnt init</c> creates it.</summary>
    public async Task<Project> CreateProjectAsync()
    {
        InitPlan plan = await InitWorkflow.PlanAsync(Services, FakeGame.Create(Temp), CancellationToken.None);
        return (await InitWorkflow.RunAsync(Services, plan, null, CancellationToken.None)).Project;
    }

    /// <summary>A project whose game is unpacked.</summary>
    public async Task<Project> UnpackedAsync()
    {
        Project project = await CreateProjectAsync();
        UnpackOutcome outcome = await UnpackWorkflow.RunAsync(Services, project, new UnpackRequest(), null, CancellationToken.None);
        Assert.IsNotNull(outcome.Result);
        return project;
    }

    /// <summary>A project whose translation files are written.</summary>
    public async Task<Project> ExportedAsync()
    {
        Project project = await UnpackedAsync();
        await PipelineWorkflow.ExportAsync(Services, project, CancellationToken.None);
        return project;
    }

    /// <summary>The project's exported file for chapter 1.</summary>
    public static string Chapter1File(Project project) =>
        Path.Combine(project.TranslationDirectory, "scenario", "ch01.fakescript.json");

    /// <summary>Runs a workflow step that must fail, and returns the fix it offers.</summary>
    public static async Task<VntFix> FixOfAsync(Func<Task> step)
    {
        VntException error = await Assert.ThrowsExactlyAsync<VntException>(step);
        Assert.IsNotNull(error.Fix, $"'{error.Message}' offers no fix.");
        Assert.AreEqual($"{error.Problem} {error.Fix.Text}", error.Message, "The command line shows the problem, then the fix.");
        return error.Fix;
    }

    public void Dispose() => Temp.Dispose();

    private bool MoveToFakeRecycleBin(string folder)
    {
        if (KeepFoldersThatCantBeRecycled)
        {
            return false;
        }

        Directory.Delete(folder, recursive: true);
        Recycled.Add(folder);
        return true;
    }
}
