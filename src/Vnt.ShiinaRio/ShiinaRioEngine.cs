using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Images;
using Vnt.Core.Pipeline;
using Vnt.Core.Text;
using Vnt.ShiinaRio.S25;
using Vnt.ShiinaRio.Scn;
using Vnt.ShiinaRio.Txt;
using Vnt.ShiinaRio.Warc;

namespace Vnt.ShiinaRio;

/// <summary>
/// Shiina Rio (椎名里緒): detection from RIO.INI, WARC archives, the inspect report and the story's Shift-JIS
/// <c>.TXT</c> scripts (<see cref="RioTxtScriptFormat"/>). The patch is a copy of the archive that holds the scripts,
/// with the translated ones swapped in (<see cref="WarcWriter"/>), installed with the original renamed to
/// <c>.BAK</c> (dev-docs/PHASE-8-SHIINA-RIO.md).
/// </summary>
public sealed class ShiinaRioEngine : IEngine
{
    private const string ArchiveExtension = ".war";

    /// <summary>Installing renames the game's archive to this name plus <c>.BAK</c>; it holds the original.</summary>
    public const string BackupSuffix = Installer.BakSuffix;

    private readonly Func<string?, RegisteredInstall?> _registry;

    /// <summary>The game's keys found for each game folder, so the executable is searched once.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, WarcScheme?> _schemes =
        new(StringComparer.OrdinalIgnoreCase);

    public ShiinaRioEngine()
        : this(RegisteredInstall.Read)
    {
    }

    /// <param name="registry">Reads the registry key RIO.INI names; tests pass their own.</param>
    internal ShiinaRioEngine(Func<string?, RegisteredInstall?> registry)
    {
        _registry = registry;
        Archive = new WarcArchiveFormat(FindKeys, directory => RioIni.Load(directory)?.SchemeVersion);
    }

    public string Id => "shiinario";

    public string DisplayName => "Shiina Rio";

    public IArchiveFormat? Archive { get; }

    /// <summary>
    /// The game's own keys for encrypted entries, from its executable, checked by decrypting entries of
    /// <paramref name="archive"/> and the game's other archives (see <see cref="ExecutableKeys"/>). Null when none of
    /// its executables gives them.
    /// </summary>
    internal WarcScheme? FindKeys(string gameDirectory, WarcReader archive)
    {
        string key = Path.GetFullPath(gameDirectory);
        if (_schemes.TryGetValue(key, out WarcScheme? known))
        {
            return known;
        }

        var others = new List<WarcReader>();
        try
        {
            string opened = Path.GetFullPath(archive.ArchivePath);
            foreach (string path in FindArchives(gameDirectory, null))
            {
                if (!Path.GetFullPath(path).Equals(opened, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        others.Add(WarcReader.Open(path));
                    }
                    catch (Exception ex) when (ex is VntException or IOException or UnauthorizedAccessException)
                    {
                        // An archive vnt can't read gives no samples.
                    }
                }
            }

            List<WarcReader> archives = [archive, .. others];
            WarcScheme? found = ExecutableKeys.Find(gameDirectory, RioIni.Load(gameDirectory)?.SchemeVersion, archives);
            if (found is not null)
            {
                found = found with { Known = KnownSchemes.Find(found.Helper, found.Executable, found.Version) };
            }

            if (found is not null || archives.Any(a => a.WarcEntries.Any(e => e.Row.IsEncrypted)))
            {
                _schemes[key] = found;
            }

            return found;
        }
        finally
        {
            foreach (WarcReader other in others)
            {
                other.Dispose();
            }
        }
    }

    /// <summary>
    /// The story's <c>.TXT</c> scripts, the choice menus and interface text of the compiled <c>.SCN</c> system scripts,
    /// and the tables that look speakers up by name, which take the translated names.
    /// </summary>
    public IReadOnlyList<IScriptFormat> ScriptFormats { get; } = [new RioTxtScriptFormat(), new RioScnScriptFormat(), new RioNameTableFormat()];

