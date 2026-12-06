namespace Vnt.App;

/// <summary>The app's pages.</summary>
internal enum AppPage
{
    Projects,
    NewProject,
    Overview,
    CheckGame,
    Unpack,
    GameContext,
    Translate,

    // The editors, under Edit in the pane.
    Lines,
    Names,
    Glossary,
    Brief,
    Images,
    TestRun,

    Review,
    Build,
    ProjectSettings,
    Settings,
}

internal static class AppPages
{
    /// <summary>The open project's pages, which need a project.</summary>
    public static bool IsProjectPage(AppPage page) => page is not (AppPage.Projects or AppPage.NewProject or AppPage.Settings);
}

/// <summary>A page whose changes are saved with a Save button: leaving it, or closing the window, asks about unsaved ones.</summary>
internal interface IEditorPage
{
    ViewModels.EditorViewModel Editor { get; }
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
