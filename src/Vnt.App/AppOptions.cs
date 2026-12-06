namespace Vnt.App;

/// <summary>
/// The app's command line, for development and release checks. People start the app without one. Unknown arguments
/// are ignored: a window has nowhere to print them.
/// </summary>
/// <param name="ToolDirectory">
/// <c>--tool-dir &lt;folder&gt;</c>: the folder whose <c>vnt.settings.json</c> and projects to use, such as the debug
/// <c>vnt.exe</c>'s folder in development. By default, <see cref="Workflows.ToolFolder.Find"/> decides.
/// </param>
/// <param name="SmokeTestReport">
/// <c>--smoke-test &lt;file&gt;</c>: once the first page shows, visit every page, write a short report to this file
/// and close. The active project's pages are visited without changing the active project.
/// </param>
/// <param name="Page">
/// <c>--page &lt;name&gt;</c>: the page to start on: <c>projects</c> (the default), <c>new-project</c>,
/// <c>overview</c>, <c>check-game</c>, <c>unpack</c>, <c>game-context</c>, <c>translate</c>, the editors
/// (<c>lines</c>, <c>names</c>, <c>glossary</c>, <c>brief</c>, <c>images</c>, <c>test-run</c>), <c>review</c>,
/// <c>build</c>, <c>project-settings</c> or <c>settings</c>.
/// </param>
/// <param name="Project">
/// <c>--project &lt;name&gt;</c>: the project a project's page shows at start, without making it the active project;
/// by default, the active one.
/// </param>
/// <param name="Game">
/// <c>--game &lt;folder&gt;</c>: the game folder the new project page starts with.
/// </param>
internal sealed record AppOptions(string? ToolDirectory, string? SmokeTestReport, AppPage Page, string? Project, string? Game)
{
    public static AppOptions Parse(IReadOnlyList<string> args)
    {
        string? toolDirectory = null;
        string? smokeTestReport = null;
        AppPage page = AppPage.Projects;
        string? project = null;
        string? game = null;
        for (int i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--tool-dir" when i + 1 < args.Count:
                    toolDirectory = args[++i];
                    break;
                case "--smoke-test" when i + 1 < args.Count:
                    smokeTestReport = args[++i];
                    break;
                case "--page" when i + 1 < args.Count:
                    page = PageNamed(args[++i]) ?? page;
                    break;
                case "--project" when i + 1 < args.Count:
                    project = args[++i];
                    break;
                case "--game" when i + 1 < args.Count:
                    game = args[++i];
                    break;
            }
        }

        return new AppOptions(toolDirectory, smokeTestReport, page, project, game);
    }

    /// <summary>The page's name on the command line and in the smoke test's report.</summary>
    public static string NameOf(AppPage page) => page switch
    {
        AppPage.NewProject => "new-project",
        AppPage.CheckGame => "check-game",
        AppPage.GameContext => "game-context",
        AppPage.ProjectSettings => "project-settings",
        AppPage.TestRun => "test-run",
        _ => page.ToString().ToLowerInvariant(),
    };

    private static AppPage? PageNamed(string name) =>
        Enum.GetValues<AppPage>().Select(p => (AppPage?)p).FirstOrDefault(p => NameOf(p!.Value) == name);
}
