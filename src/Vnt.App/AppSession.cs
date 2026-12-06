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
    private const string Working = "Working…";

    private Project? _project;
    private bool _busy;
    private string _busyText = Working;

    internal AppSession(VntServices services, string toolDirectory)
    {
        Services = services;
        ToolDirectory = toolDirectory;
        Translation = new TranslationRun(this);
    }

    /// <summary>The AI translation running or last run: it goes on when its page is left.</summary>
    public TranslationRun Translation { get; }

    /// <summary>What the title bar says while a change runs: "Working…", or how far a translation is.</summary>
    public string BusyText
    {
        get => _busyText;
        internal set => Set(ref _busyText, value);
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

    /// <summary>Closes the named project, if it's the open one: it was deleted.</summary>
    public void CloseProject(string name)
    {
        if (string.Equals(Project?.Name, name, StringComparison.OrdinalIgnoreCase))
        {
            Project = null;
        }
    }

    /// <summary>Reads the open project's project.json again, for changes made with <c>vnt.exe</c> meanwhile.</summary>
    public async Task<Project> ReloadProjectAsync()
    {
        Project project = Project ?? throw new InvalidOperationException("No project is open.");
        Project reloaded = await ReadAsync(ct => Project.LoadAsync(project.Root, ct));
        Project = reloaded;
        return reloaded;
    }

    /// <summary>Runs a change off the UI thread. An error when another change is still running.</summary>
    /// <param name="cancellationToken">Stops the change, for one with a Cancel button.</param>
    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
    {
        RequireIdle();
        IsBusy = true;
        try
        {
            return await Task.Run(() => work(cancellationToken), CancellationToken.None);
        }
        finally
        {
            IsBusy = false;
            BusyText = Working;
        }
    }

    /// <summary>An error when a change is running, since only one runs at a time.</summary>
    public void RequireIdle()
    {
        if (IsBusy)
        {
            throw new VntException(Translation.IsRunning
                ? "A translation is running. Wait for it to finish, or cancel it on the Translate page, then try again."
                : "Another change is still being made. Wait for it to finish, then try again.");
        }
    }

    /// <summary>Runs a change off the UI thread. An error when another change is still running.</summary>
    public Task RunAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default) => RunAsync(
        async ct =>
        {
            await work(ct);
            return true;
        },
        cancellationToken);

    /// <summary>Reads off the UI thread. Reading can go on while a change runs.</summary>
    public static Task<T> ReadAsync<T>(Func<CancellationToken, Task<T>> work) => Task.Run(() => work(CancellationToken.None));
}
