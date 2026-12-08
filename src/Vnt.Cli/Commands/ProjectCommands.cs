using Vnt.Cli.Parsing;
using Vnt.Core;
using Vnt.Core.Projects;
using Vnt.Core.Text;
using Vnt.Workflows;
using Vnt.Workflows.Projects;

namespace Vnt.Cli.Commands;

/// <summary>init, projects, use, delete, open, app, config.</summary>
internal static class ProjectCommands
{
    public static async Task<int> InitAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        VntServices workflows = services.Workflows;
        InitPlan plan = await InitWorkflow.PlanAsync(workflows, invocation.Argument("game_dir"), ct);
        if (plan.Existing is { } existing)
        {
            InitResult reused = await InitWorkflow.RunAsync(workflows, plan, null, ct);
            context.Out.WriteLine($"Project '{existing.Name}' already exists for this game. It's now the active project.");
            WriteWrapSetup(context, reused.Wrap);
            return ExitCodes.Success;
        }

        string? name = invocation.Option("name") ?? (services.Input.IsInteractive
            ? await AskProjectNameAsync(services, plan.SuggestedName, context, ct)
            : null);
        InitResult result = await InitWorkflow.RunAsync(workflows, plan, name, ct);
        context.Out.WriteLine($"Created project '{result.Project.Name}' ({result.Engine!.DisplayName}) in {result.Project.Root}");
        if (result.FolderWarning is { } problem)
        {
            context.Error.WriteLine($"warning: {problem}");
        }

