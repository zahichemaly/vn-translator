using Vnt.App.ViewModels;
using Vnt.Core;
using Vnt.Core.Projects;
using Vnt.Workflows;
using Vnt.Workflows.Projects;

namespace Vnt.App;

/// <summary>
/// What the pages share: vnt's services, the open project, and the gate that lets one change run at a time. Work runs
/// on the thread pool, so the window never freezes; results come back on the UI thread.
/// </summary>
public sealed partial class AppSession : ObservableObject
{
    private Project? _project;
    private bool _busy;

    internal AppSession(VntServices services, string toolDirectory)
    {
        Services = services;
        ToolDirectory = toolDirectory;
    }

    public VntServices Services { get; }

    /// <summary>vnt's tool folder, whose settings and projects the app shares with <c>vnt.exe</c>.</summary>
    public string ToolDirectory { get; }

    /// <summary>The open project; null until one is opened.</summary>
    public Project? Project
    {
        get => _project;
        private set => Set(ref _project, value);
    }

    /// <summary>A change is running; another has to wait for it.</summary>
    public bool IsBusy
    {
        get => _busy;
        private set => Set(ref _busy, value);
    }

    /// <summary>Opens a project and makes it the active project, for <c>vnt.exe</c> too, as <c>vnt use</c> does.</summary>
    public async Task<Project> OpenProjectAsync(string name)
    {
        Project project = await RunAsync(ct => ProjectWorkflow.UseAsync(Services, name, ct));
        Project = project;
        return project;
    }

    /// <summary>Shows a project that is already the active one: just created, or the active one at start.</summary>
    public void Show(Project project) => Project = project;

    /// <summary>Reads the open project's project.json again, for changes made with <c>vnt.exe</c> meanwhile.</summary>
    public async Task<Project> ReloadProjectAsync()
    {
        Project project = Project ?? throw new InvalidOperationException("No project is open.");
        Project reloaded = await ReadAsync(ct => Project.LoadAsync(project.Root, ct));
        Project = reloaded;
        return reloaded;
    }

    /// <summary>Runs a change off the UI thread. An error when another change is still running.</summary>
    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work)
    {
        if (IsBusy)
        {
            throw new VntException("Another change is still being made. Wait for it to finish, then try again.");
        }

        IsBusy = true;
        try
        {
            return await Task.Run(() => work(CancellationToken.None));
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Runs a change off the UI thread. An error when another change is still running.</summary>
    public Task RunAsync(Func<CancellationToken, Task> work) => RunAsync(async ct =>
    {
        await work(ct);
        return true;
    });

    /// <summary>Reads off the UI thread. Reading can go on while a change runs.</summary>
    public static Task<T> ReadAsync<T>(Func<CancellationToken, Task<T>> work) => Task.Run(() => work(CancellationToken.None));
}
