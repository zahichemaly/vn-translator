using System.Globalization;
using Vnt.Core.Engines;
using Vnt.Core.Images;
using Vnt.Core.Text;
using Vnt.KiriKiri.Ks;
using Vnt.KiriKiri.Scn;
using Vnt.KiriKiri.Text;
using Vnt.KiriKiri.Tjs;
using Vnt.KiriKiri.Xp3;

namespace Vnt.KiriKiri;

/// <summary>
/// KiriKiri 2 / KiriKiri Z: detection, XP3 archives, patch naming, the inspect report, compiled .scn scenarios,
/// .ks scripts, the interface text in .tjs scripts, and the interface images.
/// </summary>
public sealed class KiriKiriEngine : IEngine
{
    private const string ArchiveExtension = ".xp3";

    public string Id => "kirikiri";

    public string DisplayName => "KiriKiri";

    public IArchiveFormat? Archive { get; } = new Xp3ArchiveFormat();

    public IReadOnlyList<IScriptFormat> ScriptFormats { get; } = [new ScnScriptFormat(), new KsScriptFormat(), new TjsScriptFormat()];

    /// <summary>
    /// Folders and archives that hold story art, sound and video rather than the interface: backgrounds, sprites,
    /// faces, event CGs, effects, transition masks and thumbnails. The first test game keeps its 1,042 event CGs at
    /// the root of <c>evimage.xp3</c>; the third keeps faces in <c>kao/</c>, CGs in <c>eff/</c> and gallery
    /// thumbnails in <c>cg-sam/</c> (dev-docs/games/beyond-clouds.md, dev-docs/games/meiki.md). See also <see cref="IsArtFolder"/>.
    /// </summary>
    private static readonly HashSet<string> ArtFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "bgimage", "fgimage", "evimage", "cgimage", "image_ev", "stand", "chara", "face", "kao", "eff", "effect",
        "effects", "particle", "rule", "video", "movie", "voice", "sound", "bgm", "se",
    };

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
    /// alone. The test game's official patch relies on this (see dev-docs/games/beyond-clouds.md); confirmed in phase 2.
    /// </summary>
    public string GetOverrideKey(string entryPath) => Path.GetFileName(entryPath).ToLowerInvariant();

    /// <summary>
    /// Files at the root of data.xp3 sit in the folder the game starts from, so it finds them before searching
    /// patch archives and no patch can replace them. The test game showed this: a patched AppConfig.tjs was
    /// ignored while a patched system/Utils.tjs worked (dev-docs/games/beyond-clouds.md).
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

    /// <summary>
    /// PNG, JPEG and BMP files outside the art folders and archives (<see cref="ArtFolders"/>): in the test game, the
    /// title buttons, dialogs and settings captions in <c>uipsd/</c>, and pictures in <c>image/</c>, <c>main/</c> and
    /// <c>sysscn/</c>. KiriKiri's own <c>.tlg</c> format can't be edited in an ordinary image editor, so it isn't offered.
    /// </summary>
    public bool IsUiImage(string? archivePath, string entryPath)
    {
        if (!ImageInfo.HasImageExtension(entryPath)
            || (archivePath is not null && IsArtFolder(Path.GetFileNameWithoutExtension(archivePath))))
        {
            return false;
        }

        int slash = entryPath.IndexOf('/', StringComparison.Ordinal);
        return slash < 0 || !IsArtFolder(entryPath[..slash]);
    }

    /// <summary>
    /// One of <see cref="ArtFolders"/>, a thumbnail folder (<c>thum…</c>), or <c>bg</c>, <c>fg</c>, <c>ev</c> or <c>cg</c>
    /// alone or before a non-letter, such as <c>cg-sam</c> or <c>ev01</c>.
    /// </summary>
    private static bool IsArtFolder(string name)
    {
        if (ArtFolders.Contains(name) || name.StartsWith("thum", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return name.Length >= 2
            && (name.Length == 2 || !char.IsAsciiLetter(name[2]))
            && name[..2].ToLowerInvariant() is "bg" or "fg" or "ev" or "cg";
    }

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
