using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Text;
using Vnt.ShiinaRio.Txt;
using Vnt.ShiinaRio.Warc;

namespace Vnt.ShiinaRio;

/// <summary>
/// Shiina Rio (椎名里緒): detection from RIO.INI, WARC archives, the inspect report and the story's Shift-JIS
/// <c>.TXT</c> scripts (<see cref="RioTxtScriptFormat"/>). Building patches comes in a later milestone
/// (dev-docs/PHASE-8-SHIINA-RIO.md).
/// </summary>
public sealed class ShiinaRioEngine : IEngine
{
    private const string ArchiveExtension = ".war";

    /// <summary>Installing renames the game's archive to this name plus <c>.BAK</c>; it holds the original.</summary>
    public const string BackupSuffix = ".BAK";

    private readonly Func<string?, RegisteredInstall?> _registry;

    public ShiinaRioEngine()
        : this(RegisteredInstall.Read)
    {
    }

    /// <param name="registry">Reads the registry key RIO.INI names; tests pass their own.</param>
    internal ShiinaRioEngine(Func<string?, RegisteredInstall?> registry)
    {
        _registry = registry;
    }

    public string Id => "shiinario";

    public string DisplayName => "Shiina Rio";

    public IArchiveFormat? Archive { get; } = new WarcArchiveFormat();

    public IReadOnlyList<IScriptFormat> ScriptFormats { get; } = [new RioTxtScriptFormat()];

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

    /// <summary>Not detected yet: the game's layout (48 columns, 3 rows) is known from the test game only.</summary>
    public Task<WrapSettings?> SuggestWrapAsync(
        string gameDirectory, string projectDirectory, string? extractedFolder, CancellationToken cancellationToken) =>
        Task.FromResult<WrapSettings?>(null);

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
