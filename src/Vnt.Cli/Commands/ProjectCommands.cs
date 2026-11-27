using Vnt.Cli.Parsing;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Projects;
using Vnt.Core.Text;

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
            if (existing.Config.Wrap is null && services.Engines.Find(existing.Config.Engine) is { } existingEngine)
            {
                await SetUpWrapAsync(existingEngine, existing, context, ct);
            }

            return ExitCodes.Success;
        }

        IEngine engine = services.Engines.Detect(gameDirectory) ?? throw new VntException(
            $"No supported game engine found in {gameDirectory}. Supported engines: {services.Engines.DisplayNames}.");

        string folderName = ProjectNames.FromUserInput(Path.GetFileName(gameDirectory));
        string name = invocation.Option("name") is { } given
            ? ProjectNames.FromUserInput(given)
            : services.Input.IsInteractive
                ? await AskProjectNameAsync(services, workspace, folderName, context, ct)
                : folderName;
        if (await workspace.FindProjectAsync(name, ct) is not null)
        {
            throw new VntException($"A project named '{name}' already exists. Choose another name with --name <name>.");
        }

        Project project = await workspace.CreateProjectAsync(name, engine.Id, gameDirectory, ct);
        await workspace.SetActiveProjectAsync(project.Name, ct);
        context.Out.WriteLine($"Created project '{project.Name}' ({engine.DisplayName}) in {project.Root}");
        if (engine.CheckGameFolder(gameDirectory) is { } problem)
        {
            context.Error.WriteLine($"warning: {problem}");
        }

        await SetUpWrapAsync(engine, project, context, ct);
        context.Out.WriteLine("It's now the active project. Next: vnt unpack");
        return ExitCodes.Success;
    }

    /// <summary>
    /// Asks for the new project's name; Enter keeps the game folder's name. A name already in use is asked for
    /// again. Characters a folder name can't have are replaced, and the user is told.
    /// </summary>
    private static async Task<string> AskProjectNameAsync(
        CommandServices services, Workspace workspace, string folderName, CommandContext context, CancellationToken ct)
    {
        while (true)
        {
            context.Out.Write($"Project name [{folderName}]: ");
            string? answer = services.Input.ReadLine()?.Trim();
            if (answer is null)
            {
                return folderName; // No more input: keep the folder's name.
            }

            string name = answer.Length == 0 ? folderName : ProjectNames.FromUserInput(answer);
            if (answer.Length > 0 && name != answer)
            {
                context.Out.WriteLine($"Using '{name}': a folder name can't contain some of those characters.");
            }

            if (await workspace.FindProjectAsync(name, ct) is null)
            {
                return name;
            }

            context.Out.WriteLine($"A project named '{name}' already exists. Choose another name.");
        }
    }

    /// <summary>Saves word-wrap settings detected from the game, or says how to set them up by hand.</summary>
    /// <param name="extractedFolder">Files extracted by another tool, for games whose archives can't be read.</param>
    internal static async Task SetUpWrapAsync(
        IEngine engine, Project project, CommandContext context, CancellationToken ct, string? extractedFolder = null)
    {
        WrapSettings? wrap;
        try
        {
            wrap = await engine.SuggestWrapAsync(project.Config.GameDirectory, project.Root, extractedFolder, ct);
        }
        catch (VntException ex)
        {
            context.Error.WriteLine($"warning: couldn't detect word-wrap settings: {ex.Message}");
            wrap = null;
        }

        if (wrap is null)
        {
            context.Out.WriteLine("Word wrap: not detected. Set it up in the \"wrap\" section of project.json.");
            return;
        }

        await project.UpdateAsync(c => c with { Wrap = wrap }, ct);
        context.Out.WriteLine($"Word wrap: {wrap.Describe()} (detected from the game; check it with 'vnt repack --wrap-test').");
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
            int nameWidth = Math.Max("NAME".Length, projects.Max(p => p.Name.Length));
            int engineWidth = Math.Max("ENGINE".Length, projects.Max(p => EngineName(services, p).Length));
            context.Out.WriteLine($"  {"NAME".PadRight(nameWidth)}  {"ENGINE".PadRight(engineWidth)}  GAME FOLDER");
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
        switch (setting)
        {
            case "model":
                return await TranslationCommands.ConfigModelAsync(services, invocation, context, ct);
            case "api-key":
                return await TranslationCommands.ConfigApiKeyAsync(services, invocation, context, ct);
            case not ("game" or "workspace" or "wrap" or "wrap-width" or "wrap-min-scale"):
                context.Error.WriteLine(
                    $"error: Unknown setting '{invocation.Argument("setting")}'. Use 'game', 'workspace', 'wrap', 'wrap-width', " +
                    "'wrap-min-scale', 'model' or 'api-key'.");
                context.Error.WriteLine("Run 'vnt help config' for usage.");
                return ExitCodes.Usage;
        }

        IReadOnlyList<string> values = invocation.RepeatedArguments;
        string? problem = invocation.HasOption("remove") ? "--remove only goes with 'vnt config api-key <provider>'."
            : values.Count == 0 ? $"Missing <value> for '{setting}'."
            : values.Count > 1 ? $"Unexpected argument '{values[1]}'."
            : null;
        if (problem is not null)
        {
            context.Error.WriteLine($"error: {problem}");
            context.Error.WriteLine("Run 'vnt help config' for usage.");
            return ExitCodes.Usage;
        }

        string rawValue = values[0];
        string value = setting is "game" or "workspace"
            ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawValue))
            : rawValue;
        Workspace workspace = await Workspace.LoadAsync(services.Paths, ct);

        switch (setting)
        {
            case "wrap":
            {
                Project project = await workspace.ResolveProjectAsync(invocation.Option("project"), ct);
                switch (value.ToLowerInvariant())
                {
                    case "auto":
                        IEngine engine = services.Engines.Get(project.Config.Engine);
                        await SetUpWrapAsync(engine, project, context, ct);
                        return ExitCodes.Success;
                    case "off":
                        await project.UpdateAsync(c => c with { Wrap = (c.Wrap ?? new WrapSettings()) with { Mode = WrapMode.Off } }, ct);
                        context.Out.WriteLine("Word wrap: off");
                        return ExitCodes.Success;
                    default:
                        context.Error.WriteLine($"error: Use 'vnt config wrap auto' or 'vnt config wrap off', not '{value}'.");
                        return ExitCodes.Usage;
                }
            }

            case "wrap-width":
            {
                Project project = await workspace.ResolveProjectAsync(invocation.Option("project"), ct);
                if (!double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double width)
                    || width <= 0)
                {
                    context.Error.WriteLine($"error: The width must be a positive number, not '{value}'.");
                    return ExitCodes.Usage;
                }

                if (project.Config.Wrap is not { Mode: not WrapMode.Off } wrap)
                {
                    throw new VntException("Word wrap is off. Turn it on first with 'vnt config wrap auto'.");
                }

                // A width set by hand was measured in the game, so the prompt's length budget can rely on it.
                WrapSettings updated = wrap with { Width = width, Calibrated = true };
                await project.UpdateAsync(c => c with { Wrap = updated }, ct);
                context.Out.WriteLine($"Word wrap: {updated.Describe()}");
                return ExitCodes.Success;
            }

            case "wrap-min-scale":
            {
                Project project = await workspace.ResolveProjectAsync(invocation.Option("project"), ct);
                if (!int.TryParse(value.TrimEnd('%'), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int scale)
                    || scale < TextFitter.SmallestScale || scale > 100)
                {
                    context.Error.WriteLine(
                        $"error: The smallest size must be a percentage from {TextFitter.SmallestScale} to 100 (100 never shrinks), not '{value}'.");
                    return ExitCodes.Usage;
                }

                if (project.Config.Wrap is not { Mode: not WrapMode.Off } wrap)
                {
                    throw new VntException("Word wrap is off. Turn it on first with 'vnt config wrap auto'.");
                }

                WrapSettings updated = wrap with { MinScale = scale };
                await project.UpdateAsync(c => c with { Wrap = updated }, ct);
                context.Out.WriteLine($"Word wrap: {updated.Describe()}");
                return ExitCodes.Success;
            }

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
                throw new System.Diagnostics.UnreachableException(); // Unknown settings were turned away above.
        }
    }

    private static string EngineName(CommandServices services, Project project) =>
        services.Engines.Find(project.Config.Engine)?.DisplayName ?? project.Config.Engine;
}