        WriteWrapSetup(context, result.Wrap);
        context.Out.WriteLine("It's now the active project. Next: vnt unpack");
        return ExitCodes.Success;
    }

    /// <summary>
    /// Asks for the new project's name; Enter keeps the game folder's name. A name already in use is asked for
    /// again. Characters a folder name can't have are replaced, and the user is told.
    /// </summary>
    private static async Task<string> AskProjectNameAsync(
        CommandServices services, string folderName, CommandContext context, CancellationToken ct)
    {
        while (true)
        {
            context.Out.Write($"Project name [{folderName}]: ");
            string? answer = services.Input.ReadLine()?.Trim();
            if (answer is null)
            {
                return folderName; // No more input: keep the folder's name.
            }

            ProjectNameCheck check = await InitWorkflow.CheckNameAsync(services.Workflows, answer.Length == 0 ? folderName : answer, ct);
            if (answer.Length > 0 && check.Changed)
            {
                context.Out.WriteLine($"Using '{check.Name}': a folder name can't contain some of those characters.");
            }

            if (!check.Taken)
            {
                return check.Name;
            }

            context.Out.WriteLine($"A project named '{check.Name}' already exists. Choose another name.");
        }
    }

    /// <summary>Says which word-wrap settings were detected from the game, or how to set them up by hand.</summary>
    internal static void WriteWrapSetup(CommandContext context, WrapSetup? setup)
    {
        if (setup is null)
        {
            return;
        }

        if (setup.Problem is { } problem)
        {
            context.Error.WriteLine($"warning: couldn't detect word-wrap settings: {problem}");
        }

        context.Out.WriteLine(setup.Settings is { } wrap
            ? $"Word wrap: {wrap.Describe()} (detected from the game; check it with 'vnt repack --wrap-test')."
            : "Word wrap: not detected. Set it up in the \"wrap\" section of project.json.");
    }

    public static async Task<int> ListAsync(CommandServices services, CommandContext context, CancellationToken ct)
    {
        ProjectList list = await ProjectWorkflow.ListAsync(services.Workflows, ct);
        IReadOnlyList<ProjectSummary> projects = list.Projects;
        if (projects.Count == 0)
        {
            context.Out.WriteLine("No projects yet. Create one with: vnt init <game_dir>");
        }
        else
        {
            int nameWidth = Math.Max("NAME".Length, projects.Max(p => p.Project.Name.Length));
            int engineWidth = Math.Max("ENGINE".Length, projects.Max(p => p.EngineName.Length));
            context.Out.WriteLine($"  {"NAME".PadRight(nameWidth)}  {"ENGINE".PadRight(engineWidth)}  GAME FOLDER");
            foreach (ProjectSummary summary in projects)
            {
                context.Out.WriteLine(
                    $"{(summary.IsActive ? '*' : ' ')} {summary.Project.Name.PadRight(nameWidth)}  " +
                    $"{summary.EngineName.PadRight(engineWidth)}  {summary.Project.Config.GameDirectory}");
            }
        }

        context.Out.WriteLine();
        context.Out.WriteLine($"Projects folder: {list.ProjectsDirectory}");
        return ExitCodes.Success;
    }

    public static async Task<int> UseAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await ProjectWorkflow.UseAsync(services.Workflows, invocation.Argument("name"), ct);
        context.Out.WriteLine($"Active project: {project.Name}");
        return ExitCodes.Success;
    }

    /// <summary>
    /// Deletes the active project, or the one named with <c>--project</c>: says what will happen and asks, then
    /// uninstalls its patch and moves its folder to the Recycle Bin.
    /// </summary>
    public static async Task<int> DeleteAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        VntServices workflows = services.Workflows;
        Project project = await PipelineCommands.OpenProjectAsync(services, invocation, context, ct);
        DeletePlan plan = await ProjectWorkflow.PlanDeleteAsync(workflows, project.Name, ct);
        WriteDeletePlan(context, plan);

        if (!invocation.HasOption("yes"))
        {
            if (!services.Input.IsInteractive)
            {
                throw new VntException("Nothing was deleted: there's no terminal to answer in. Add --yes to delete without asking.");
            }

            context.Out.Write($"Delete '{project.Name}'? [y/N]: ");
            if (services.Input.ReadLine()?.Trim().ToLowerInvariant() is not ("y" or "yes"))
            {
                context.Out.WriteLine("Nothing was deleted.");
                return ExitCodes.Success;
            }
        }

        DeleteResult result = await ProjectWorkflow.DeleteAsync(workflows, project.Name, ct);
        if (result.Uninstalled is { } uninstalled)
        {
            PipelineCommands.WriteUninstall(context, uninstalled);
        }

        if (!result.Deleted)
        {
            context.Out.WriteLine($"Kept '{result.Name}': its folder couldn't go to the Recycle Bin.");
            if (result.Uninstalled is not null)
            {
                string install = plan.IsActive ? "vnt install" : $"vnt install --project \"{result.Name}\"";
                context.Out.WriteLine($"Its patch was uninstalled. Run '{install}' to put it back.");
            }

            return ExitCodes.Success;
        }

        context.Out.WriteLine($"Deleted '{result.Name}'. Its folder is in the Recycle Bin, if you want it back.");
        if (result.WasActive)
        {
            context.Out.WriteLine("No project is active now. Choose one with 'vnt use <name>', or create one with 'vnt init <game_dir>'.");
        }

        return ExitCodes.Success;
    }

    /// <summary>What deleting will do: where the folder goes, the patch, the game, and the active project.</summary>
    private static void WriteDeletePlan(CommandContext context, DeletePlan plan)
    {
        context.Out.WriteLine(plan.Progress is { } progress
            ? $"Its folder goes to the Recycle Bin, with its translations ({progress.Translated:N0} of {progress.Lines:N0} lines translated):"
            : "Its folder goes to the Recycle Bin:");
        context.Out.WriteLine($"  {plan.Project.Root}");
        if (plan.PatchInstalled)
        {
            if (plan.GameFolderFound)
            {
                context.Out.WriteLine("Its patch is uninstalled first, and the game files it replaced are put back.");
            }
            else
            {
                context.Error.WriteLine(
                    "warning: Its patch is still installed, but the game folder wasn't found, so the patch can't be uninstalled " +
                    $"first: {plan.Project.Config.GameDirectory}");
            }
        }

        context.Out.WriteLine("The game itself isn't deleted.");
        if (plan.IsActive)
        {
            context.Out.WriteLine("It's the active project, so no project will be active.");
        }
    }

    public static async Task<int> OpenAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await ProjectWorkflow.OpenAsync(services.Workflows, invocation.Option("project"), ct);
        services.Shell.OpenFolder(project.Root);
        context.Out.WriteLine($"Opened {project.Root}");
        return ExitCodes.Success;
    }

    /// <summary>
    /// Starts the desktop app from the release's <c>bin\</c> folder, on the project's overview: the one named with
    /// <c>--project</c>, or the active one. Without either, it opens on the projects.
    /// </summary>
    public static async Task<int> AppAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        string toolDirectory = Path.TrimEndingDirectorySeparator(services.Paths.ToolDirectory);
        string app = ToolFolder.AppPath(toolDirectory);
        if (!File.Exists(app))
        {
            throw new VntException(
                $"The desktop app isn't beside vnt.exe: there's no {app}. It comes in the release zip, in the "
                + $"{ToolFolder.AppFolderName} folder: unzip all of it into {toolDirectory}.");
        }

        string? name = invocation.Option("project");
        Project? project = name is not null
            ? await ProjectWorkflow.OpenAsync(services.Workflows, name, ct)
            : (await ProjectWorkflow.ListAsync(services.Workflows, ct)).Projects.FirstOrDefault(p => p.IsActive)?.Project;

        var arguments = new List<string> { "--tool-dir", toolDirectory };
        if (project is not null)
        {
            arguments.AddRange(["--page", "overview", "--project", project.Name]);
        }

        services.Shell.StartApp(app, arguments);
        context.Out.WriteLine(project is null ? "Opened the desktop app." : $"Opened the desktop app on '{project.Name}'.");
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

        string value = values[0];
        VntServices workflows = services.Workflows;
        if (setting == "workspace")
        {
            ProjectsFolderChange change = await SettingsWorkflow.SetProjectsFolderAsync(workflows, value, ct);
            context.Out.WriteLine($"Projects are now stored in {change.Folder}");
            if (change.LeftBehind > 0)
            {
                context.Out.WriteLine(
                    $"The {(change.LeftBehind == 1 ? "project" : $"{change.LeftBehind} projects")} in {change.Previous} weren't moved. " +
                    "Move their folders here to keep using them.");
            }

            return ExitCodes.Success;
        }

        Project project = await ProjectWorkflow.OpenAsync(workflows, invocation.Option("project"), ct);
        switch (setting)
        {
            case "wrap":
                switch (value.ToLowerInvariant())
                {
                    case "auto":
                        WriteWrapSetup(context, await SettingsWorkflow.DetectWrapAsync(workflows, project, ct));
                        return ExitCodes.Success;
                    case "off":
                        await SettingsWorkflow.TurnWrapOffAsync(project, ct);
                        context.Out.WriteLine("Word wrap: off");
                        return ExitCodes.Success;
                    default:
                        context.Error.WriteLine($"error: Use 'vnt config wrap auto' or 'vnt config wrap off', not '{value}'.");
                        return ExitCodes.Usage;
                }

            case "wrap-width":
            {
                if (!SettingsWorkflow.TryParseWrapWidth(value, out double width, out string? error))
                {
                    context.Error.WriteLine($"error: {error}");
                    return ExitCodes.Usage;
                }

                WrapSettings updated = await SettingsWorkflow.SetWrapWidthAsync(project, width, ct);
                context.Out.WriteLine($"Word wrap: {updated.Describe()}");
                return ExitCodes.Success;
            }

            case "wrap-min-scale":
            {
                if (!SettingsWorkflow.TryParseWrapMinScale(value, out int scale, out string? error))
                {
                    context.Error.WriteLine($"error: {error}");
                    return ExitCodes.Usage;
                }

                WrapSettings updated = await SettingsWorkflow.SetWrapMinScaleAsync(project, scale, ct);
                context.Out.WriteLine($"Word wrap: {updated.Describe()}");
                return ExitCodes.Success;
            }

            case "game":
            {
                if (await SettingsWorkflow.SetGameFolderAsync(workflows, project, value, ct) is { } warning)
                {
                    context.Error.WriteLine($"warning: {warning}");
                }

                context.Out.WriteLine($"Game folder for '{project.Name}' set to {project.Config.GameDirectory}");
                return ExitCodes.Success;
            }

            default:
                throw new System.Diagnostics.UnreachableException(); // Unknown settings were turned away above.
        }
    }
}
