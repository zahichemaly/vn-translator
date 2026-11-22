namespace Vnt.Core.Engines;

/// <summary>
/// A game engine (KiriKiri, …): how to recognize its games, read and build its archives, and handle its scripts.
/// </summary>
public interface IEngine
{
    /// <summary>Stored in project.json, e.g. <c>kirikiri</c>.</summary>
    string Id { get; }

    /// <summary>Shown to users, e.g. <c>KiriKiri</c>.</summary>
    string DisplayName { get; }

    /// <summary>Reads and builds the engine's archives, or null when that isn't supported yet.</summary>
    IArchiveFormat? Archive { get; }

    /// <summary>The script formats whose text can be extracted and put back.</summary>
    IReadOnlyList<IScriptFormat> ScriptFormats { get; }

    /// <summary>How sure the engine is that the folder holds one of its games, from 0 (not at all) to 1 (certain).</summary>
    double Detect(string gameDirectory);

    /// <summary>
    /// The game's archives in the order the game loads them; files in later archives replace earlier ones.
    /// Our own installed patch (<paramref name="ownPatchFileName"/>) is left out.
    /// </summary>
    IReadOnlyList<string> FindArchives(string gameDirectory, string? ownPatchFileName);

    /// <summary>A file name for our patch archive that the game loads after all its own archives, e.g. <c>patch2.xp3</c>.</summary>
    string ChoosePatchFileName(string gameDirectory);

    /// <summary>Archive entries with the same key replace each other; the entry from the later archive wins.</summary>
    string GetOverrideKey(string entryPath);
}
