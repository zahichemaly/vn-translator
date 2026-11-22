namespace Vnt.Core.Engines;

/// <summary>The engines this build of vnt supports.</summary>
public sealed class EngineRegistry
{
    public EngineRegistry(IEnumerable<IEngine> engines)
    {
        Engines = engines.ToList();
    }

    public IReadOnlyList<IEngine> Engines { get; }

    /// <summary>Engine names for messages, e.g. "KiriKiri".</summary>
    public string DisplayNames => string.Join(", ", Engines.Select(e => e.DisplayName));

    public IEngine? Find(string id) =>
        Engines.FirstOrDefault(e => e.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public IEngine Get(string id) =>
        Find(id) ?? throw new VntException(
            $"This project uses the '{id}' engine, which this version of vnt doesn't support.");

    /// <summary>The engine most confident that the folder holds one of its games, or null if none is.</summary>
    public IEngine? Detect(string gameDirectory) =>
        Engines
            .Select(e => (Engine: e, Score: e.Detect(gameDirectory)))
            .Where(e => e.Score > 0)
            .OrderByDescending(e => e.Score)
            .Select(e => e.Engine)
            .FirstOrDefault();
}
