using Vnt.Core.Projects;
using Vnt.Core.Storage;

namespace Vnt.Core.Pipeline;

public sealed record InstallResult(string GameDirectory, IReadOnlyList<string> Installed, IReadOnlyList<string> BackedUp);

public sealed record UninstallResult(string GameDirectory, IReadOnlyList<string> Removed, IReadOnlyList<string> Restored);

/// <summary>
/// <c>vnt install</c> and <c>vnt uninstall</c>. Only files recorded in project.json are ever removed from the
/// game folder, and any game file they replaced is backed up first and put back afterwards.
/// </summary>
public static class Installer
{
    public static async Task<InstallResult> InstallAsync(Project project, CancellationToken cancellationToken)
    {
        string? patchFileName = project.Config.PatchFileName;
        string? built = patchFileName is null ? null : Path.Combine(project.BuildDirectory, patchFileName);
        if (patchFileName is null || built is null || !File.Exists(built))
        {
            throw new VntException("No patch has been built yet. Run 'vnt repack' first.");
        }

        RequirePlainFileName(project, patchFileName);
        string gameDirectory = RequireGameDirectory(project);

        // Anything installed under another name earlier is removed first.
        IReadOnlyList<InstalledFile> previous = project.Config.Installed?.Files ?? Array.Empty<InstalledFile>();
        foreach (InstalledFile old in previous.Where(f => !SameName(f.FileName, patchFileName)))
        {
            Remove(project, gameDirectory, old, [], []);
        }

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
        return new InstallResult(gameDirectory, [patchFileName], backedUp);
    }

    public static async Task<UninstallResult> UninstallAsync(Project project, CancellationToken cancellationToken)
    {
        InstallRecord record = project.Config.Installed
            ?? throw new VntException("Nothing is installed for this project.");
        string gameDirectory = RequireGameDirectory(project);

        var removed = new List<string>();
        var restored = new List<string>();
        foreach (InstalledFile file in record.Files)
        {
            Remove(project, gameDirectory, file, removed, restored);
        }

        await project.UpdateAsync(c => c with { Installed = null }, cancellationToken);
        return new UninstallResult(gameDirectory, removed, restored);
    }

    private static void Remove(Project project, string gameDirectory, InstalledFile file, List<string> removed, List<string> restored)
    {
        RequirePlainFileName(project, file.FileName);
        string target = Path.Combine(gameDirectory, file.FileName);
        if (File.Exists(target))
        {
            File.Delete(target);
            removed.Add(file.FileName);
        }

        if (file.BackupFileName is { } backupName)
        {
            RequirePlainFileName(project, backupName);
            string backupPath = Path.Combine(project.BackupDirectory, backupName);
            if (File.Exists(backupPath))
            {
                File.Move(backupPath, target);
                restored.Add(file.FileName);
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
}
