using Vnt.Core.Engines;
using Vnt.Core.Projects;
using Vnt.Core.Storage;

namespace Vnt.Core.Pipeline;

/// <param name="PatchPath">The built patch archive in the project's <c>build/</c> folder.</param>
/// <param name="ScriptCount">Scripts put into the patch.</param>
/// <param name="LineCount">Translated lines in those scripts.</param>
public sealed record RepackResult(string PatchPath, int ScriptCount, int LineCount);

/// <summary>
/// <c>vnt repack</c>: puts the imported translations into copies of the original scripts and builds the patch
/// archive from them. Only scripts with at least one translation go into the patch.
/// </summary>
public sealed class Repacker
{
    private readonly EngineRegistry _engines;

    public Repacker(EngineRegistry engines)
    {
        _engines = engines;
    }

    public async Task<RepackResult> RunAsync(Project project, CancellationToken cancellationToken)
    {
        IEngine engine = _engines.Get(project.Config.Engine);
        IArchiveFormat archive = engine.Archive
            ?? throw new VntException($"Building {engine.DisplayName} archives isn't implemented yet.");

        var work = new List<(StoreFile Store, string Script, Dictionary<string, string> Translations)>();
        foreach (string storePath in ScriptFiles.Enumerate(project.StoreDirectory))
        {
            StoreFile store = await JsonFiles.ReadAsync(storePath, VntJson.Context.StoreFile, cancellationToken);
            Dictionary<string, string> translations = store.Units
                .Where(u => u.IsTranslated)
                .ToDictionary(u => u.Id, u => u.Translation, StringComparer.Ordinal);
            if (translations.Count > 0)
            {
                string script = SafePaths.Normalize(store.Script)
                    ?? throw new VntException($"{storePath} names an invalid script path '{store.Script}'.");
                work.Add((store, script, translations));
            }
        }

        if (work.Count == 0)
        {
            throw new VntException("Nothing to repack: no translations have been imported yet. Run 'vnt import' first.");
        }

        string patchFileName = project.Config.PatchFileName ?? engine.ChoosePatchFileName(project.Config.GameDirectory);
        if (!SafePaths.IsPlainFileName(patchFileName))
        {
            throw new VntException($"'{patchFileName}' isn't a valid patch file name. Check patchFileName in {project.ConfigPath}.");
        }

        if (project.Config.PatchFileName is null)
        {
            await project.UpdateAsync(c => c with { PatchFileName = patchFileName }, cancellationToken);
        }

        string filesDirectory = Path.Combine(project.BuildDirectory, "files");
        FileSystem.DeleteDirectory(filesDirectory);

        GameProfile profile = project.Profile;
        var packFiles = new List<PackFile>(work.Count);
        var entryOwners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int lines = 0;
        foreach ((StoreFile store, string script, Dictionary<string, string> translations) in work)
        {
            string entryPath = engine.GetPatchEntryPath(script);
            if (!entryOwners.TryAdd(entryPath, script))
            {
                throw new VntException(
                    $"{entryOwners[entryPath]} and {script} would both be stored as '{entryPath}' in the patch, " +
                    "so one would hide the other in the game.");
            }

            IScriptFormat format = engine.ScriptFormats.FirstOrDefault(f => f.Id == store.Format)
                ?? throw new VntException($"{script} uses the '{store.Format}' format, which this version of vnt can't write.");

            string rawPath = SafePaths.Combine(project.RawDirectory, script);
            if (!File.Exists(rawPath))
            {
                throw new VntException($"The original {script} is missing from {project.RawDirectory}. Run 'vnt unpack' again.");
            }

            byte[] patched = format.Inject(script, await File.ReadAllBytesAsync(rawPath, cancellationToken), translations, profile);
            string target = SafePaths.Combine(filesDirectory, script);
            FileSystem.EnsureParentDirectory(target);
            await File.WriteAllBytesAsync(target, patched, cancellationToken);

            packFiles.Add(new PackFile(entryPath, target));
            lines += translations.Count;
        }

        string patchPath = Path.Combine(project.BuildDirectory, patchFileName);
        await archive.BuildAsync(patchPath, packFiles, cancellationToken);
        return new RepackResult(patchPath, packFiles.Count, lines);
    }
}
