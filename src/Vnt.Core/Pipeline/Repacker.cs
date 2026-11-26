using Vnt.Core.Engines;
using Vnt.Core.Images;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;

namespace Vnt.Core.Pipeline;

/// <param name="WrapTest">Build a calibration patch instead: a ruler and a wrapped sample replace the first lines of a script.</param>
/// <param name="WrapTestScript">The script for the wrap test; by default the first story script (one with speakers).</param>
public sealed record RepackOptions(bool WrapTest = false, string? WrapTestScript = null);

/// <param name="PatchPaths">
/// The built patch archives in the project's <c>build/</c> folder: one, or for engines whose patch replaces
/// archives, one per game archive it replaces.
/// </param>
/// <param name="ScriptCount">Scripts put into the patch.</param>
/// <param name="LineCount">Translated lines in those scripts.</param>
/// <param name="NameCount">Translated speaker names applied.</param>
/// <param name="WrapTest">Set for a calibration patch.</param>
/// <param name="Encryption">How the patch was encrypted to match the game, or null when it wasn't.</param>
/// <param name="ShrunkLines">Lines drawn smaller to fit the message window.</param>
/// <param name="SmallestScale">The smallest size used for those lines, in percent.</param>
/// <param name="SplitLines">Lines too long for the message window, split into several messages.</param>
/// <param name="ImageCount">Edited interface images put into the patch.</param>
/// <param name="NameTables">
/// Tables the game looks speakers up in by name (see <see cref="IScriptFormat.IsNameTable"/>) that took translated
/// names, by path.
/// </param>
public sealed record RepackResult(
    IReadOnlyList<string> PatchPaths, int ScriptCount, int LineCount, int NameCount, WrapTestInfo? WrapTest = null,
    string? Encryption = null, int ShrunkLines = 0, int SmallestScale = 100, int SplitLines = 0, int ImageCount = 0,
    IReadOnlyList<string>? NameTables = null)
{
    /// <summary>The first built patch archive (the only one, except when a patch replaces several archives).</summary>
    public string PatchPath => PatchPaths[0];
}

/// <param name="Script">The script whose first lines were replaced.</param>
/// <param name="DigitWidth">Width of one ruler digit: pixels in proportional mode, columns otherwise.</param>
/// <param name="ShrinkScale">The size of the third test line, too long for the window and drawn smaller; null when lines don't shrink.</param>
public sealed record WrapTestInfo(string Script, WrapSettings Settings, double DigitWidth, int? ShrinkScale = null);

/// <summary>
/// <c>vnt repack</c>: puts the imported translations and speaker names into copies of the original scripts, wraps
/// lines to fit the message window, and builds the patch archive. Only scripts that change go into the patch, with
/// the edited interface images imported into <c>store/images</c>.
/// </summary>
public sealed class Repacker
{
    private const string Ruler = "1234567890";

    private const string WrapSample =
        "This line shows how vnt wraps English text with the current settings. Words should never be split, " +
        "and each line should end close to the right edge of the window without running past it. If lines stop " +
        "well before the edge, increase wrap.width; if words run off the edge, decrease it.";

    private const string ShrinkSample =
        "This line is too long for the window at the normal size, so vnt draws it smaller to keep it inside the " +
        "window instead of letting it run past the bottom edge and over the buttons.";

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
        TextFitter? fitter = wrap.Mode == WrapMode.Off ? null : new TextFitter(wrap, project.Root, engine.LoadFont);
        int shrunk = 0, smallestScale = 100, split = 0;

        // Wraps a translation to the window. When it needs more lines than the window shows, it's drawn smaller, or
        // split into several messages by formats that can do that.
        string Fit(TextUnit unit, IScriptFormat? format)
        {
            string translation = format?.PrepareTranslation(unit.Translation) ?? unit.Translation;
            if (fitter is null || !wrap.Applies(unit.Kind))
            {
                return translation;
            }

            TextFit fit = fitter.Fit(translation, canShrink: CanShrink(fitter, format));
            if (fit.Lines > wrap.MaxLines && format is { CanSplitMessages: true })
            {
                split++;
                return SplitIntoMessages(fit.Text, wrap.MaxLines);
            }

            if (fit.Scale == 100)
            {
                return fit.Text;
            }

            shrunk++;
            smallestScale = Math.Min(smallestScale, fit.Scale);
            return format!.ScaleText(fit.Text, fit.Scale, fitter.FontSize)!;
        }

        Dictionary<string, string> names = options.WrapTest
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : await LoadNamesAsync(project, cancellationToken);
        WrapTestInfo? testInfo = null;
        var work = new List<(StoreFile Store, string Script, Dictionary<string, string> Translations)>();

