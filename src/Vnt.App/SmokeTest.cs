using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using Vnt.App.ViewModels;
using Vnt.Core.Projects;
using Vnt.Workflows;
using Vnt.Workflows.Projects;

namespace Vnt.App;

/// <summary>
/// <c>--smoke-test</c>: how long the first page took to show, then a visit to every page, for release checks. The
/// active project's pages are visited without changing which project is active, and nothing is changed.
/// </summary>
internal static class SmokeTest
{
    private static readonly TimeSpan PageTimeout = TimeSpan.FromSeconds(30);

    public static async Task RunAsync(MainWindow window, AppSession session, string reportPath)
    {
        var lines = new List<string>();
        var problems = new List<string>();
        await VisitAsync(window, null, lines, problems);
        TimeSpan started = DateTime.Now - Process.GetCurrentProcess().StartTime;

        Project? active = null;
        try
        {
            active = await AppSession.ReadAsync(ct => ProjectWorkflow.OpenAsync(session.Services, null, ct));
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            lines.Add($"active project: none ({ex.Message})");
        }

        List<AppPage> tour = [AppPage.Projects, AppPage.NewProject, AppPage.Settings];
        if (active is not null)
        {
            session.Show(active);
            // These pages only read when they open: the game folder, and the project's files.
            tour.AddRange(new[]
            {
                AppPage.Overview, AppPage.CheckGame, AppPage.Unpack, AppPage.GameContext, AppPage.Translate,
                AppPage.Lines, AppPage.Names, AppPage.Glossary, AppPage.Brief, AppPage.Images, AppPage.TestRun,
                AppPage.Review, AppPage.Build, AppPage.ProjectSettings,
            });
        }

        foreach (AppPage page in tour)
        {
            window.Navigate(page);
            await VisitAsync(window, page, lines, problems);
        }

        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"started: {(problems.Count == 0 ? "yes" : "with a problem")}");
        text.AppendLine(CultureInfo.InvariantCulture, $"version: {Version()}");
        text.AppendLine(CultureInfo.InvariantCulture, $"vnt.exe version: {ToolFolder.CliVersion(session.ToolDirectory) ?? "no vnt.exe"}");
        text.AppendLine(CultureInfo.InvariantCulture, $"tool folder: {session.ToolDirectory}");
        text.AppendLine(CultureInfo.InvariantCulture, $"milliseconds to show the first page: {started.TotalMilliseconds:0}");
        foreach (string line in lines.Concat(problems.Select(p => $"problem: {p}")))
        {
            text.AppendLine(line);
        }

        await File.WriteAllTextAsync(reportPath, text.ToString());
    }

    /// <summary>The report when the app crashes: the exception, such as one trimming caused in the published app.</summary>
    public static void WriteCrash(string reportPath, Exception exception)
    {
        try
        {
            File.WriteAllText(reportPath, $"started: no, it crashed\r\nversion: {Version()}\r\ncrash: {exception}\r\n");
        }
        catch (IOException)
        {
            // The report's folder is gone; the exit code still says the app failed.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The app's version, without the source-revision suffix.</summary>
    public static string Version()
    {
        string version = typeof(SmokeTest).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        int plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 ? version[..plus] : version;
    }

    private static async Task VisitAsync(MainWindow window, AppPage? page, List<string> lines, List<string> problems)
    {
        var watch = Stopwatch.StartNew();
        IAppPage? shown = window.CurrentPage;
        string name = page is { } named ? AppOptions.NameOf(named) : "first";
        if (shown is null)
        {
            problems.Add($"page {name} didn't show");
            return;
        }

        if (await Task.WhenAny(shown.Ready, Task.Delay(PageTimeout)) != shown.Ready)
        {
            problems.Add($"page {name} didn't finish loading in {PageTimeout.TotalSeconds:0} seconds");
            return;
        }

        lines.Add($"page {name}: {shown.Describe()} ({watch.ElapsedMilliseconds} ms)");
        if (shown.Problem is { } problem)
        {
            problems.Add($"page {name}: {problem}");
        }
    }
}
