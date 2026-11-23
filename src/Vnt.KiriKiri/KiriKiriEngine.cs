using System.Globalization;
using Vnt.Core.Engines;
using Vnt.Core.Text;
using Vnt.KiriKiri.Ks;
using Vnt.KiriKiri.Scn;
using Vnt.KiriKiri.Text;
using Vnt.KiriKiri.Xp3;

namespace Vnt.KiriKiri;

/// <summary>
/// KiriKiri 2 / KiriKiri Z: detection, XP3 archives, patch naming, the inspect report and compiled .scn
/// scenarios. The .ks script format comes in phase 3.
/// </summary>
public sealed class KiriKiriEngine : IEngine
{
    private const string ArchiveExtension = ".xp3";

    public string Id => "kirikiri";

    public string DisplayName => "KiriKiri";

    public IArchiveFormat? Archive { get; } = new Xp3ArchiveFormat();

    public IReadOnlyList<IScriptFormat> ScriptFormats { get; } = [new ScnScriptFormat(), new KsScriptFormat()];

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
    /// alone. The test game's official patch relies on this (see dev-docs/TEST-GAME1.md); confirmed in phase 2.
    /// </summary>
    public string GetOverrideKey(string entryPath) => Path.GetFileName(entryPath).ToLowerInvariant();

    /// <summary>
    /// Files at the root of data.xp3 sit in the folder the game starts from, so it finds them before searching
    /// patch archives and no patch can replace them. The test game showed this: a patched AppConfig.tjs was
    /// ignored while a patched system/Utils.tjs worked (dev-docs/TEST-GAME1.md).
    /// </summary>
    public bool IsReplaceable(string archivePath, string entryPath) =>
        !(IsMainArchive(archivePath) && !entryPath.Contains('/', StringComparison.Ordinal));

    /// <summary>Whether the archive is data.xp3, the one the game starts from.</summary>
    public static bool IsMainArchive(string archivePath) =>
        string.Equals(Path.GetFileName(archivePath), "data" + ArchiveExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The file name alone: the game searches patch archives from their root, so a file in a subfolder of the
    /// patch wouldn't be found.
    /// </summary>
    public string GetPatchEntryPath(string scriptPath) => Path.GetFileName(scriptPath);

    public Task<InspectionReport> InspectAsync(string gameDirectory, string? ownPatchFileName, CancellationToken cancellationToken) =>
        KiriKiriInspector.InspectAsync(this, gameDirectory, ownPatchFileName, cancellationToken);

    public Task<WrapSettings?> SuggestWrapAsync(
        string gameDirectory, string projectDirectory, string? extractedFolder, CancellationToken cancellationToken) =>
        KiriKiriWrapDefaults.SuggestAsync(this, gameDirectory, projectDirectory, extractedFolder, cancellationToken);

    /// <summary>Learns the key for encrypting our patch from one extracted original (see <see cref="Xp3PatchKey"/>).</summary>
    public Task<PatchEncryptionResult?> LearnPatchEncryptionAsync(
        string gameDirectory, string? ownPatchFileName, string extractedFolder, string projectDirectory, CancellationToken cancellationToken) =>
        Xp3PatchKey.LearnAsync(this, gameDirectory, ownPatchFileName, extractedFolder, projectDirectory, cancellationToken);

    /// <summary>KiriKiri pre-rendered fonts (.tft); other formats fall back to TrueType/OpenType.</summary>
    public IFontMetrics? LoadFont(string fileName, byte[] data) =>
        PrerenderedFont.IsPrerenderedFont(data) ? PrerenderedFont.Load(data) : null;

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