        if (options.WrapTest)
        {
            (StoreFile store, string script) = ChooseWrapTestScript(stores, options.WrapTestScript);

            List<TextUnit> lines = store.Units.Where(u => u.Kind == TextKind.Dialogue).Take(4).ToList();
            IScriptFormat? format = engine.ScriptFormats.FirstOrDefault(f => f.Id == store.Format);
            string Wrapped(string text) => fitter is null ? text : WordWrapper.Wrap(text, wrap.Width, fitter.Measurer);
            var test = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                // The ruler stays unwrapped: the point is to see where the game itself breaks it.
                [lines[0].Id] = string.Concat(Enumerable.Repeat(Ruler, 10)),

                // Only as many lines as the window shows: games draw further lines over the window's buttons.
                [lines[1].Id] = string.Join('\n', Wrapped(WrapSample).Split('\n').Take(Math.Max(1, wrap.MaxLines))),
            };

            const string end = "End of the word-wrap test. Run 'vnt repack' again to build the real patch.";
            TextFit? demo = fitter is not null && CanShrink(fitter, format) ? ShrinkDemo(fitter, wrap) : null;
            if (demo is not null)
            {
                test[lines[2].Id] = format!.ScaleText(demo.Text, demo.Scale, fitter!.FontSize)!;
                if (lines.Count >= 4)
                {
                    test[lines[3].Id] = Wrapped(end);
                }
            }
            else
            {
                test[lines[2].Id] = Wrapped(end);
            }

