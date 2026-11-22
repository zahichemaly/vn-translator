using System.Globalization;
using Vnt.Core.Engines;

namespace Vnt.KiriKiri;

/// <summary>
/// KiriKiri 2 / KiriKiri Z. Detection, archive order and patch naming work now; reading and building XP3
/// archives comes in phase 2, and the script formats (.scn, .ks) after that.
/// </summary>
public sealed class KiriKiriEngine : IEngine
{
    private const string ArchiveExtension = ".xp3";

    public string Id => "kirikiri";

    public string DisplayName => "KiriKiri";

    public IArchiveFormat? Archive => null;

    public IReadOnlyList<IScriptFormat> ScriptFormats { get; } = [];

    public double Detect(string gameDirectory)
    {
        if (!Directory.Exists(gameDirectory))
        {
            return 0;
        }

        if (File.Exists(Path.Combine(gameDirectory, "data" + ArchiveExtension)))
        {
            return 1;
        }

        return Directory.EnumerateFiles(gameDirectory, "*" + ArchiveExtension).Any() ? 0.8 : 0;
    }

    /// <summary>
    /// <c>data.xp3</c> first, then the game's other archives, then <c>patch.xp3</c>, <c>patch2.xp3</c>, … in order.
    /// </summary>
    public IReadOnlyList<string> FindArchives(string gameDirectory, string? ownPatchFileName) =>
        Directory.EnumerateFiles(gameDirectory, "*" + ArchiveExtension)
            .Where(path => !string.Equals(Path.GetFileName(path), ownPatchFileName, StringComparison.OrdinalIgnoreCase))
            .OrderBy(LoadRank)
            .ThenBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// <c>patch.xp3</c>, or one number above the highest existing patch so ours loads last
    /// (for example <c>patch2.xp3</c> when the game already has <c>patch.xp3</c>).
    /// </summary>
    public string ChoosePatchFileName(string gameDirectory)
    {
        int highest = Directory.Exists(gameDirectory)
            ? Directory.EnumerateFiles(gameDirectory, "*" + ArchiveExtension)
                .Select(path => PatchNumber(Path.GetFileNameWithoutExtension(path)))
                .DefaultIfEmpty(0)
                .Max()
            : 0;

        return highest == 0 ? "patch" + ArchiveExtension : $"patch{highest + 1}{ArchiveExtension}";
    }

    /// <summary>
    /// KiriKiri finds most files by name through its search paths, so a patch replaces a file by its name
    /// alone. The test game's official patch relies on this (see docs/TEST-GAME.md); confirmed in phase 2.
    /// </summary>
    public string GetOverrideKey(string entryPath) => Path.GetFileName(entryPath).ToLowerInvariant();

    private static int LoadRank(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        if (name.Equals("data", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        int patch = PatchNumber(name);
        return patch == 0 ? 1 : 1 + patch;
    }

    /// <summary>1 for "patch", N for "patchN", 0 when the name isn't a patch.</summary>
    private static int PatchNumber(string name)
    {
        if (!name.StartsWith("patch", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        string suffix = name["patch".Length..];
        if (suffix.Length == 0)
        {
            return 1;
        }

        return int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= 2
            ? number
            : 0;
    }
}
