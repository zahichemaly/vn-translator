using System.Globalization;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Images;
using Vnt.Core.Text;
using Vnt.KiriKiri.Ks;
using Vnt.KiriKiri.Pimg;
using Vnt.KiriKiri.Scn;
using Vnt.KiriKiri.Stand;
using Vnt.KiriKiri.Text;
using Vnt.KiriKiri.Tjs;
using Vnt.KiriKiri.Xp3;

namespace Vnt.KiriKiri;

/// <summary>
/// KiriKiri 2 / KiriKiri Z: detection, XP3 archives, patch naming, the inspect report, compiled .scn scenarios,
/// .ks scripts, the interface text in .tjs scripts, the sprite viewer's outfit and expression names, and the interface
/// images.
/// </summary>
public sealed class KiriKiriEngine : IEngine
{
    private const string ArchiveExtension = ".xp3";

    public string Id => "kirikiri";

    public string DisplayName => "KiriKiri";

    public IArchiveFormat? Archive { get; } = new Xp3ArchiveFormat();

    public IReadOnlyList<IScriptFormat> ScriptFormats { get; } =
        [new ScnScriptFormat(), new KsScriptFormat(), new TjsScriptFormat(), new StandInfoFormat()];

    /// <summary>KAGEX's <c>.pimg</c> menus: each layer with a picture is offered as a PNG.</summary>
    public IReadOnlyList<IImageContainerFormat> ImageContainers { get; } = [PimgImages];

    private static PimgFormat PimgImages { get; } = new();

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
    /// PNG, JPEG and BMP files and KAGEX's layered <c>.pimg</c> pictures outside the art folders and archives
    /// (<see cref="ArtFolders"/>): in the first test game, the title buttons, dialogs and settings captions in
    /// <c>uipsd/</c>, and pictures in <c>image/</c>, <c>main/</c> and <c>sysscn/</c>; in Tsukikage, every menu, in
    /// <c>uipsd/*.pimg</c>. A loose <c>.tlg</c> picture isn't offered.
    /// </summary>
    public bool IsUiImage(string? archivePath, string entryPath)
    {
        if (!(ImageInfo.HasImageExtension(entryPath) || PimgImages.CanHandle(entryPath))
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
        KiriKiriInspector.InspectAsync(this, gameDirectory, ownPatchFileName, null, cancellationToken);

    /// <summary>The report, with the cxdec keys the project keeps, if any; it never works them out.</summary>
    public Task<InspectionReport> InspectAsync(
        string gameDirectory, string? ownPatchFileName, string projectDirectory, CancellationToken cancellationToken) =>
        KiriKiriInspector.InspectAsync(this, gameDirectory, ownPatchFileName, projectDirectory, cancellationToken);

    /// <summary>
    /// A game whose files fail their checksums, with a plugin holding a cxdec control block or listed in GARbro's
    /// database (<see cref="CxdecKnownBlocks"/>), when the project doesn't have its keys yet.
    /// </summary>
    public async Task<string?> CheckArchiveKeysAsync(
        string gameDirectory, string? ownPatchFileName, string projectDirectory, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> archives = FindArchives(gameDirectory, ownPatchFileName);
        if (CxdecCipher.ForGame(gameDirectory, projectDirectory) is not null
            || !await Xp3PatchKey.ArchivesLookEncryptedAsync(archives, cancellationToken))
        {
            return null;
        }

        CxdecPlugin? plugin = CxdecPlugin.Find(gameDirectory);
        if (plugin is null && (await CxdecKnownBlocks.FindAsync(gameDirectory, null, archives, cancellationToken)).Cipher is null)
        {
            return null;
        }

        return $"The game's archives are encrypted with cxdec{(plugin is null ? "" : $", by {plugin.Path}")}. vnt can try to work " +
            "out the keys from the game's own files. It usually takes under a minute, is done once for this project, and " +
            "changes nothing in the game folder.";
    }

    /// <summary>
    /// Finds the game's cxdec keys and saves them in the project: from GARbro's database when the game is one whose
    /// plugin hides its control block (<see cref="CxdecKnownBlocks"/>), otherwise worked out from the plugin's block
    /// (<see cref="CxdecKeySearch"/>).
    /// </summary>
    public async Task<string> FindArchiveKeysAsync(
        string gameDirectory, string? ownPatchFileName, string projectDirectory, CancellationToken cancellationToken)
    {
        CxdecPlugin? plugin = CxdecPlugin.Find(gameDirectory);
        IReadOnlyList<string> archives = FindArchives(gameDirectory, ownPatchFileName);
        CxdecSearchResult result = await CxdecKnownBlocks.FindAsync(gameDirectory, plugin, archives, cancellationToken);
        if (result.Cipher is null && plugin is not null)
        {
            result = await CxdecKeySearch.FindAsync(plugin, archives, cancellationToken);
        }

        if (result.Cipher is not { } cipher)
        {
            throw new VntException(
                $"vnt couldn't work out the keys of {plugin?.Path ?? "the game's archives"}: the game may use a changed version " +
                "of cxdec.",
                new VntFix(
                    VntFixAction.UnpackFromFolder,
                    "Extract the game's files with another tool (such as GARbro or KrkrExtract) and use 'vnt unpack --from-folder'."));
        }

        await cipher.SaveAsync(projectDirectory, cancellationToken);
        string found = cipher.Source is { } title
            ? $"Found the keys in GARbro's database ({title})"
            : $"Found the keys in {result.Elapsed.TotalSeconds:N0} s";
        return $"{found} and checked them on {result.CheckedFiles:N0} files. They're saved in the project " +
            $"({Path.GetRelativePath(projectDirectory, CxdecCipher.PathFor(projectDirectory))}).";
    }

    public Task<WrapSettings?> SuggestWrapAsync(
        string gameDirectory, string projectDirectory, string? extractedFolder, CancellationToken cancellationToken) =>
        KiriKiriWrapDefaults.SuggestAsync(this, gameDirectory, projectDirectory, extractedFolder, cancellationToken);

    /// <summary>
    /// Uses the game's cxdec keys when the project has them (<see cref="FindArchiveKeysAsync"/>); otherwise, for files
    /// from a folder, learns the key for encrypting our patch from one extracted original (<see cref="Xp3PatchKey"/>).
    /// </summary>
    public async Task<PatchEncryptionResult?> LearnPatchEncryptionAsync(
        string gameDirectory, string? ownPatchFileName, string? extractedFolder, string projectDirectory, CancellationToken cancellationToken)
    {
        if (CxdecCipher.ForGame(gameDirectory, projectDirectory) is not null)
        {
            DeleteIfPresent(Xp3PatchKey.PathFor(projectDirectory));
            return new PatchEncryptionResult(
                true,
                "The game's archives are encrypted with cxdec, and the project has their keys, so 'vnt repack' will encrypt " +
                "the patch to match. The game then needs no version.dll.");
        }

        // Keys of another game, or of a plugin that changed, are no use.
        DeleteIfPresent(CxdecCipher.PathFor(projectDirectory));
        return extractedFolder is null
            ? null
            : await Xp3PatchKey.LearnAsync(this, gameDirectory, ownPatchFileName, extractedFolder, projectDirectory, cancellationToken);
    }

    /// <summary>KiriKiri pre-rendered fonts (.tft); other formats fall back to TrueType/OpenType.</summary>
    public IFontMetrics? LoadFont(string fileName, byte[] data) =>
        PrerenderedFont.IsPrerenderedFont(data) ? PrerenderedFont.Load(data) : null;

    private static void DeleteIfPresent(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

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
