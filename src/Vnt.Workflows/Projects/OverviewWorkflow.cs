using System.Globalization;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Translation.Context;
using Vnt.Workflows.Context;

namespace Vnt.Workflows.Projects;

/// <summary>The steps from a game to an installed patch, in order.</summary>
public enum ProjectStep
{
    CheckGame,
    Unpack,
    Export,
    ContextAndModel,
    Translate,
    Review,
    Build,
    Install,
}

/// <summary>Where a step stands.</summary>
public enum StepState
{
    /// <summary>The project folder shows it was done.</summary>
    Done,

    /// <summary>The first step not done yet: the one to take now.</summary>
    Next,

    /// <summary>Not done, and an earlier step comes first.</summary>
    Waiting,

    /// <summary>Something must be fixed first, such as a game folder that moved.</summary>
    Problem,
}

/// <summary>A step, where it stands, and a line about it, such as "12 scripts unpacked".</summary>
public sealed record StepStatus(ProjectStep Step, StepState State, string Summary);

/// <summary>Translated lines out of all of them.</summary>
public sealed record ProjectProgress(int Translated, int Lines);

/// <summary>The patch: its name, the files built, and what is installed.</summary>
/// <param name="PatchName">
/// The patch's file name, or what it will be, such as "patch2.xp3"; for a patch that replaces archives, their names.
/// Null when it can't be told yet.
/// </param>
/// <param name="Built">The built patch files in build/; null when the patch hasn't been built.</param>
/// <param name="BuiltAt">When the patch was built; null when it hasn't been.</param>
/// <param name="Installed">What is installed in the game folder; null when nothing is.</param>
public sealed record PatchState(string? PatchName, IReadOnlyList<string>? Built, DateTime? BuiltAt, InstallRecord? Installed);

/// <summary>A project at a glance: its steps, its status per script, and the game as VNDB knows it.</summary>
/// <param name="Engine">The project's engine; null when vnt no longer has it.</param>
/// <param name="Status">Progress per script; null before anything is unpacked.</param>
/// <param name="Game">The game fetched from VNDB; null before a fetch.</param>
public sealed record ProjectOverview(
    Project Project, IEngine? Engine, IReadOnlyList<StepStatus> Steps, StatusResult? Status, VndbGame? Game)
{
    /// <summary>The step to take now; null when every step is done.</summary>
    public StepStatus? Next => Steps.FirstOrDefault(s => s.State is StepState.Next or StepState.Problem);
}

/// <summary>
/// Where a project stands, read from its folder alone: what was unpacked, exported, translated, built and installed.
/// Nothing is sent anywhere, and the game's archives aren't opened.
/// </summary>
public static class OverviewWorkflow
{
    public static async Task<ProjectOverview> LoadAsync(VntServices services, Project project, CancellationToken cancellationToken)
    {
        IEngine? engine = services.Engines.Find(project.Config.Engine);
        StatusResult? status = await StatusOrNullAsync(project, cancellationToken);
        VndbGame? game = await ContextWorkflow.LoadGameAsync(project, cancellationToken);
        ProjectConfig config = project.Config;
        string gameDirectory = config.GameDirectory;
        bool gameFound = Directory.Exists(gameDirectory);
        int unpacked = ScriptFiles.Enumerate(project.StoreDirectory).Count;
        int exported = ScriptFiles.Enumerate(project.TranslationDirectory).Count;
        bool exportedImages = Directory.Exists(Path.Combine(project.TranslationDirectory, ImageFiles.FolderName));
        PatchState patch = Patch(project, engine);

        var steps = new List<(ProjectStep Step, bool Done, bool Problem, string Summary)>
        {
            CheckGame(project, engine, gameFound),
            (ProjectStep.Unpack, status is not null, false, status is null
                ? "Read the game's text and pictures from its archives"
                : $"{Count(unpacked, "script")} unpacked{Images(status.ImageCount)}"),
            (ProjectStep.Export, exported > 0 || exportedImages, false, exported > 0 || exportedImages
                ? $"{status?.Lines ?? 0:N0} lines in {Count(exported, "script")} to translate{Images(status?.ImageCount ?? 0)}"
                : "Write the files to translate"),
            ContextAndModel(project, game),
            Translate(status),
            (ProjectStep.Review, patch.Built is not null, false, "Check for problems and edit lines"),
            Build(patch),
            (ProjectStep.Install, config.Installed is not null, false, config.Installed is { } installed
                ? $"Installed {Date(installed.InstalledAt)}"
                : "Not installed"),
        };

        // Each step stands on its own: a patch built from translations written by hand counts as built even
        // without a model. The first step not done is the one to take now.
        int next = steps.FindIndex(s => !s.Done);
        List<StepStatus> statuses = steps
            .Select((s, i) => new StepStatus(
                s.Step,
                s.Problem ? StepState.Problem : s.Done ? StepState.Done : i == next ? StepState.Next : StepState.Waiting,
                s.Summary))
            .ToList();
        return new ProjectOverview(project, engine, statuses, status, game);
    }

