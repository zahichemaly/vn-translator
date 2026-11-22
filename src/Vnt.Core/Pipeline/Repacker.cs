using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;

namespace Vnt.Core.Pipeline;

/// <param name="WrapTest">Build a calibration patch instead: a ruler and a wrapped sample replace the first lines of the first script.</param>
public sealed record RepackOptions(bool WrapTest = false);

/// <param name="PatchPath">The built patch archive in the project's <c>build/</c> folder.</param>
/// <param name="ScriptCount">Scripts put into the patch.</param>
/// <param name="LineCount">Translated lines in those scripts.</param>
/// <param name="NameCount">Translated speaker names applied.</param>
/// <param name="WrapTest">Set for a calibration patch.</param>
public sealed record RepackResult(string PatchPath, int ScriptCount, int LineCount, int NameCount, WrapTestInfo? WrapTest = null);

/// <param name="Script">The script whose first lines were replaced.</param>
/// <param name="DigitWidth">Width of one ruler digit: pixels in proportional mode, columns otherwise.</param>
public sealed record WrapTestInfo(string Script, WrapSettings Settings, double DigitWidth);

/// <summary>
/// <c>vnt repack</c>: puts the imported translations and speaker names into copies of the original scripts, wraps
/// lines to fit the message window, and builds the patch archive. Only scripts that change go into the patch.
/// </summary>
public sealed class Repacker
{
    private const string Ruler = "1234567890";

    private const string WrapSample =
        "This line shows how vnt wraps English text with the current settings. Words should never be split, " +
        "and each line should end close to the right edge of the window without running past it. If lines stop " +
        "well before the edge, increase wrap.width; if words run off the edge, decrease it.";

    private readonly EngineRegistry _engines;

    public Repacker(EngineRegistry engines)
    {
        _engines = engines;
    }

    public Task<RepackResult> RunAsync(Project project, CancellationToken cancellationToken) =>
        RunAsync(project, new RepackOptions(), cancellationToken);

    public async Task<RepackResult> RunAsync(Project project, RepackOptions options, CancellationToken cancellationToken)
    {
        IEngine engine = _engines.Get(project.Config.Engine);
        IArchiveFormat archive = engine.Archive
            ?? throw new VntException($"Building {engine.DisplayName} archives isn't implemented yet.");

        var stores = new List<(StoreFile Store, string Script)>();
        foreach (string storePath in ScriptFiles.Enumerate(project.StoreDirectory))
        {
            StoreFile store = await JsonFiles.ReadAsync(storePath, VntJson.Context.StoreFile, cancellationToken);
            string script = SafePaths.Normalize(store.Script)
                ?? throw new VntException($"{storePath} names an invalid script path '{store.Script}'.");
            stores.Add((store, script));
        }

        WrapSettings wrap = project.Config.Wrap ?? new WrapSettings();
        ITextMeasurer? measurer = wrap.Mode == WrapMode.Off ? null : wrap.CreateMeasurer(project.Root, engine.LoadFont);

        Dictionary<string, string> names = options.WrapTest
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : await LoadNamesAsync(project, cancellationToken);
        WrapTestInfo? testInfo = null;
        var work = new List<(StoreFile Store, string Script, Dictionary<string, string> Translations)>();

        if (options.WrapTest)
        {
            (StoreFile store, string script) = stores.FirstOrDefault(s => s.Store.Units.Count(u => u.Kind == TextKind.Dialogue) >= 3);
            if (store is null)
            {
                throw new VntException("No script has three dialogue lines to use for the word-wrap test. Run 'vnt unpack' first.");
            }

            List<TextUnit> lines = store.Units.Where(u => u.Kind == TextKind.Dialogue).Take(3).ToList();
            string Wrapped(string text) => measurer is null ? text : WordWrapper.Wrap(text, wrap.Width, measurer);
            work.Add((store, script, new Dictionary<string, string>(StringComparer.Ordinal)
            {
                // The ruler stays unwrapped: the point is to see where the game itself breaks it.
                [lines[0].Id] = string.Concat(Enumerable.Repeat(Ruler, 10)),
                [lines[1].Id] = Wrapped(WrapSample),
                [lines[2].Id] = Wrapped("End of the word-wrap test. Run 'vnt repack' again to build the real patch."),
            }));
            testInfo = new WrapTestInfo(script, wrap, measurer?.Width('0') ?? 1);
        }
        else
        {
            foreach ((StoreFile store, string script) in stores)
            {
                Dictionary<string, string> translations = store.Units
                    .Where(u => u.IsTranslated)
                    .ToDictionary(
                        u => u.Id,
                        u => measurer is not null && wrap.Applies(u.Kind) ? WordWrapper.Wrap(u.Translation, wrap.Width, measurer) : u.Translation,
                        StringComparer.Ordinal);
                bool hasNames = names.Count > 0 && store.Units.Any(u => u.Speaker is { } speaker && names.ContainsKey(speaker));
                if (translations.Count > 0 || hasNames)
                {
                    work.Add((store, script, translations));
                }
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
        int lineCount = 0;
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

            byte[] patched = format.Inject(
                script, await File.ReadAllBytesAsync(rawPath, cancellationToken), new PatchContent(translations, names), profile);
            string target = SafePaths.Combine(filesDirectory, script);
            FileSystem.EnsureParentDirectory(target);
            await File.WriteAllBytesAsync(target, patched, cancellationToken);

            packFiles.Add(new PackFile(entryPath, target));
            lineCount += translations.Count;
        }

        string patchPath = Path.Combine(project.BuildDirectory, patchFileName);
        await archive.BuildAsync(patchPath, packFiles, cancellationToken);
        return new RepackResult(patchPath, packFiles.Count, lineCount, names.Count, testInfo);
    }

    private static async Task<Dictionary<string, string>> LoadNamesAsync(Project project, CancellationToken cancellationToken)
    {
        string path = Path.Combine(project.StoreDirectory, NamesFile.FileName);
        return File.Exists(path)
            ? (await JsonFiles.ReadAsync(path, VntJson.Context.NamesFile, cancellationToken)).Translations()
            : new Dictionary<string, string>(StringComparer.Ordinal);
    }
}
