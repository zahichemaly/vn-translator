using Vnt.Cli.Parsing;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Projects;

namespace Vnt.Cli.Commands;

/// <summary>init, projects, use, open, config.</summary>
internal static class ProjectCommands
{
    public static async Task<int> InitAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        string gameDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(invocation.Argument("game_dir")));
        if (!Directory.Exists(gameDirectory))
        {
            throw new VntException($"Folder not found: {gameDirectory}");
        }

        Workspace workspace = await Workspace.LoadAsync(services.Paths, ct);
        if (await workspace.FindProjectForGameAsync(gameDirectory, ct) is { } existing)
        {
            await workspace.SetActiveProjectAsync(existing.Name, ct);
            context.Out.WriteLine($"Project '{existing.Name}' already exists for this game. It's now the active project.");
            return ExitCodes.Success;
        }

        IEngine engine = services.Engines.Detect(gameDirectory) ?? throw new VntException(
            $"No supported game engine found in {gameDirectory}. Supported engines: {services.Engines.DisplayNames}.");

        string name = ProjectNames.FromUserInput(invocation.Option("name") ?? Path.GetFileName(gameDirectory));
        if (await workspace.FindProjectAsync(name, ct) is not null)
        {
            throw new VntException($"A project named '{name}' already exists. Choose another name with --name <name>.");
        }

        Project project = await workspace.CreateProjectAsync(name, engine.Id, gameDirectory, ct);
        await workspace.SetActiveProjectAsync(project.Name, ct);
        context.Out.WriteLine($"Created project '{project.Name}' ({engine.DisplayName}) in {project.Root}");
        context.Out.WriteLine("It's now the active project. Next: vnt unpack");
        return ExitCodes.Success;
    }

    public static async Task<int> ListAsync(CommandServices services, CommandContext context, CancellationToken ct)
    {
        Workspace workspace = await Workspace.LoadAsync(services.Paths, ct);
        IReadOnlyList<Project> projects = await workspace.LoadProjectsAsync(ct);
        if (projects.Count == 0)
        {
            context.Out.WriteLine("No projects yet. Create one with: vnt init <game_dir>");
        }
        else
        {
            int nameWidth = projects.Max(p => p.Name.Length);
            int engineWidth = projects.Max(p => EngineName(services, p).Length);
            foreach (Project project in projects)
            {
                bool active = string.Equals(project.Name, workspace.ActiveProjectName, StringComparison.OrdinalIgnoreCase);
                context.Out.WriteLine(
                    $"{(active ? '*' : ' ')} {project.Name.PadRight(nameWidth)}  " +
                    $"{EngineName(services, project).PadRight(engineWidth)}  {project.Config.GameDirectory}");
            }
        }

        context.Out.WriteLine();
        context.Out.WriteLine($"Projects folder: {workspace.ProjectsDirectory}");
        return ExitCodes.Success;
    }

    public static async Task<int> UseAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Workspace workspace = await Workspace.LoadAsync(services.Paths, ct);
        string requested = invocation.Argument("name");
        Project project = await workspace.FindProjectAsync(requested, ct)
            ?? throw new VntException($"No project named '{requested}'. Run 'vnt projects' to see your projects.");

        await workspace.SetActiveProjectAsync(project.Name, ct);
        context.Out.WriteLine($"Active project: {project.Name}");
        return ExitCodes.Success;
    }

    public static async Task<int> OpenAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Workspace workspace = await Workspace.LoadAsync(services.Paths, ct);
        Project project = await workspace.ResolveProjectAsync(invocation.Option("project"), ct);
        services.Shell.OpenFolder(project.Root);
        context.Out.WriteLine($"Opened {project.Root}");
        return ExitCodes.Success;
    }

    public static async Task<int> ConfigAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        string setting = invocation.Argument("setting").ToLowerInvariant();
        string value = Path.TrimEndingDirectorySeparator(Path.GetFullPath(invocation.Argument("value")));
        Workspace workspace = await Workspace.LoadAsync(services.Paths, ct);

        switch (setting)
        {
            case "game":
            {
                Project project = await workspace.ResolveProjectAsync(invocation.Option("project"), ct);
                if (!Directory.Exists(value))
                {
                    throw new VntException($"Folder not found: {value}");
                }

                IEngine? engine = services.Engines.Find(project.Config.Engine);
                if (engine is not null && engine.Detect(value) == 0)
                {
                    context.Error.WriteLine($"warning: {value} doesn't look like a {engine.DisplayName} game.");
                }

                await project.UpdateAsync(c => c with { GameDirectory = value }, ct);
                context.Out.WriteLine($"Game folder for '{project.Name}' set to {value}");
                return ExitCodes.Success;
            }

            case "workspace":
            {
                string previous = workspace.ProjectsDirectory;
                int left = (await workspace.LoadProjectsAsync(ct)).Count;
                Directory.CreateDirectory(value);
                await workspace.SetProjectsDirectoryAsync(value, ct);
                context.Out.WriteLine($"Projects are now stored in {value}");
                if (left > 0 && !string.Equals(Path.GetFullPath(previous), value, StringComparison.OrdinalIgnoreCase))
                {
                    context.Out.WriteLine(
                        $"The {(left == 1 ? "project" : $"{left} projects")} in {previous} weren't moved. " +
                        "Move their folders here to keep using them.");
                }

                return ExitCodes.Success;
            }

            default:
                context.Error.WriteLine($"error: Unknown setting '{invocation.Argument("setting")}'. Use 'game' or 'workspace'.");
                context.Error.WriteLine("Run 'vnt help config' for usage.");
                return ExitCodes.Usage;
        }
    }

    private static string EngineName(CommandServices services, Project project) =>
        services.Engines.Find(project.Config.Engine)?.DisplayName ?? project.Config.Engine;
}
