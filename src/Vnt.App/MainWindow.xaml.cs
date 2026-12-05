using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using Microsoft.UI.Xaml;
using Vnt.Core;
using Vnt.Workflows;
using Vnt.Workflows.Projects;

namespace Vnt.App;

/// <summary>The spike's window: the projects of vnt's tool folder, as <c>vnt projects</c> lists them.</summary>
public sealed partial class MainWindow : Window
{
    private readonly AppOptions _options;

    internal MainWindow(AppOptions options)
    {
        _options = options;
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "icon.ico"));
        _ = LoadProjectsAsync();
    }

    private async Task LoadProjectsAsync()
    {
        string toolDirectory = ToolFolder.Find(AppContext.BaseDirectory, _options.ToolDirectory);
        string? projectsDirectory = null;
        int projectCount = 0;
        string? problem = null;
        try
        {
            ProjectList list = await ProjectWorkflow.ListAsync(VntServices.CreateDefault(toolDirectory), CancellationToken.None);
            List<ProjectRow> rows = list.Projects
                .Select(p => new ProjectRow(p.Project.Name, p.EngineName, p.Project.Config.GameDirectory, p.IsActive))
                .ToList();

            projectsDirectory = list.ProjectsDirectory;
            projectCount = rows.Count;
            ProjectsFolderText.Text = $"Projects folder: {projectsDirectory}";
            ProjectList.ItemsSource = rows;
            EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex) when (ex is VntException or IOException or UnauthorizedAccessException)
        {
            problem = ex.Message;
            ErrorBar.Message = ex.Message;
            ErrorBar.IsOpen = true;
        }

        if (_options.SmokeTestReport is { } report)
        {
            await WriteSmokeTestReportAsync(report, toolDirectory, projectsDirectory, projectCount, problem);
            Application.Current.Exit();
        }
    }

    /// <summary><c>--smoke-test</c>: what the app found and how long it took to show it, for release checks.</summary>
    private static async Task WriteSmokeTestReportAsync(
        string path, string toolDirectory, string? projectsDirectory, int projectCount, string? problem)
    {
        TimeSpan elapsed = DateTime.Now - Process.GetCurrentProcess().StartTime;
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"started: {(problem is null ? "yes" : "with a problem")}");
        text.AppendLine(CultureInfo.InvariantCulture, $"version: {Version()}");
        text.AppendLine(CultureInfo.InvariantCulture, $"tool folder: {toolDirectory}");
        text.AppendLine(CultureInfo.InvariantCulture, $"projects folder: {projectsDirectory}");
        text.AppendLine(CultureInfo.InvariantCulture, $"projects: {projectCount}");
        text.AppendLine(CultureInfo.InvariantCulture, $"milliseconds to show them: {elapsed.TotalMilliseconds:0}");
        if (problem is not null)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"problem: {problem}");
        }

        await File.WriteAllTextAsync(path, text.ToString());
    }

    /// <summary>The version from the build, without the source-revision suffix.</summary>
    private static string Version()
    {
        string version = typeof(MainWindow).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        int plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 ? version[..plus] : version;
    }
}
