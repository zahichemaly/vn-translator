using Vnt.Core.Storage;

namespace Vnt.Core.Projects;

/// <summary>The folders vnt runs from.</summary>
/// <param name="ToolDirectory">The folder containing vnt.exe.</param>
/// <param name="AppDataDirectory">The user's roaming app data folder, used when the tool folder isn't writable.</param>
/// <param name="DocumentsDirectory">The user's Documents folder, for projects when the tool folder isn't writable.</param>
/// <param name="LocalAppDataDirectory">
/// The user's local (non-roaming) app data folder, where API keys are kept. Defaults to <paramref name="AppDataDirectory"/>.
/// </param>
public sealed record VntPaths(
    string ToolDirectory, string AppDataDirectory, string DocumentsDirectory, string? LocalAppDataDirectory = null)
{
    /// <summary>Where saved API keys are kept: <c>%LOCALAPPDATA%\vnt</c>.</summary>
    public string KeysDirectory => Path.Combine(LocalAppDataDirectory ?? AppDataDirectory, "vnt");
}

/// <summary>vnt.settings.json: where projects are stored and which one is active.</summary>
public sealed record AppSettings
{
    /// <summary>The projects folder, when the user changed it with <c>vnt config workspace</c>.</summary>
    public string? Workspace { get; init; }

    public string? ActiveProject { get; init; }
}

/// <summary>
/// The settings file and the projects folder. By default both sit next to vnt.exe, so the tool stays portable.
/// When that folder isn't writable, settings go to <c>%APPDATA%\vnt\</c> and projects to
/// <c>Documents\VN Translator\projects</c>.
/// </summary>
public sealed class Workspace
{
    public const string SettingsFileName = "vnt.settings.json";

    private readonly string _defaultProjectsDirectory;
    private AppSettings _settings;

    private Workspace(string settingsPath, AppSettings settings, string defaultProjectsDirectory)
    {
        SettingsPath = settingsPath;
        _settings = settings;
        _defaultProjectsDirectory = defaultProjectsDirectory;
    }

    public string SettingsPath { get; }

    public string ProjectsDirectory => _settings.Workspace ?? _defaultProjectsDirectory;

    public string? ActiveProjectName => _settings.ActiveProject;

    public static async Task<Workspace> LoadAsync(VntPaths paths, CancellationToken cancellationToken)
    {
        string toolSettings = Path.Combine(paths.ToolDirectory, SettingsFileName);
        string appDataSettings = Path.Combine(paths.AppDataDirectory, "vnt", SettingsFileName);

        bool portable = File.Exists(toolSettings)
            || (!File.Exists(appDataSettings) && IsWritable(paths.ToolDirectory));

        string settingsPath = portable ? toolSettings : appDataSettings;
        AppSettings settings = File.Exists(settingsPath)
            ? await JsonFiles.ReadAsync(settingsPath, VntJson.Context.AppSettings, cancellationToken)
            : new AppSettings();

        string defaultProjects = portable
            ? Path.Combine(paths.ToolDirectory, "projects")
            : Path.Combine(paths.DocumentsDirectory, "VN Translator", "projects");

        return new Workspace(settingsPath, settings, defaultProjects);
    }

    public async Task<IReadOnlyList<Project>> LoadProjectsAsync(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(ProjectsDirectory))
        {
            return [];
        }

        var projects = new List<Project>();
        foreach (string directory in Directory.EnumerateDirectories(ProjectsDirectory).Order(StringComparer.OrdinalIgnoreCase))
        {
            if (File.Exists(Path.Combine(directory, Project.ConfigFileName)))
            {
                projects.Add(await Project.LoadAsync(directory, cancellationToken));
            }
        }

        return projects;
    }

    public async Task<Project?> FindProjectAsync(string name, CancellationToken cancellationToken)
    {
        if (!ProjectNames.IsValid(name) || !Directory.Exists(ProjectsDirectory))
        {
            return null;
        }

        // Match regardless of case, but keep the folder's real name: it is the project's name.
        string? directory = Directory.EnumerateDirectories(ProjectsDirectory).FirstOrDefault(d =>
            string.Equals(Path.GetFileName(d), name, StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(d, Project.ConfigFileName)));

        return directory is null ? null : await Project.LoadAsync(directory, cancellationToken);
    }

    public async Task<Project?> FindProjectForGameAsync(string gameDirectory, CancellationToken cancellationToken)
    {
        string wanted = NormalizeDirectory(gameDirectory);
        foreach (Project project in await LoadProjectsAsync(cancellationToken))
        {
            if (string.Equals(NormalizeDirectory(project.Config.GameDirectory), wanted, StringComparison.OrdinalIgnoreCase))
            {
                return project;
            }
        }

        return null;
    }

    public Task<Project> CreateProjectAsync(string name, string engineId, string gameDirectory, CancellationToken cancellationToken)
    {
        var config = new ProjectConfig
        {
            Engine = engineId,
            GameDirectory = gameDirectory,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        return Project.CreateAsync(Path.Combine(ProjectsDirectory, name), config, cancellationToken);
    }

    /// <summary>The project named by <c>--project</c>, or the active project.</summary>
    public async Task<Project> ResolveProjectAsync(string? requestedName, CancellationToken cancellationToken)
    {
        if (requestedName is not null)
        {
            return await FindProjectAsync(requestedName, cancellationToken)
                ?? throw new VntException($"No project named '{requestedName}'. Run 'vnt projects' to see your projects.");
        }

        string active = ActiveProjectName ?? throw new VntException(
            "No active project. Create one with 'vnt init <game_dir>' or choose one with 'vnt use <name>'.");

        return await FindProjectAsync(active, cancellationToken)
            ?? throw new VntException(
                $"The active project '{active}' wasn't found in {ProjectsDirectory}. Run 'vnt projects' to see your projects.");
    }

    public Task SetActiveProjectAsync(string? name, CancellationToken cancellationToken) =>
        UpdateAsync(settings => settings with { ActiveProject = name }, cancellationToken);

    public Task SetProjectsDirectoryAsync(string directory, CancellationToken cancellationToken) =>
        UpdateAsync(settings => settings with { Workspace = directory }, cancellationToken);

    private async Task UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken ct)
    {
        using var lease = OperationLock.Acquire(Path.GetDirectoryName(SettingsPath)!, ".vnt-settings.lock");
        AppSettings latest = File.Exists(SettingsPath)
            ? await JsonFiles.ReadAsync(SettingsPath, VntJson.Context.AppSettings, ct)
            : new AppSettings();
        _settings = change(latest);
        await JsonFiles.WriteAsync(SettingsPath, _settings, VntJson.Context.AppSettings, ct);
    }

    private static string NormalizeDirectory(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool IsWritable(string directory)
    {
        try
        {
            string probe = Path.Combine(directory, $".vnt-write-test-{Guid.NewGuid():N}");
            using var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
