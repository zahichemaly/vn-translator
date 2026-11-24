using Vnt.Core.Engines;
using Vnt.Core.Projects;
using Vnt.Core.Storage;

namespace Vnt.Core.Pipeline;

/// <param name="BackedUp">Game files with the patch's name, copied to the project's backup folder first.</param>
/// <param name="RenamedToBak">Game archives the patch replaces, renamed to <c>NAME.BAK</c> in the game folder.</param>
/// <param name="KeptBak"><c>NAME.BAK</c> files already in the game folder, kept as they are.</param>
public sealed record InstallResult(
    string GameDirectory,
    IReadOnlyList<string> Installed,
    IReadOnlyList<string> BackedUp,
    IReadOnlyList<string> RenamedToBak,
    IReadOnlyList<string> KeptBak);

/// <param name="RestoredFromBak">Game archives put back from their <c>NAME.BAK</c>, replacing the patch.</param>
/// <param name="LeftAlone">Replaced archives with no <c>NAME.BAK</c> to put back, left as they are.</param>
public sealed record UninstallResult(
    string GameDirectory,
    IReadOnlyList<string> Removed,
    IReadOnlyList<string> Restored,
    IReadOnlyList<string> RestoredFromBak,
    IReadOnlyList<string> LeftAlone);

/// <summary>
/// <c>vnt install</c> and <c>vnt uninstall</c>. Only files recorded in project.json are ever removed from the
/// game folder, and any game file they replaced is kept and put back afterwards:
/// <list type="bullet">
/// <item>A patch that is a new archive (<see cref="PatchKind.NewArchive"/>) is copied in; a game file with its name is
/// backed up in the project's backup folder.</item>
/// <item>A patch that replaces an archive (<see cref="PatchKind.ReplacesArchive"/>) is moved in, after the game's
/// archive is renamed to <c>NAME.BAK</c>. A <c>NAME.BAK</c> already there, from an earlier install, is kept: it holds
/// the original.</item>
/// </list>
/// </summary>
public static class Installer
{
    /// <summary>Added to the name of a game archive that a patch replaces.</summary>
    public const string BakSuffix = ".BAK";

    /// <summary>
    /// The original of an archive a patch replaces: <c>NAME.BAK</c> when installing renamed it, otherwise the archive
    /// itself.
    /// </summary>
    public static string FindOriginal(string gameDirectory, string fileName)
    {
        string bak = Path.Combine(gameDirectory, fileName + BakSuffix);
        if (File.Exists(bak))
        {
            return bak;
        }

        string file = Path.Combine(gameDirectory, fileName);
        return File.Exists(file)
            ? file
            : throw new VntException(
                $"{fileName} isn't in {gameDirectory}, so the patch has no original to build on. If the game moved, " +
                "run 'vnt config game <path>'.");
    }

    public static async Task<InstallResult> InstallAsync(Project project, IEngine engine, CancellationToken cancellationToken)
    {
        if (engine.Patch == PatchKind.ReplacesArchive)
        {
            return await ReplaceArchivesAsync(project, engine, cancellationToken);
        }

        string? patchFileName = project.Config.PatchFileName;
        string? built = patchFileName is null ? null : Path.Combine(project.BuildDirectory, patchFileName);
        if (patchFileName is null || built is null || !File.Exists(built))
        {
            throw new VntException("No patch has been built yet. Run 'vnt repack' first.");
        }

        RequirePlainFileName(project, patchFileName);
        string gameDirectory = RequireGameDirectory(project);
        if (engine.CheckGameFolder(gameDirectory) is { } problem)
        {
            throw new VntException(problem);
        }

        // Anything installed under another name earlier is removed first.
        IReadOnlyList<InstalledFile> previous = project.Config.Installed?.Files ?? Array.Empty<InstalledFile>();
        foreach (InstalledFile old in previous.Where(f => !SameName(f.FileName, patchFileName)))
        {
            Remove(project, gameDirectory, old, new UninstallLists());
        }

        return await AddArchiveAsync(project, gameDirectory, patchFileName, built, previous, cancellationToken);
    }

    public static async Task<UninstallResult> UninstallAsync(Project project, CancellationToken cancellationToken)
    {
        InstallRecord record = project.Config.Installed
            ?? throw new VntException("Nothing is installed for this project.");
        string gameDirectory = RequireGameDirectory(project);

        var lists = new UninstallLists();
        foreach (InstalledFile file in record.Files)
        {
            Remove(project, gameDirectory, file, lists);
        }

        await project.UpdateAsync(c => c with { Installed = null }, cancellationToken);
        return new UninstallResult(gameDirectory, lists.Removed, lists.Restored, lists.RestoredFromBak, lists.LeftAlone);
    }

    private static async Task<InstallResult> AddArchiveAsync(
        Project project, string gameDirectory, string patchFileName, string built, IReadOnlyList<InstalledFile> previous,
        CancellationToken cancellationToken)
    {
        InstalledFile? earlier = previous.FirstOrDefault(f => SameName(f.FileName, patchFileName));
        string? backup = earlier?.BackupFileName;
        var backedUp = new List<string>();
        string target = Path.Combine(gameDirectory, patchFileName);
        if (earlier is null && File.Exists(target))
        {
            Directory.CreateDirectory(project.BackupDirectory);
            File.Copy(target, Path.Combine(project.BackupDirectory, patchFileName), overwrite: true);
            backup = patchFileName;
            backedUp.Add(patchFileName);
        }

        File.Copy(built, target, overwrite: true);
        var record = new InstallRecord(DateTimeOffset.UtcNow, [new InstalledFile(patchFileName, backup)]);
        await project.UpdateAsync(c => c with { Installed = record }, cancellationToken);
        return new InstallResult(gameDirectory, [patchFileName], backedUp, [], []);
    }

