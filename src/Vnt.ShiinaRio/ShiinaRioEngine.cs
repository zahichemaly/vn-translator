using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Pipeline;
using Vnt.Core.Text;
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

    public IReadOnlyList<IScriptFormat> ScriptFormats { get; } = [new RioTxtScriptFormat()];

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

    /// <summary>The engine finds files by name; archives have no folders.</summary>
    public string GetOverrideKey(string entryPath) => Path.GetFileName(entryPath).ToLowerInvariant();

    public bool IsReplaceable(string archivePath, string entryPath) => true;

    public string GetPatchEntryPath(string scriptPath) => Path.GetFileName(scriptPath);

    public Task<InspectionReport> InspectAsync(string gameDirectory, string? ownPatchFileName, CancellationToken cancellationToken) =>
        Task.FromResult(ShiinaRioInspector.Inspect(this, gameDirectory, _registry, cancellationToken));

    /// <summary>
    /// The engine draws messages in ＭＳ ゴシック, which is monospaced, and breaks rows itself after 48 columns (24
    /// full-width characters); it shows 3 rows. So translations are wrapped in columns, at most 48 to a row, and
    /// never drawn smaller: the format has no size code, and long ones are split into more messages instead. Measured
    /// in the test game (dev-docs/TEST-GAME5.md); <c>vnt repack --wrap-test</c> checks it for another game.
    /// </summary>
    public Task<WrapSettings?> SuggestWrapAsync(
        string gameDirectory, string projectDirectory, string? extractedFolder, CancellationToken cancellationToken) =>
        Task.FromResult<WrapSettings?>(new WrapSettings { Mode = WrapMode.Fixed, Width = RowColumns, MaxLines = MessageRows });

    /// <summary>The engine's own row width, in columns (half-width characters).</summary>
    public const int RowColumns = 48;

    /// <summary>Rows a message window shows; a fourth pushes the first out of sight.</summary>
    public const int MessageRows = 3;

    public IFontMetrics? LoadFont(string fileName, byte[] data) => null;

    /// <summary>
    /// Nothing to learn: patches store their scripts unencrypted. Checks the extracted scripts against the archive
    /// index instead (see <see cref="ExtractedFiles"/>).
    /// </summary>
    public Task<PatchEncryptionResult?> LearnPatchEncryptionAsync(
        string gameDirectory, string? ownPatchFileName, string extractedFolder, string projectDirectory, CancellationToken cancellationToken) =>
        Task.FromResult(ExtractedFiles.Check(this, gameDirectory, extractedFolder));

    /// <summary>The archive's own name, without the <c>.BAK</c> our install adds.</summary>
    public static string ArchiveName(string path)
    {
        string name = Path.GetFileName(path);
        return name.EndsWith(BackupSuffix, StringComparison.OrdinalIgnoreCase) ? name[..^BackupSuffix.Length] : name;
    }

    internal static bool IsStoryScript(string path) => path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);

    internal static bool IsSystemScript(string path) => path.EndsWith(".scn", StringComparison.OrdinalIgnoreCase);
}
