using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;

namespace Vnt.Workflows.Projects;

/// <summary>A project as the projects list shows it.</summary>
/// <param name="EngineName">The engine's display name, or its ID when vnt no longer has that engine.</param>
public sealed record ProjectSummary(Project Project, string EngineName, bool IsActive);

/// <summary>Every project, and where they're stored.</summary>
public sealed record ProjectList(IReadOnlyList<ProjectSummary> Projects, string ProjectsDirectory);

/// <summary>What deleting a project would do, for the question asked first.</summary>
/// <param name="PatchInstalled">Its patch is in the game folder: deleting uninstalls it first.</param>
/// <param name="GameFolderFound">Without the game folder, an installed patch can't be uninstalled.</param>
/// <param name="Progress">Translated lines out of all of them; null before anything is unpacked.</param>
public sealed record DeletePlan(Project Project, bool IsActive, bool PatchInstalled, bool GameFolderFound, ProjectProgress? Progress);

/// <param name="Deleted">False when Windows couldn't recycle the folder and the user chose to keep it.</param>
/// <param name="Uninstalled">What uninstalling the patch did first; null when none was installed.</param>
public sealed record DeleteResult(string Name, string Folder, bool Deleted, bool WasActive, UninstallResult? Uninstalled);

/// <summary>
/// Listing projects, opening one, making one active and deleting one (<c>vnt projects</c>, <c>vnt use</c>,
/// <c>--project</c>, <c>vnt delete</c> and the app's Delete).
/// </summary>
public static class ProjectWorkflow
{
    public static async Task<ProjectList> ListAsync(VntServices services, CancellationToken cancellationToken)
    {
        Workspace workspace = await Workspace.LoadAsync(services.Paths, cancellationToken);
        IReadOnlyList<Project> projects = await workspace.LoadProjectsAsync(cancellationToken);
        List<ProjectSummary> summaries = projects
            .Select(p => new ProjectSummary(
                p,
                EngineName(services, p),
                string.Equals(p.Name, workspace.ActiveProjectName, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        return new ProjectList(summaries, workspace.ProjectsDirectory);
    }

    /// <summary>The named project, or the active one when no name is given.</summary>
    public static async Task<Project> OpenAsync(VntServices services, string? name, CancellationToken cancellationToken)
    {
        Workspace workspace = await Workspace.LoadAsync(services.Paths, cancellationToken);
        return await workspace.ResolveProjectAsync(name, cancellationToken);
    }

    /// <summary>Makes the named project the active one.</summary>
    public static async Task<Project> UseAsync(VntServices services, string name, CancellationToken cancellationToken)
    {
        (Workspace workspace, Project project) = await FindAsync(services, name, cancellationToken);
        await workspace.SetActiveProjectAsync(project.Name, cancellationToken);
        return project;
    }

    public static async Task<DeletePlan> PlanDeleteAsync(VntServices services, string name, CancellationToken cancellationToken)
    {
        (Workspace workspace, Project project) = await FindAsync(services, name, cancellationToken);
        return new DeletePlan(
            project,
            IsActive(workspace, project),
            project.Config.Installed is not null,
            Directory.Exists(project.Config.GameDirectory),
            await OverviewWorkflow.ProgressAsync(project, cancellationToken));
    }

    /// <summary>
    /// Moves the project's folder to the Recycle Bin. An installed patch is uninstalled first, while the project still
    /// holds the game files it replaced; nothing else in the game folder is touched.
    /// </summary>
    public static async Task<DeleteResult> DeleteAsync(VntServices services, string name, CancellationToken cancellationToken)
    {
        (Workspace workspace, Project project) = await FindAsync(services, name, cancellationToken);
        string folder = project.Root;
        string gameDirectory = project.Config.GameDirectory;
        if (IsSameOrInside(gameDirectory, folder))
        {
            throw new VntException(
                $"The game folder {gameDirectory} is inside the project's folder, so the project wasn't deleted. "
                + "Move the game somewhere else first.");
        }

        UninstallResult? uninstalled = null;
        if (project.Config.Installed is not null && Directory.Exists(gameDirectory))
        {
            uninstalled = await Installer.UninstallAsync(project, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!services.MoveToRecycleBin(folder))
        {
            return new DeleteResult(project.Name, folder, Deleted: false, WasActive: false, uninstalled);
        }

        bool wasActive = IsActive(workspace, project);
        if (wasActive)
        {
            await workspace.SetActiveProjectAsync(null, cancellationToken);
        }

        return new DeleteResult(project.Name, folder, Deleted: true, wasActive, uninstalled);
    }

    public static string EngineName(VntServices services, Project project) =>
        services.Engines.Find(project.Config.Engine)?.DisplayName ?? project.Config.Engine;

    /// <summary>The project's engine; an error when vnt doesn't have it.</summary>
    public static IEngine Engine(VntServices services, Project project) => services.Engines.Get(project.Config.Engine);

    private static async Task<(Workspace Workspace, Project Project)> FindAsync(
        VntServices services, string name, CancellationToken cancellationToken)
    {
        Workspace workspace = await Workspace.LoadAsync(services.Paths, cancellationToken);
        Project project = await workspace.FindProjectAsync(name, cancellationToken)
            ?? throw new VntException(
                $"No project named '{name}'.", new VntFix(VntFixAction.ChooseProject, "Run 'vnt projects' to see your projects."));
        return (workspace, project);
    }

    private static bool IsActive(Workspace workspace, Project project) =>
        string.Equals(project.Name, workspace.ActiveProjectName, StringComparison.OrdinalIgnoreCase);

    private static bool IsSameOrInside(string path, string folder)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        return string.Equals(full, parent, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
