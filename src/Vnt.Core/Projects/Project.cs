using System.Text.Json.Nodes;
using Vnt.Core.Engines;
using Vnt.Core.Storage;

namespace Vnt.Core.Projects;

/// <summary>One game's project folder. Everything for the game is kept inside it until <c>vnt install</c>.</summary>
public sealed class Project
{
    public const string ConfigFileName = "project.json";

    private Project(string root, ProjectConfig config)
    {
        Root = root;
        Config = config;
    }

    public string Root { get; }

    public ProjectConfig Config { get; private set; }

    public string Name => Path.GetFileName(Root);

    public string ConfigPath => Path.Combine(Root, ConfigFileName);

    /// <summary>The game folder; an error with the fix when it isn't there any more.</summary>
    public string RequireGameDirectory() =>
        Directory.Exists(Config.GameDirectory) ? Config.GameDirectory : throw GameFolderMissing(Config.GameDirectory);

    /// <summary>The error for a game folder that isn't there any more.</summary>
    public static VntException GameFolderMissing(string gameDirectory) => new(
        $"The game folder wasn't found: {gameDirectory}.",
        new VntFix(VntFixAction.SetGameFolder, "If the game moved, run 'vnt config game <path>'."));

    /// <summary>Files extracted from the game, never modified.</summary>
    public string RawDirectory => Path.Combine(Root, "raw");

    /// <summary>The tool's own copy of every line, with the last imported translations.</summary>
    public string StoreDirectory => Path.Combine(Root, "store");

    /// <summary>What translators edit.</summary>
    public string TranslationDirectory => Path.Combine(Root, "translation");

    /// <summary>Patched scripts and the patch archive.</summary>
    public string BuildDirectory => Path.Combine(Root, "build");

    /// <summary>Game files replaced by <c>vnt install</c>.</summary>
    public string BackupDirectory => Path.Combine(Root, "backup");

    public GameProfile Profile => new(Config.Profile ?? new JsonObject());

    public static async Task<Project> LoadAsync(string root, CancellationToken cancellationToken)
    {
        ProjectConfig config = await JsonFiles.ReadAsync(
            Path.Combine(root, ConfigFileName), VntJson.Context.ProjectConfig, cancellationToken);
        return new Project(root, config);
    }

    public static async Task<Project> CreateAsync(string root, ProjectConfig config, CancellationToken cancellationToken)
    {
        var project = new Project(root, config);
        await project.SaveAsync(cancellationToken);
        return project;
    }

    public async Task UpdateAsync(Func<ProjectConfig, ProjectConfig> change, CancellationToken cancellationToken)
    {
        Config = change(Config);
        await SaveAsync(cancellationToken);
    }

    private Task SaveAsync(CancellationToken cancellationToken) =>
        JsonFiles.WriteAsync(ConfigPath, Config, VntJson.Context.ProjectConfig, cancellationToken);
}
