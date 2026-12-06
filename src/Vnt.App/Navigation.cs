namespace Vnt.App;

/// <summary>The app's pages.</summary>
internal enum AppPage
{
    Projects,
    NewProject,
    Overview,
    CheckGame,
    Unpack,
    Review,
    Build,
    ProjectSettings,
    Settings,
}

internal static class AppPages
{
    /// <summary>The open project's pages, which need a project.</summary>
    public static bool IsProjectPage(AppPage page) =>
        page is AppPage.Overview or AppPage.CheckGame or AppPage.Unpack or AppPage.Review or AppPage.Build or AppPage.ProjectSettings;
}

/// <summary>What the shell and the smoke test need from a page.</summary>
internal interface IAppPage
{
    /// <summary>Completes once the page shows its data, or the problem reading it.</summary>
    Task Ready { get; }

    /// <summary>A line about what the page shows, for the smoke test's report.</summary>
    string Describe();

    /// <summary>The error the page shows, if any.</summary>
    string? Problem { get; }
}

/// <summary>A page's first load: <see cref="Ready"/> completes when it's done, whether or not it went well.</summary>
internal sealed class PageLoad
{
    private readonly TaskCompletionSource _done = new();

    public Task Ready => _done.Task;

    /// <summary>Starts the load. It shows its own errors on the page, so it doesn't throw.</summary>
    public async void Start(Func<Task> load)
    {
        try
        {
            await load();
        }
        finally
        {
            _done.TrySetResult();
        }
    }
}
