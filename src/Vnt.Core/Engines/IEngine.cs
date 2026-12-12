using Vnt.Core.Text;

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

    /// <summary>
    /// A file name for our patch archive: one the game loads after all its own archives, e.g. <c>patch2.xp3</c>, or, for
    /// engines whose patch replaces an archive (<see cref="Patch"/>), the archive it replaces, e.g. <c>BR_T.WAR</c>.
    /// </summary>
    string ChoosePatchFileName(string gameDirectory);

    /// <summary>How the engine's patches reach the game.</summary>
    PatchKind Patch => PatchKind.NewArchive;

    /// <summary>
    /// For engines whose patch replaces archives (<see cref="Patch"/>): the game archive each patched file goes into,
    /// by entry path. That's the archive the game reads the file from, so a patch may replace several. The default
    /// puts every file into <see cref="ChoosePatchFileName"/>.
    /// </summary>
    IReadOnlyDictionary<string, string> AssignPatchArchives(string gameDirectory, IReadOnlyCollection<string> entryPaths)
    {
        string archive = ChoosePatchFileName(gameDirectory);
        return entryPaths.Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(path => path, _ => archive, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Why a patch installed in this folder wouldn't reach the game, such as a game that reads its files from another
    /// install; null when it would. <c>init</c> warns with it and <c>install</c> refuses.
    /// </summary>
    string? CheckGameFolder(string gameDirectory) => null;

    /// <summary>Archive entries with the same key replace each other; the entry from the later archive wins.</summary>
    string GetOverrideKey(string entryPath);

    /// <summary>
    /// Whether entries in later archives can replace this one. For example, KiriKiri finds files at the root of
    /// data.xp3 before it searches patch archives, so those can't be replaced.
    /// </summary>
    bool IsReplaceable(string archivePath, string entryPath);

    /// <summary>Where a patched script or image (its path in <c>raw/</c>) goes inside our patch archive.</summary>
    string GetPatchEntryPath(string scriptPath);

    /// <summary>
    /// Files every patch carries besides the translated scripts and images, such as settings the game needs to draw
    /// English well (SystemNNN's letter spacing). Their paths are patch entry paths (<see cref="GetPatchEntryPath"/>).
    /// Empty for most engines.
    /// </summary>
    IReadOnlyList<PatchSetting> PatchSettings(string gameDirectory, GameProfile profile) => [];

    /// <summary>
    /// The scripts in the order the game plays them, as paths in <c>raw/</c>, when the game lists that order (SystemNNN's
    /// <c>spt/project.xtx</c>). Test patches go into the first of them that has enough dialogue, so a new game shows
    /// them. Empty when the game doesn't list it: test patches then take the first story script by name.
    /// </summary>
    IReadOnlyList<string> PlayOrder(string gameDirectory) => [];

    /// <summary>
    /// Whether an image belongs to the game's interface (title screen, buttons, menus, dialogs), where text a
    /// translation should replace may be drawn. <c>unpack</c> extracts these for editing; story art isn't. Only
    /// formats people can edit count (see <see cref="Images.ImageInfo"/>).
    /// </summary>
    /// <param name="archivePath">
    /// The archive where the game first has a file of this name, or null for files from a folder. A patch archive
    /// may store art at its root, so the first copy tells where the file belongs.
    /// </param>
    /// <param name="entryPath">The file's path in that archive.</param>
    bool IsUiImage(string? archivePath, string entryPath) => false;

    /// <summary>
    /// The engine's own image formats, such as Shiina Rio's <c>.S25</c>. An interface image (<see cref="IsUiImage"/>)
    /// in one of them is offered as one PNG per picture it holds, and edited pictures are written back into a copy of
    /// the file. Images in formats ordinary editors open (PNG, JPEG, BMP) are offered as they are.
    /// </summary>
    IReadOnlyList<Images.IImageContainerFormat> ImageContainers => [];

    /// <summary>
    /// A report for <c>vnt inspect</c>: the game's archives, signs of encryption, script formats and anything
    /// else that decides how the game can be translated.
    /// </summary>
    Task<InspectionReport> InspectAsync(string gameDirectory, string? ownPatchFileName, CancellationToken cancellationToken);

    /// <summary>The report for a project's game, read with the keys the project keeps for encrypted archives.</summary>
    Task<InspectionReport> InspectAsync(
        string gameDirectory, string? ownPatchFileName, string projectDirectory, CancellationToken cancellationToken) =>
        InspectAsync(gameDirectory, ownPatchFileName, cancellationToken);

    /// <summary>
    /// For games whose archives are encrypted with keys the engine can work out from the game's own files, such as
    /// KiriKiri's cxdec: what to tell the user before <c>unpack</c> asks to work them out. Null when nothing is
    /// needed: the archives aren't encrypted that way, or the project already has their keys.
    /// </summary>
    Task<string?> CheckArchiveKeysAsync(
        string gameDirectory, string? ownPatchFileName, string projectDirectory, CancellationToken cancellationToken) =>
        Task.FromResult<string?>(null);

    /// <summary>
    /// Works out the keys <see cref="CheckArchiveKeysAsync"/> reported and keeps them in the project folder, where
    /// <see cref="IArchiveFormat.Open(string, string)"/> and <see cref="IArchiveFormat.BuildAsync"/> find them.
    /// Returns what to tell the user. Throws a <see cref="VntException"/> when they can't be worked out.
    /// </summary>
    Task<string> FindArchiveKeysAsync(
        string gameDirectory, string? ownPatchFileName, string projectDirectory, CancellationToken cancellationToken) =>
        throw new VntException($"{DisplayName} archives have no keys vnt can work out.");

    /// <summary>
    /// Word-wrap settings detected from the game, or null when they can't be. May copy the game's font file into
    /// the project folder, which the settings then point to.
    /// </summary>
    /// <param name="extractedFolder">
    /// Files extracted from the game by another tool, read instead of the archives' copies (for games whose
    /// archives can't be read).
    /// </param>
    Task<WrapSettings?> SuggestWrapAsync(
        string gameDirectory, string projectDirectory, string? extractedFolder, CancellationToken cancellationToken);

    /// <summary>Reads a font in a format specific to this engine, or returns null to fall back to TrueType/OpenType.</summary>
    IFontMetrics? LoadFont(string fileName, byte[] data);

    /// <summary>
    /// For games whose archives are encrypted, run after every <c>unpack</c>: saves what
    /// <see cref="IArchiveFormat.BuildAsync"/> needs to encrypt our patch the same way, so the game reads it
    /// correctly. The engine may know the game's keys, or learn them by comparing files extracted by another tool with
    /// the archives. Returns null when there's nothing to do, for example because the archives aren't encrypted.
    /// </summary>
    /// <param name="extractedFolder">The files another tool extracted, or null when <c>unpack</c> read the archives.</param>
    Task<PatchEncryptionResult?> LearnPatchEncryptionAsync(
        string gameDirectory, string? ownPatchFileName, string? extractedFolder, string projectDirectory, CancellationToken cancellationToken);
}

/// <summary>How an engine's patch reaches the game.</summary>
public enum PatchKind
{
    /// <summary>
    /// A new archive the game loads after its own, such as KiriKiri's <c>patch2.xp3</c>. A game file that happens to
    /// have its name is backed up in the project's backup folder.
    /// </summary>
    NewArchive,

    /// <summary>
    /// A copy of one of the game's archives with the translated scripts swapped in, such as Shiina Rio's
    /// <c>BR_T.WAR</c>. It's built from the original. Installing renames the original to <c>NAME.BAK</c> in the
    /// game folder, or keeps a <c>.BAK</c> already there, and moves the patch in; uninstalling renames it back.
    /// While installed, the engine reads the original from the <c>.BAK</c>. For an engine whose files are loose, such
    /// as SystemNNN, each patched file replaces itself, named by its path in the game folder (<c>spt/a01.spt</c>).
    /// </summary>
    ReplacesArchive,
}

/// <summary>A file a patch always carries (<see cref="IEngine.PatchSettings"/>).</summary>
/// <param name="Path">Its path in the patch, such as <c>init2/printmessage.fxf</c>.</param>
/// <param name="Data">Its contents.</param>
public sealed record PatchSetting(string Path, byte[] Data);

/// <summary>What <see cref="IEngine.LearnPatchEncryptionAsync"/> found.</summary>
/// <param name="Ready">The patch will be encrypted to match the game.</param>
/// <param name="Message">What to tell the user: how the patch will be encrypted, or why it can't be.</param>
public sealed record PatchEncryptionResult(bool Ready, string Message);
