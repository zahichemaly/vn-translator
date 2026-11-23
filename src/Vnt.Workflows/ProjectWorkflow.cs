using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;

namespace Vnt.Workflows;

public static class ProjectWorkflow
{
    public static async Task<(Project Project, bool Existing)> InitializeAsync(Workspace workspace,
        EngineRegistry engines, string gameDirectory, string? name, Action<string> log, CancellationToken ct)
    {
        gameDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameDirectory));
        if (!Directory.Exists(gameDirectory)) throw new VntException($"Folder not found: {gameDirectory}");
        using var workspaceLease = OperationLock.Acquire(workspace.ProjectsDirectory, ".vnt-create.lock");
        if (await workspace.FindProjectForGameAsync(gameDirectory, ct) is { } existing)
        {
            using var lease = OperationLock.Acquire(existing.Root);
            if (existing.Config.Wrap is null)
                await DetectWrapAsync(engines.Get(existing.Config.Engine), existing, log, ct);
            await workspace.SetActiveProjectAsync(existing.Name, ct);
            return (existing, true);
        }
        var engine = engines.Detect(gameDirectory) ?? throw new VntException(
            $"No supported game engine found in {gameDirectory}. Supported engines: {engines.DisplayNames}.");
        name = ProjectNames.FromUserInput(string.IsNullOrWhiteSpace(name) ? Path.GetFileName(gameDirectory) : name);
        if (await workspace.FindProjectAsync(name, ct) is not null)
            throw new VntException($"A project named '{name}' already exists. Choose another name.");
        string root = Path.Combine(workspace.ProjectsDirectory, name);
        using var projectLease = OperationLock.Acquire(root);
        var project = await workspace.CreateProjectAsync(name, engine.Id, gameDirectory, ct);
        await workspace.SetActiveProjectAsync(project.Name, ct);
        await DetectWrapAsync(engine, project, log, ct);
        return (project, false);
    }

    public static async Task DetectWrapAsync(IEngine engine, Project project, Action<string> log,
        CancellationToken ct, string? extractedFolder = null)
    {
        WrapSettings? wrap;
        try { wrap = await engine.SuggestWrapAsync(project.Config.GameDirectory, project.Root, extractedFolder, ct); }
        catch (VntException ex) { log($"warning: couldn't detect word-wrap settings: {ex.Message}"); return; }
        if (wrap is null) { log("Word wrap: not detected. Set it up in the wrap section of project.json."); return; }
        await project.UpdateAsync(c => c with { Wrap = wrap }, ct);
        log($"Word wrap: {wrap.Describe()} (detected from the game; check with a calibration patch).");
    }
}
