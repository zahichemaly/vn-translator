using Vnt.Core.Engines;
using Vnt.Core.Projects;
using Vnt.KiriKiri;
using Vnt.ShiinaRio;
using Vnt.SystemNNN;
using Vnt.Translation;
using Vnt.Translation.Context;
using Vnt.Translation.Http;

namespace Vnt.Workflows;

/// <summary>
/// What the workflows depend on: the folders, the engines and AI providers vnt ships with, environment variables, VNDB
/// and the Recycle Bin. Tests swap in temporary folders, a fake engine, a fake provider and their own environment
/// variables.
/// </summary>
public sealed record VntServices(VntPaths Paths, EngineRegistry Engines)
{
    /// <summary>The AI providers a project can use.</summary>
    public ProviderRegistry Providers { get; init; } = ProviderRegistry.CreateDefault(JsonHttp.Shared);

    /// <summary>Reads environment variables, such as <c>ANTHROPIC_API_KEY</c>.</summary>
    public Func<string, string?> Environment { get; init; } = System.Environment.GetEnvironmentVariable;

    /// <summary>Saved API keys, in <c>%LOCALAPPDATA%\vnt\keys.json</c>.</summary>
    public ApiKeyStore Keys => new(Paths.KeysDirectory, Environment);

    /// <summary>VNDB, for the game's story and characters.</summary>
    public VndbClient Vndb { get; init; } = new(JsonHttp.Shared);

    /// <summary>Moves a deleted project's folder to the Recycle Bin; false when the user keeps it (<see cref="RecycleBin.Move"/>).</summary>
    public Func<string, bool> MoveToRecycleBin { get; init; } = RecycleBin.Move;

    /// <summary>The engines vnt supports.</summary>
    public static EngineRegistry DefaultEngines() => new([new KiriKiriEngine(), new ShiinaRioEngine(), new SystemNNNEngine()]);

    /// <summary>
    /// The real services, with the settings file and projects next to <paramref name="toolDirectory"/>, the folder of
    /// <c>vnt.exe</c>.
    /// </summary>
    public static VntServices CreateDefault(string toolDirectory) => new(
        new VntPaths(
            toolDirectory,
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments),
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData)),
        DefaultEngines());
}