    /// <summary>
    /// Installs every archive the last repack built (<see cref="ProjectConfig.ReplacedArchives"/>), each replacing the
    /// game's archive of that name. Archives an earlier install replaced but this patch doesn't are put back first.
    /// The record always lists what is installed, even when an archive fails halfway.
    /// </summary>
    private static async Task<InstallResult> ReplaceArchivesAsync(Project project, IEngine engine, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> names = project.Config.ReplacedArchives();
        if (names.Count == 0 || names.Any(n => !File.Exists(Path.Combine(project.BuildDirectory, n))))
        {
            throw new VntException("No patch has been built yet. Run 'vnt repack' first.");
        }

        foreach (string name in names)
        {
            RequirePlainFileName(project, name);
        }

        string gameDirectory = RequireGameDirectory(project);
        if (engine.CheckGameFolder(gameDirectory) is { } problem)
        {
            throw new VntException(problem);
        }

        IReadOnlyList<InstalledFile> previous = project.Config.Installed?.Files ?? Array.Empty<InstalledFile>();
        foreach (InstalledFile old in previous.Where(f => !names.Contains(f.FileName, StringComparer.OrdinalIgnoreCase)))
        {
            Remove(project, gameDirectory, old, new UninstallLists());
        }

        // Archives still installed from before stay in the record until their new version is in.
        var installed = previous.Where(f => names.Contains(f.FileName, StringComparer.OrdinalIgnoreCase))
            .ToDictionary(f => f.FileName, StringComparer.OrdinalIgnoreCase);
        var renamed = new List<string>();
        var kept = new List<string>();
        try
        {
            foreach (string name in names)
            {
                installed[name] = ReplaceArchive(gameDirectory, name, Path.Combine(project.BuildDirectory, name), renamed, kept);
            }
        }
        finally
        {
            InstallRecord? record = installed.Count == 0 ? null : new InstallRecord(DateTimeOffset.UtcNow, [.. installed.Values]);
            await project.UpdateAsync(c => c with { Installed = record }, cancellationToken);
        }

        return new InstallResult(gameDirectory, names, [], renamed, kept);
    }

    /// <summary>
    /// Replaces one game archive with the built patch, renaming the original to <c>NAME.BAK</c> unless an earlier
    /// install already did.
    /// </summary>
    private static InstalledFile ReplaceArchive(string gameDirectory, string name, string built, List<string> renamed, List<string> kept)
    {
        string target = Path.Combine(gameDirectory, name);
        string bakName = name + BakSuffix;
        string bak = Path.Combine(gameDirectory, bakName);
        if (!File.Exists(target) && !File.Exists(bak))
        {
            throw new VntException(
                $"Neither {name} nor {bakName} is in {gameDirectory}, so the patch has nothing to replace. " +
                "Check the game folder with 'vnt inspect'.");
        }

        bool madeBak = !File.Exists(bak);
        if (madeBak)
        {
            File.Move(target, bak);
        }

        try
        {
            MoveInto(built, target);
        }
        catch
        {
            if (madeBak)
            {
                File.Move(bak, target, overwrite: true); // Never leave the game without the file.
            }

            throw;
        }

        (madeBak ? renamed : kept).Add(madeBak ? name : bakName);
        return new InstalledFile(name, bakName, BackupInGameFolder: true);
    }

    /// <summary>
    /// Moves the built patch into place: copied next to the target first, so replacing the target is one rename,
    /// then deleted from the build folder.
    /// </summary>
    private static void MoveInto(string built, string target)
    {
        string temporary = target + ".vnt-new";
        File.Copy(built, temporary, overwrite: true);
        try
        {
            File.Move(temporary, target, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }

        File.Delete(built);
    }

    private static void Remove(Project project, string gameDirectory, InstalledFile file, UninstallLists lists)
    {
        RequirePlainFileName(project, file.FileName);
        string target = Path.Combine(gameDirectory, file.FileName);
        if (file.BackupInGameFolder)
        {
            string bakName = file.BackupFileName ?? file.FileName + BakSuffix;
            RequirePlainFileName(project, bakName);
            string bak = Path.Combine(gameDirectory, bakName);
            if (File.Exists(bak))
            {
                File.Move(bak, target, overwrite: true);
                lists.RestoredFromBak.Add(file.FileName);
            }
            else
            {
                lists.LeftAlone.Add(file.FileName); // It may be the original: never delete it.
            }

            return;
        }

        if (File.Exists(target))
        {
            File.Delete(target);
            lists.Removed.Add(file.FileName);
        }

        if (file.BackupFileName is { } backupName)
        {
            RequirePlainFileName(project, backupName);
            string backupPath = Path.Combine(project.BackupDirectory, backupName);
            if (File.Exists(backupPath))
            {
                File.Move(backupPath, target);
                lists.Restored.Add(file.FileName);
            }
        }
    }

    private static string RequireGameDirectory(Project project)
    {
        string gameDirectory = project.Config.GameDirectory;
        return Directory.Exists(gameDirectory)
            ? gameDirectory
            : throw new VntException(
                $"The game folder wasn't found: {gameDirectory}. If the game moved, run 'vnt config game <path>'.");
    }

    private static void RequirePlainFileName(Project project, string name)
    {
        if (!SafePaths.IsPlainFileName(name))
        {
            throw new VntException($"'{name}' in {project.ConfigPath} isn't a plain file name, so it won't be touched.");
        }
    }

    private static bool SameName(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private sealed class UninstallLists
    {
        public List<string> Removed { get; } = [];

        public List<string> Restored { get; } = [];

        public List<string> RestoredFromBak { get; } = [];

        public List<string> LeftAlone { get; } = [];
    }
}