    /// <summary>The patch replaces the archive that holds the scripts; the original is kept as <c>.BAK</c>.</summary>
    public PatchKind Patch => PatchKind.ReplacesArchive;

    /// <summary>
    /// The game reads its archives from the install its registry key names (<c>InstPath</c>), not from the folder it
    /// starts from, so a copied or moved game keeps reading the original install.
    /// </summary>
    public string? CheckGameFolder(string gameDirectory)
    {
        RioIni? ini = RioIni.Load(gameDirectory);
        if (_registry(ini?.RegistryKey) is not { InstallPath: { } installPath } install || !install.PointsElsewhere(gameDirectory))
        {
            return null;
        }

        return $"The game reads its files from {installPath}, the folder its registry entry names, not from " +
               $"{gameDirectory}, so a patch installed here won't show. Run 'vnt config game \"{installPath}\"' to " +
               "work on that folder.";
    }

    /// <summary>Certain with a RIO.INI that names the engine; nearly so with WARC archives alone.</summary>
    public double Detect(string gameDirectory)
    {
        if (!Directory.Exists(gameDirectory))
        {
            return 0;
        }

        if (RioIni.Load(gameDirectory) is { IsShiinaRio: true })
        {
            return 1;
        }

        return FindArchives(gameDirectory, null).Count > 0 ? 0.9 : 0;
    }