            work.Add((store, script, test));
            testInfo = new WrapTestInfo(script, wrap, fitter?.Measurer.Width('0') ?? 1, demo?.Scale);
        }
        else
        {
            foreach ((StoreFile store, string script) in stores)
            {
                IScriptFormat? format = engine.ScriptFormats.FirstOrDefault(f => f.Id == store.Format);
                Dictionary<string, string> translations = store.Units
                    .Where(u => u.IsTranslated)
                    .ToDictionary(u => u.Id, u => Fit(u, format), StringComparer.Ordinal);
                bool hasNames = names.Count > 0 && store.Units.Any(u => u.Speaker is { } speaker && names.ContainsKey(speaker));
                if (translations.Count > 0 || hasNames)
                {
                    work.Add((store, script, translations));
                }
            }
        }

        List<(ImageEntry Image, string Stored)> images = options.WrapTest ? [] : await FindEditedImagesAsync(project, cancellationToken);
        if (work.Count == 0 && images.Count == 0)
        {
            throw new VntException("Nothing to repack: no translations have been imported yet. Run 'vnt import' first.");
        }

        bool replaces = engine.Patch == PatchKind.ReplacesArchive;
        string? patchFileName = null;
        if (!replaces)
        {
            patchFileName = project.Config.PatchFileName ?? engine.ChoosePatchFileName(project.Config.GameDirectory);
            RequirePatchFileName(project, patchFileName);
            if (project.Config.PatchFileName is null)
            {
                await project.UpdateAsync(c => c with { PatchFileName = patchFileName }, cancellationToken);
            }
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

        int scriptCount = packFiles.Count;
        void AddFile(string path, string file)
        {
            string entryPath = engine.GetPatchEntryPath(path);
            if (!entryOwners.TryAdd(entryPath, path))
            {
                throw new VntException(
                    $"{entryOwners[entryPath]} and {path} would both be stored as '{entryPath}' in the patch, " +
                    "so one would hide the other in the game.");
            }

            packFiles.Add(new PackFile(entryPath, file));
        }

        // Tables the game looks speakers up in by name take the translated names too, or it wouldn't find them.
        var tables = new List<string>();
        foreach ((string path, IScriptFormat format) in options.WrapTest || names.Count == 0 ? [] : FindNameTables(project, engine))
        {
            byte[] original = await File.ReadAllBytesAsync(SafePaths.Combine(project.RawDirectory, path), cancellationToken);
            byte[] patched = format.Inject(path, original, new PatchContent(new Dictionary<string, string>(), names), profile);
            if (!patched.AsSpan().SequenceEqual(original))
            {
                string target = SafePaths.Combine(filesDirectory, path);
                FileSystem.EnsureParentDirectory(target);
                await File.WriteAllBytesAsync(target, patched, cancellationToken);
                AddFile(path, target);
                tables.Add(path);
            }
        }

        foreach ((ImageEntry image, string stored) in images.Where(i => i.Image.Container is null))
        {
            AddFile(image.Path, stored);
        }

        // Pictures inside a file in the engine's own format go back into a copy of that file.
        foreach (IGrouping<string, (ImageEntry Image, string Stored)> group in images
                     .Where(i => i.Image.Container is not null)
                     .GroupBy(i => i.Image.Container!, StringComparer.Ordinal))
        {
            string target = SafePaths.Combine(filesDirectory, group.Key);
            FileSystem.EnsureParentDirectory(target);
            await File.WriteAllBytesAsync(target, await RebuildContainerAsync(project, engine, group.Key, group, cancellationToken), cancellationToken);
            AddFile(group.Key, target);
        }

        if (!replaces)
        {
            string patchPath = Path.Combine(project.BuildDirectory, patchFileName!);
            ArchiveBuildResult built = await archive.BuildAsync(patchPath, packFiles, null, project.Root, cancellationToken);
            return new RepackResult(
                [patchPath], scriptCount, lineCount, names.Count, testInfo, built.Encryption, shrunk, smallestScale, split, images.Count, tables);
        }

        // A patch that replaces archives: one per game archive the patched files come from, each built from its original.
        IReadOnlyDictionary<string, string> owners =
            engine.AssignPatchArchives(project.Config.GameDirectory, [.. packFiles.Select(f => f.EntryPath)]);
        List<IGrouping<string, PackFile>> groups = [.. packFiles
            .GroupBy(f => owners[f.EntryPath], StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)];
        foreach (string stale in project.Config.ReplacedArchives().Where(n => !groups.Any(g => string.Equals(g.Key, n, StringComparison.OrdinalIgnoreCase))))
        {
            if (SafePaths.IsPlainFileName(stale))
            {
                File.Delete(Path.Combine(project.BuildDirectory, stale)); // An archive this patch no longer replaces.
            }
        }

        var patchPaths = new List<string>(groups.Count);
        string? encryption = null;
        foreach (IGrouping<string, PackFile> group in groups)
        {
            RequirePatchFileName(project, group.Key);
            string patchPath = Path.Combine(project.BuildDirectory, group.Key);
            string original = Installer.FindOriginal(project.Config.GameDirectory, group.Key);
            ArchiveBuildResult built = await archive.BuildAsync(patchPath, [.. group], original, project.Root, cancellationToken);
            encryption ??= built.Encryption;
            patchPaths.Add(patchPath);
        }

        List<string> replaced = [.. groups.Select(g => g.Key)];
        await project.UpdateAsync(c => c with { PatchFileNames = replaced }, cancellationToken);
        return new RepackResult(
            patchPaths, scriptCount, lineCount, names.Count, testInfo, encryption, shrunk, smallestScale, split, images.Count, tables);
    }

    /// <summary>
    /// The tables in <c>raw/</c> that the game looks speakers up in by name (see <see cref="IScriptFormat.IsNameTable"/>),
    /// by path, with their format.
    /// </summary>
    internal static List<(string Path, IScriptFormat Format)> FindNameTables(Project project, IEngine engine)
    {
        var tables = new List<(string, IScriptFormat)>();
        if (!engine.ScriptFormats.Any(f => f.IsNameTable) || !Directory.Exists(project.RawDirectory))
        {
            return tables;
        }

        foreach (string file in Directory.EnumerateFiles(project.RawDirectory, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (SafePaths.Normalize(SafePaths.ToRelative(project.RawDirectory, file)) is { } path
                && engine.ScriptFormats.FirstOrDefault(f => f.CanHandle(path)) is { IsNameTable: true } format)
            {
                tables.Add((path, format));
            }
        }

        return tables;
    }

    /// <summary>The interface images with an imported edit in <c>store/images</c>, with the edited file.</summary>
    private static async Task<List<(ImageEntry Image, string Stored)>> FindEditedImagesAsync(Project project, CancellationToken cancellationToken)
    {
        var edited = new List<(ImageEntry, string)>();
        foreach (ImageEntry image in await ImageFiles.ReadListAsync(project, cancellationToken))
        {
            string stored = ImageFiles.EditPath(project.StoreDirectory, image.Path);
            if (File.Exists(stored))
            {
                edited.Add((image, stored));
            }
        }

        return edited;
    }

    /// <summary>The game's file <paramref name="container"/> (its original in <c>raw/</c>) with the edited pictures in it.</summary>
    private static async Task<byte[]> RebuildContainerAsync(
        Project project, IEngine engine, string container, IEnumerable<(ImageEntry Image, string Stored)> edits, CancellationToken cancellationToken)
    {
        IImageContainerFormat format = engine.ImageContainers.FirstOrDefault(f => f.CanHandle(container))
            ?? throw new VntException($"{container} is in a format this version of vnt can't write.");
        string rawPath = SafePaths.Combine(project.RawDirectory, container);
        if (!File.Exists(rawPath))
        {
            throw new VntException($"The original {container} is missing from {project.RawDirectory}. Run 'vnt unpack' again.");
        }

        var pictures = new Dictionary<string, RgbaImage>(StringComparer.Ordinal);
        foreach ((ImageEntry image, string stored) in edits)
        {
            try
            {
                pictures[image.Picture ?? throw new VntException($"{ImageFiles.ListPath(project)} doesn't say which picture {image.Path} is. Run 'vnt unpack' again.")] =
                    Png.Decode(await File.ReadAllBytesAsync(stored, cancellationToken));
            }
            catch (InvalidDataException ex)
            {
                throw new VntException(
                    $"{ImageFiles.FolderName}/{image.Path} can't be read ({ex.Message}). Save it again as an ordinary PNG and run 'vnt import'.");
            }
        }

        try
        {
            return format.Open(await File.ReadAllBytesAsync(rawPath, cancellationToken)).Replace(pictures);
        }
        catch (InvalidDataException ex)
        {
            throw new VntException($"Couldn't put the edited pictures into {container}: {ex.Message}.");
        }
    }

    private static void RequirePatchFileName(Project project, string patchFileName)
    {
        if (!SafePaths.IsPlainFileName(patchFileName))
        {
            throw new VntException($"'{patchFileName}' isn't a valid patch file name. Check patchFileName in {project.ConfigPath}.");
        }
    }

    /// <summary>
    /// Wrapped rows in parts of <paramref name="rowsPerMessage"/>, joined with <see cref="IScriptFormat.MessageBreak"/>.
    /// </summary>
    public static string SplitIntoMessages(string wrapped, int rowsPerMessage) =>
        string.Join(
            IScriptFormat.MessageBreak,
            wrapped.Split('\n').Chunk(Math.Max(1, rowsPerMessage)).Select(rows => string.Join('\n', rows)));

    /// <summary>
    /// The script whose first lines the wrap test replaces: the one asked for, or else the first story script, one
    /// with speakers and at least three lines. Games also have menu, help and demo scripts the player may never see
    /// when starting a new game.
    /// </summary>
    private static (StoreFile Store, string Script) ChooseWrapTestScript(
        List<(StoreFile Store, string Script)> stores, string? wanted)
    {
        static bool HasThreeLines(StoreFile store) => store.Units.Count(u => u.Kind == TextKind.Dialogue) >= 3;

        if (wanted is not null)
        {
            string normalized = SafePaths.Normalize(wanted) ?? wanted;
            (StoreFile Store, string Script) match = stores.FirstOrDefault(s =>
                string.Equals(s.Script, normalized, StringComparison.OrdinalIgnoreCase)
                || string.Equals(Path.GetFileName(s.Script), normalized, StringComparison.OrdinalIgnoreCase));
            if (match.Store is null)
            {
                throw new VntException($"No script named '{wanted}' was unpacked. 'vnt status' lists the scripts.");
            }

            return HasThreeLines(match.Store)
                ? match
                : throw new VntException($"{match.Script} has fewer than three dialogue lines, which the word-wrap test needs.");
        }

        (StoreFile Store, string Script) chosen = stores.FirstOrDefault(s => HasThreeLines(s.Store) && s.Store.Units.Any(u => u.Speaker is not null));
        if (chosen.Store is null)
        {
            chosen = stores.FirstOrDefault(s => HasThreeLines(s.Store));
        }

        return chosen.Store is not null
            ? chosen
            : throw new VntException("No script has three dialogue lines to use for the word-wrap test. Run 'vnt unpack' first.");
    }

    /// <summary>Whether lines may be drawn smaller: the settings allow it and the script format can change the size.</summary>
    public static bool CanShrink(TextFitter fitter, IScriptFormat? format) =>
        fitter.MinScale < 100 && format?.ScaleText(string.Empty, 100, fitter.FontSize) is not null;

    /// <summary>
    /// A test line just long enough to need drawing smaller, at about 90% (or the smallest allowed size, if larger),
    /// so the word-wrap test shows how shrunk lines look. Null if no length of the sample fits even when shrunk.
    /// </summary>
    private static TextFit? ShrinkDemo(TextFitter fitter, WrapSettings wrap)
    {
        int target = Math.Max(fitter.MinScale, 90);
        string[] words = ShrinkSample.Split(' ');
        TextFit? best = null;
        for (int count = 1; count <= words.Length * 20; count++)
        {
            string text = string.Join(' ', Enumerable.Range(0, count).Select(i => words[i % words.Length]));
            TextFit fit = fitter.Fit(text, canShrink: true);
            if (fit.Lines > wrap.MaxLines)
            {
                break; // Too long even at the smallest size.
            }

            if (fit.Scale < 100)
            {
                best = fit;
                if (fit.Scale <= target)
                {
                    break;
                }
            }
        }

        return best;
    }

    private static async Task<Dictionary<string, string>> LoadNamesAsync(Project project, CancellationToken cancellationToken)
    {
        string path = Path.Combine(project.StoreDirectory, NamesFile.FileName);
        return File.Exists(path)
            ? (await JsonFiles.ReadAsync(path, VntJson.Context.NamesFile, cancellationToken)).Translations()
            : new Dictionary<string, string>(StringComparer.Ordinal);
    }
}
