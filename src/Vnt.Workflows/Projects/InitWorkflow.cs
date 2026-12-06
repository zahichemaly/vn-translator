using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Projects;

namespace Vnt.Workflows.Projects;

/// <summary>What creating a project for a game folder would do, before anything is created.</summary>
/// <param name="GameDirectory">The game folder, as vnt stores it.</param>
/// <param name="Existing">The project this game already has; creating then makes it active instead.</param>
/// <param name="Engine">The game's engine: recognized, or the existing project's. Null only when vnt no longer has
/// the existing project's engine.</param>
/// <param name="SuggestedName">A name from the game folder's name, or the existing project's name.</param>
public sealed record InitPlan(string GameDirectory, Project? Existing, IEngine? Engine, string SuggestedName)
{
    /// <summary>A new project's game archives, by file name, in the order the game loads them.</summary>
    public IReadOnlyList<string> Archives { get; init; } = [];

    /// <summary>The engine's warning about a new project's game folder, such as a game that reads another folder.</summary>
    public string? FolderWarning { get; init; }
}

/// <summary>A project name typed by the user, cleaned to one a folder can have.</summary>
/// <param name="Changed">Characters a folder name can't have were replaced.</param>
/// <param name="Taken">Another project already has the name.</param>
public sealed record ProjectNameCheck(string Name, bool Changed, bool Taken);

/// <summary>The project created, or the existing one made active.</summary>
/// <param name="AlreadyExisted">The game already had a project, which is now the active one.</param>
/// <param name="FolderWarning">The engine's warning about the game folder, such as a game that reads another folder.</param>
/// <param name="Wrap">The word-wrap settings detected from the game; null when an existing project already had them.</param>
public sealed record InitResult(Project Project, IEngine? Engine, bool AlreadyExisted, string? FolderWarning, WrapSetup? Wrap);

/// <summary>
/// <c>vnt init</c>: recognize the game's engine, choose the project's name, create the project, make it active, and
/// detect word wrap. A game that already has a project gets that project back.
/// </summary>
public static class InitWorkflow
{
    /// <summary>Finds the game's existing project or its engine. An error when the folder is missing or not a game vnt supports.</summary>
    public static async Task<InitPlan> PlanAsync(VntServices services, string gameDirectory, CancellationToken cancellationToken)
    {
        string folder = SettingsWorkflow.FullPath(gameDirectory);
        if (!Directory.Exists(folder))
        {
            throw new VntException($"Folder not found: {folder}");
        }

        Workspace workspace = await Workspace.LoadAsync(services.Paths, cancellationToken);
        if (await workspace.FindProjectForGameAsync(folder, cancellationToken) is { } existing)
        {
            return new InitPlan(folder, existing, services.Engines.Find(existing.Config.Engine), existing.Name);
        }

        IEngine engine = services.Engines.Detect(folder) ?? throw new VntException(
            $"No supported game engine found in {folder}. Supported engines: {services.Engines.DisplayNames}.");
        return new InitPlan(folder, null, engine, ProjectNames.FromUserInput(Path.GetFileName(folder)))
        {
            Archives = engine.FindArchives(folder, null).Select(path => Path.GetFileName(path)).ToList(),
            FolderWarning = engine.CheckGameFolder(folder),
        };
    }

    /// <summary>Cleans a typed name and checks that no other project has it.</summary>
    public static async Task<ProjectNameCheck> CheckNameAsync(VntServices services, string typed, CancellationToken cancellationToken)
    {
        string name = ProjectNames.FromUserInput(typed);
        Workspace workspace = await Workspace.LoadAsync(services.Paths, cancellationToken);
        bool taken = await workspace.FindProjectAsync(name, cancellationToken) is not null;
        return new ProjectNameCheck(name, name != typed, taken);
    }

    /// <summary>
    /// Creates the project and makes it active, or makes the existing one active. Detects word wrap for a new project,
    /// and for an existing one that has none yet.
    /// </summary>
    /// <param name="name">The project's name; null for the suggested one. Ignored for an existing project.</param>
    public static async Task<InitResult> RunAsync(
        VntServices services, InitPlan plan, string? name, CancellationToken cancellationToken)
    {
        Workspace workspace = await Workspace.LoadAsync(services.Paths, cancellationToken);
        if (plan.Existing is { } existing)
        {
            await workspace.SetActiveProjectAsync(existing.Name, cancellationToken);
            WrapSetup? wrap = existing.Config.Wrap is null && plan.Engine is { } existingEngine
                ? await SettingsWorkflow.DetectWrapAsync(existingEngine, existing, null, cancellationToken)
                : null;
            return new InitResult(existing, plan.Engine, true, null, wrap);
        }

        IEngine engine = plan.Engine ?? throw new ArgumentException("A plan for a new project names its engine.", nameof(plan));
        string chosen = name is null ? plan.SuggestedName : ProjectNames.FromUserInput(name);
        if (await workspace.FindProjectAsync(chosen, cancellationToken) is not null)
        {
            throw new VntException($"A project named '{chosen}' already exists. Choose another name with --name <name>.");
        }

        Project project = await workspace.CreateProjectAsync(chosen, engine.Id, plan.GameDirectory, cancellationToken);
        await workspace.SetActiveProjectAsync(project.Name, cancellationToken);
        string? warning = engine.CheckGameFolder(plan.GameDirectory);
        WrapSetup setup = await SettingsWorkflow.DetectWrapAsync(engine, project, null, cancellationToken);
        return new InitResult(project, engine, false, warning, setup);
    }
}