    /// <summary>
    /// The game's WARC archives, by name. Their real load order is listed inside the game's start script, which is
    /// encrypted; it doesn't matter while each file is in only one archive. When <c>X.WAR.BAK</c> exists, our patch
    /// replaced <c>X.WAR</c>, so the <c>.BAK</c> (the original) is listed instead.
    /// </summary>
    public IReadOnlyList<string> FindArchives(string gameDirectory, string? ownPatchFileName)
    {
        if (!Directory.Exists(gameDirectory))
        {
            return [];
        }

        return Directory.EnumerateFiles(gameDirectory)
            .Select(path => ArchiveName(path))
            .Where(name => Path.GetExtension(name).Equals(ArchiveExtension, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(name => File.Exists(Path.Combine(gameDirectory, name + BackupSuffix))
                ? Path.Combine(gameDirectory, name + BackupSuffix)
                : Path.Combine(gameDirectory, name))
            .Where(WarcReader.IsWarc)
            .ToList();
    }

    /// <summary>The archive that holds the story's <c>.TXT</c> scripts, such as <c>BR_T.WAR</c>: our patch replaces it.</summary>
    public string ChoosePatchFileName(string gameDirectory)
    {
        foreach (string path in FindArchives(gameDirectory, null))
        {
            try
            {
                using WarcReader reader = WarcReader.Open(path);
                if (reader.WarcEntries.Any(e => IsStoryScript(e.Path)))
                {
                    return ArchiveName(path);
                }
            }
            catch (VntException)
            {
                // An archive vnt can't read holds nothing it could patch.
            }
        }

        throw new VntException("None of the game's archives holds .TXT scripts, so there is nothing to patch.");
    }

    /// <summary>
    /// The archive each patched script goes into: the one the game reads it from, a later archive winning, such as
    /// <c>LIBRAES_T.WAR</c> for some of a game's scripts and <c>LIBRAES_P1.WAR</c> for others.
    /// </summary>
    public IReadOnlyDictionary<string, string> AssignPatchArchives(string gameDirectory, IReadOnlyCollection<string> entryPaths)
    {
        var holders = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in FindArchives(gameDirectory, null))
        {
            try
            {
                using WarcReader reader = WarcReader.Open(path);
                foreach (WarcEntry entry in reader.WarcEntries)
                {
                    holders[GetOverrideKey(entry.Path)] = ArchiveName(path);
                }
            }
            catch (VntException)
            {
                // An archive vnt can't read holds nothing it unpacked.
            }
        }

        return entryPaths.Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(
            path => path,
            path => holders.TryGetValue(GetOverrideKey(path), out string? archive)
                ? archive
                : throw new VntException($"{path} isn't in any of the game's archives, so the patch has nowhere to put it."),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The engine finds files by name; archives have no folders.</summary>
    public string GetOverrideKey(string entryPath) => Path.GetFileName(entryPath).ToLowerInvariant();

    /// <summary>
    /// The interface pictures (dev-docs/games/libra.md, "Interface pictures"):
    /// <list type="bullet">
    /// <item><b>The data archive's <c>.S25</c> files,</b> the archive named like <c>BR_D.WAR</c>: the title screen, menus
    /// and their buttons, the save, load and settings screens, warnings, the credits, and the error screens the engine
    /// loads by itself.</item>
    /// <item><b>Any <c>.S25</c> the system scripts load by name,</b> such as <c>d\title2.s25</c>: the versions of those
    /// screens that a patch or an update archive adds. Libra's X-rated patch draws its title from <c>TITLE2.S25</c> in
    /// <c>LIBRAES_P1.WAR</c>, and BLOODY RONDO's update its dictionary from <c>WORDDIC2.S25</c> in
    /// <c>BR_U1.WAR</c>.</item>
    /// </list>
    /// The other archives hold story art: backgrounds, sprites, faces and event CGs. Left out: thumbnails of CGs,
    /// scenes and saves (<c>TH…</c>), the glyphs drawn for ruby and special characters (<c>RUBY</c>, <c>GAIJI…</c>), and
    /// plain fills (<c>…BLACK</c>, <c>…WHITE</c>, <c>DUMMY…</c>). Files from a folder can't be told apart, so none are
    /// offered.
    /// </summary>
    public bool IsUiImage(string? archivePath, string entryPath)
    {
        if (archivePath is null || !S25Images.CanHandle(entryPath))
        {
            return false;
        }

        string name = Path.GetFileNameWithoutExtension(entryPath);
        if (name.StartsWith("TH", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("GAIJI", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("DUMMY", StringComparison.OrdinalIgnoreCase)
            || name.Equals("RUBY", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("BLACK", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("WHITE", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return IsDataArchive(archivePath)
            || PicturesTheScriptsLoad(Path.GetDirectoryName(Path.GetFullPath(archivePath))!).Contains(Path.GetFileName(entryPath));
    }

    /// <summary>The <c>.S25</c> files each game folder's system scripts load, read once per folder.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlySet<string>> _scriptPictures =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The file names of the <c>.S25</c> pictures the game's <c>.SCN</c> system scripts load (see
    /// <see cref="ScnStrings.PictureNames"/>), from the archives the game reads them from.
    /// </summary>
    internal IReadOnlySet<string> PicturesTheScriptsLoad(string gameDirectory) =>
        _scriptPictures.GetOrAdd(gameDirectory, directory =>
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in FindArchives(directory, null))
            {
                try
                {
                    using IArchiveReader reader = Archive!.Open(path);
                    foreach (ArchiveEntry entry in reader.Entries.Where(e => IsSystemScript(e.Path)))
                    {
                        using var output = new MemoryStream();
                        reader.ExtractAsync(entry, output, CancellationToken.None).GetAwaiter().GetResult();
                        names.UnionWith(ScnStrings.PictureNames(output.ToArray()));
                    }
                }
                catch (Exception ex) when (ex is VntException or IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    // A script vnt can't read names no pictures; unpack reports the script itself.
                }
            }

            return names;
        });

    /// <summary>The <c>.S25</c> images: each frame is offered as a PNG.</summary>
    public IReadOnlyList<IImageContainerFormat> ImageContainers { get; } = [S25Images];

    private static S25Format S25Images { get; } = new();

    /// <summary>Whether the archive is the game's data archive, such as <c>BR_D.WAR</c> or <c>NUKITASHI_D.WAR</c>.</summary>
    internal static bool IsDataArchive(string archivePath) =>
        Path.GetFileNameWithoutExtension(ArchiveName(archivePath)).EndsWith("_D", StringComparison.OrdinalIgnoreCase);

    public bool IsReplaceable(string archivePath, string entryPath) => true;

    public string GetPatchEntryPath(string scriptPath) => Path.GetFileName(scriptPath);

    public Task<InspectionReport> InspectAsync(string gameDirectory, string? ownPatchFileName, CancellationToken cancellationToken) =>
        Task.FromResult(ShiinaRioInspector.Inspect(this, gameDirectory, _registry, cancellationToken));

    /// <summary>
    /// Translations are wrapped in columns with the engine's own row break (<c>_r</c>), and never drawn smaller: the
    /// format has no size code, so long ones are split into more messages instead. The window size in RIO.INI tells
    /// which of the two measured layouts the game has:
    /// <list type="bullet">
    /// <item>800×600 (the fifth test game, dev-docs/games/bloody-rondo.md): ＭＳ ゴシック, monospaced, broken by the engine
    /// after 57 columns; 3 rows. Rows of at most 48 columns.</item>
    /// <item>1280 wide (the sixth, dev-docs/games/libra.md): a proportional font the engine breaks at spaces after about 56
    /// characters; 4 rows, a 5th runs into the buttons. Rows of at most 52 columns, under the game's own, so it never
    /// breaks them again; 4 rows also stay under the length that crashes it (between 254 and 399 characters).</item>
    /// </list>
    /// <c>vnt repack --wrap-test</c> checks it for another game.
    /// </summary>
    public Task<WrapSettings?> SuggestWrapAsync(
        string gameDirectory, string projectDirectory, string? extractedFolder, CancellationToken cancellationToken)
    {
        (int columns, int rows) = Layout(RioIni.Load(gameDirectory));
        return Task.FromResult<WrapSettings?>(new WrapSettings { Mode = WrapMode.Fixed, Width = columns, MaxLines = rows });
    }

    /// <summary>The row width in columns (half-width characters) and the rows a message shows, for the game's window.</summary>
    internal static (int Columns, int Rows) Layout(RioIni? ini) =>
        ini?.WindowWidth >= WideWindow ? (WideRowColumns, WideMessageRows) : (RowColumns, MessageRows);

    /// <summary>Window widths from which the wide layout applies.</summary>
    public const int WideWindow = 1280;

    /// <summary>The engine's own row width in an 800×600 window, in columns (half-width characters).</summary>
    public const int RowColumns = 48;

    /// <summary>Rows an 800×600 message window shows; a fourth pushes the first out of sight.</summary>
    public const int MessageRows = 3;

    /// <summary>The row width in a 1280-wide window, in columns.</summary>
    public const int WideRowColumns = 52;

    /// <summary>Rows a 1280-wide message window shows.</summary>
    public const int WideMessageRows = 4;

    public IFontMetrics? LoadFont(string fileName, byte[] data) => null;

    /// <summary>
    /// Nothing to learn: patches store their scripts unencrypted. Checks extracted scripts against the archive index
    /// instead (see <see cref="ExtractedFiles"/>).
    /// </summary>
    public Task<PatchEncryptionResult?> LearnPatchEncryptionAsync(
        string gameDirectory, string? ownPatchFileName, string? extractedFolder, string projectDirectory, CancellationToken cancellationToken) =>
        Task.FromResult(extractedFolder is null ? null : ExtractedFiles.Check(this, gameDirectory, extractedFolder));

    /// <summary>The archive's own name, without the <c>.BAK</c> our install adds.</summary>
    public static string ArchiveName(string path)
    {
        string name = Path.GetFileName(path);
        return name.EndsWith(BackupSuffix, StringComparison.OrdinalIgnoreCase) ? name[..^BackupSuffix.Length] : name;
    }

    internal static bool IsStoryScript(string path) => path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);

    internal static bool IsSystemScript(string path) => path.EndsWith(".scn", StringComparison.OrdinalIgnoreCase);
}
