using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Projects;

namespace Vnt.Workflows.Projects;

/// <summary>A project as the projects list shows it.</summary>
/// <param name="EngineName">The engine's display name, or its ID when vnt no longer has that engine.</param>
public sealed record ProjectSummary(Project Project, string EngineName, bool IsActive);

/// <summary>Every project, and where they're stored.</summary>
public sealed record ProjectList(IReadOnlyList<ProjectSummary> Projects, string ProjectsDirectory);

/// <summary>Listing projects, opening one and making one active (<c>vnt projects</c>, <c>vnt use</c>, <c>--project</c>).</summary>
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
        Workspace workspace = await Workspace.LoadAsync(services.Paths, cancellationToken);
        Project project = await workspace.FindProjectAsync(name, cancellationToken)
            ?? throw new VntException(
                $"No project named '{name}'.", new VntFix(VntFixAction.ChooseProject, "Run 'vnt projects' to see your projects."));

        await workspace.SetActiveProjectAsync(project.Name, cancellationToken);
        return project;
    }

    public static string EngineName(VntServices services, Project project) =>
        services.Engines.Find(project.Config.Engine)?.DisplayName ?? project.Config.Engine;

    /// <summary>The project's engine; an error when vnt doesn't have it.</summary>
    public static IEngine Engine(VntServices services, Project project) => services.Engines.Get(project.Config.Engine);
}
