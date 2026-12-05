using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Projects;
using Vnt.Core.Text;

namespace Vnt.Workflows.Projects;

/// <summary>Word-wrap settings detected from the game, or why there are none.</summary>
/// <param name="Settings">What was detected and saved in project.json; null when nothing was.</param>
/// <param name="Problem">Why detecting failed, when it did.</param>
public sealed record WrapSetup(WrapSettings? Settings, string? Problem);

/// <summary>The projects folder after a change.</summary>
/// <param name="LeftBehind">Projects in the previous folder, which weren't moved; 0 when the folder didn't change.</param>
public sealed record ProjectsFolderChange(string Folder, string Previous, int LeftBehind);

/// <summary>
/// The settings <c>vnt config</c> changes, apart from the model and API keys: the game folder, the projects folder and
/// word wrap. Values typed by the user are checked by the <c>TryParse</c> methods first.
/// </summary>
public static class SettingsWorkflow
{
    /// <summary>A folder typed by the user, as vnt stores it.</summary>
    public static string FullPath(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    /// <summary>Points the project at another game folder. Returns a warning when it doesn't look like the project's engine.</summary>
    public static async Task<string?> SetGameFolderAsync(
        VntServices services, Project project, string folder, CancellationToken cancellationToken)
    {
        folder = FullPath(folder);
        if (!Directory.Exists(folder))
        {
            throw new VntException($"Folder not found: {folder}");
        }

        IEngine? engine = services.Engines.Find(project.Config.Engine);
        string? warning = engine is not null && engine.Detect(folder) == 0
            ? $"{folder} doesn't look like a {engine.DisplayName} game."
            : null;
        await project.UpdateAsync(c => c with { GameDirectory = folder }, cancellationToken);
        return warning;
    }

    /// <summary>Stores projects in another folder, creating it. Projects already in the old folder stay there.</summary>
    public static async Task<ProjectsFolderChange> SetProjectsFolderAsync(
        VntServices services, string folder, CancellationToken cancellationToken)
    {
        folder = FullPath(folder);
        Workspace workspace = await Workspace.LoadAsync(services.Paths, cancellationToken);
        string previous = workspace.ProjectsDirectory;
        int left = (await workspace.LoadProjectsAsync(cancellationToken)).Count;
        Directory.CreateDirectory(folder);
        await workspace.SetProjectsDirectoryAsync(folder, cancellationToken);
        bool moved = !string.Equals(Path.GetFullPath(previous), folder, StringComparison.OrdinalIgnoreCase);
        return new ProjectsFolderChange(folder, previous, moved ? left : 0);
    }

    /// <summary>Detects word-wrap settings from the game and saves them (<c>vnt config wrap auto</c>).</summary>
    public static Task<WrapSetup> DetectWrapAsync(VntServices services, Project project, CancellationToken cancellationToken) =>
        DetectWrapAsync(services.Engines.Get(project.Config.Engine), project, null, cancellationToken);

    /// <summary>Detects word-wrap settings from the game and saves them; nothing is saved when none are found.</summary>
    /// <param name="extractedFolder">Files extracted by another tool, for games whose archives can't be read.</param>
    public static async Task<WrapSetup> DetectWrapAsync(
        IEngine engine, Project project, string? extractedFolder, CancellationToken cancellationToken)
    {
        WrapSettings? wrap;
        try
        {
            wrap = await engine.SuggestWrapAsync(project.Config.GameDirectory, project.Root, extractedFolder, cancellationToken);
        }
        catch (VntException ex)
        {
            return new WrapSetup(null, ex.Message);
        }

        if (wrap is not null)
        {
            await project.UpdateAsync(c => c with { Wrap = wrap }, cancellationToken);
        }

        return new WrapSetup(wrap, null);
    }

    /// <summary>Turns word wrap off, keeping the other wrap settings for when it's turned on again.</summary>
    public static async Task<WrapSettings> TurnWrapOffAsync(Project project, CancellationToken cancellationToken)
    {
        WrapSettings off = (project.Config.Wrap ?? new WrapSettings()) with { Mode = WrapMode.Off };
        await project.UpdateAsync(c => c with { Wrap = off }, cancellationToken);
        return off;
    }

    /// <summary>The message window's text width, as measured in the game (<c>vnt config wrap-width</c>).</summary>
    public static async Task<WrapSettings> SetWrapWidthAsync(Project project, double width, CancellationToken cancellationToken)
    {
        // A width set by hand was measured in the game, so the prompt's length budget can rely on it.
        WrapSettings updated = WrapOn(project) with { Width = width, Calibrated = true };
        await project.UpdateAsync(c => c with { Wrap = updated }, cancellationToken);
        return updated;
    }

    /// <summary>The smallest size, in percent, for lines too long for the window (<c>vnt config wrap-min-scale</c>).</summary>
    public static async Task<WrapSettings> SetWrapMinScaleAsync(Project project, int scale, CancellationToken cancellationToken)
    {
        WrapSettings updated = WrapOn(project) with { MinScale = scale };
        await project.UpdateAsync(c => c with { Wrap = updated }, cancellationToken);
        return updated;
    }

    public static bool TryParseWrapWidth(string text, out double width, [NotNullWhen(false)] out string? error)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out width) && width > 0)
        {
            error = null;
            return true;
        }

        error = $"The width must be a positive number, not '{text}'.";
        return false;
    }

    public static bool TryParseWrapMinScale(string text, out int scale, [NotNullWhen(false)] out string? error)
    {
        if (int.TryParse(text.TrimEnd('%'), NumberStyles.Integer, CultureInfo.InvariantCulture, out scale)
            && scale >= TextFitter.SmallestScale && scale <= 100)
        {
            error = null;
            return true;
        }

        error = $"The smallest size must be a percentage from {TextFitter.SmallestScale} to 100 (100 never shrinks), not '{text}'.";
        return false;
    }

    private static WrapSettings WrapOn(Project project) =>
        project.Config.Wrap is { Mode: not WrapMode.Off } wrap
            ? wrap
            : throw new VntException(
                "Word wrap is off.", new VntFix(VntFixAction.DetectWrap, "Turn it on first with 'vnt config wrap auto'."));
}