    /// <summary>Translated lines out of all of them, for a project's card; null before anything is unpacked.</summary>
    public static async Task<ProjectProgress?> ProgressAsync(Project project, CancellationToken cancellationToken) =>
        await StatusOrNullAsync(project, cancellationToken) is { } status
            ? new ProjectProgress(status.Translated, status.Lines)
            : null;

    private static (ProjectStep, bool, bool, string) CheckGame(Project project, IEngine? engine, bool gameFound)
    {
        string gameDirectory = project.Config.GameDirectory;
        if (!gameFound)
        {
            return (ProjectStep.CheckGame, false, true, $"The game folder wasn't found: {gameDirectory}");
        }

        if (engine is null)
        {
            return (ProjectStep.CheckGame, false, true, $"This version of vnt can't read {project.Config.Engine} games");
        }

        try
        {
            int archives = engine.FindArchives(gameDirectory, project.Config.PatchFileName).Count;
            return (ProjectStep.CheckGame, true, false, $"{engine.DisplayName}, {Count(archives, "archive")}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or VntException)
        {
            return (ProjectStep.CheckGame, false, true, ex.Message);
        }
    }

    private static (ProjectStep, bool, bool, string) ContextAndModel(Project project, VndbGame? game)
    {
        string context = game is not null ? $"{game.Title}, from VNDB"
            : ContextWorkflow.HasContextFiles(project) ? "Game context written by hand"
            : "No game context yet";
        if (project.Config.Translation is not { Provider: not null, Model: not null } settings)
        {
            return (ProjectStep.ContextAndModel, false, false, $"Choose the AI model · {context}");
        }

        string model = settings.Provider == "local" ? $"{settings.Model} on a local server" : settings.Model;
        return (ProjectStep.ContextAndModel, true, false, $"{model} · {context}");
    }

    private static (ProjectStep, bool, bool, string) Translate(StatusResult? status)
    {
        if (status is not { FromTranslationFiles: true })
        {
            return (ProjectStep.Translate, false, false, "Translate the lines with an AI model, or by hand");
        }

        int namesLeft = status.NameCount - status.NamesTranslated;
        string names = namesLeft > 0 ? $" · {Count(namesLeft, "speaker name")} to go" : "";
        return (ProjectStep.Translate, status.Translated == status.Lines && namesLeft == 0, false,
            $"{status.Translated:N0} of {status.Lines:N0} lines translated{names}");
    }

    /// <summary>The patch's name, whether it's built and when, and what is installed. Reads the project folder only.</summary>
    public static PatchState Patch(VntServices services, Project project) =>
        Patch(project, services.Engines.Find(project.Config.Engine));

    private static PatchState Patch(Project project, IEngine? engine)
    {
        ProjectConfig config = project.Config;
        IReadOnlyList<string> names = engine is { Patch: PatchKind.ReplacesArchive }
            ? config.ReplacedArchives()
            : config.PatchFileName is { } patchName ? [patchName] : [];
        List<string> paths = names.Select(n => Path.Combine(project.BuildDirectory, n)).ToList();
        IReadOnlyList<string>? built = paths.Count > 0 && paths.All(File.Exists) ? paths : null;

        string? name = names.Count > 0 ? string.Join(", ", names) : null;
        if (name is null && engine is { Patch: PatchKind.NewArchive } && Directory.Exists(config.GameDirectory))
        {
            try
            {
                name = engine.ChoosePatchFileName(config.GameDirectory);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or VntException)
            {
                name = null;
            }
        }

        return new PatchState(name, built, built?.Max(File.GetLastWriteTime), config.Installed);
    }

    private static (ProjectStep, bool, bool, string) Build(PatchState patch) => patch switch
    {
        { Built: { } built, BuiltAt: { } when } =>
            (ProjectStep.Build, true, false, $"Built {Date(when)} · {string.Join(", ", built.Select(path => Path.GetFileName(path)))}"),
        { PatchName: { } name } => (ProjectStep.Build, false, false, $"Not built yet · the patch will be {name}"),
        _ => (ProjectStep.Build, false, false, "Not built yet"),
    };

    private static async Task<StatusResult?> StatusOrNullAsync(Project project, CancellationToken cancellationToken)
    {
        try
        {
            return await StatusReporter.RunAsync(project, cancellationToken);
        }
        catch (VntException ex) when (ex.Fix?.Action == VntFixAction.Unpack)
        {
            return null; // Nothing unpacked yet.
        }
    }

    private static string Images(int count) => count > 0 ? $" and {Count(count, "interface image")}" : "";

    private static string Date(DateTimeOffset when) => Date(when.LocalDateTime);

    private static string Date(DateTime when) => when.ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture);

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count:N0} {noun}s";
}
