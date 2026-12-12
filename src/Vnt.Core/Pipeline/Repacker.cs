using Vnt.Core.Engines;
using Vnt.Core.Images;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;

namespace Vnt.Core.Pipeline;

/// <param name="WrapTest">Build a calibration patch instead: a ruler and a wrapped sample replace the first lines of a script.</param>
/// <param name="TestScript">
/// The script for a test patch (<paramref name="WrapTest"/> or <paramref name="Test"/>); by default the first story
/// script (one with speakers).
/// </param>
/// <param name="Test">
/// Build a test patch instead, from these cases (<c>test-run.json</c>): each replaces a line of the game with fixed
/// English. Imported translations aren't included.
/// </param>
/// <param name="FlagScripts">
/// Build the real patch with each script's first dialogue line replaced by the script's name (<see cref="ScriptFlags"/>),
/// so the game shows where each script starts. Not with a test patch.
/// </param>
public sealed record RepackOptions(bool WrapTest = false, string? TestScript = null, IReadOnlyList<TestCase>? Test = null, bool FlagScripts = false);

/// <param name="PatchPaths">
/// The built patch archives in the project's <c>build/</c> folder: one, or for engines whose patch replaces
/// archives, one per game archive it replaces.
/// </param>
/// <param name="ScriptCount">Scripts put into the patch.</param>
/// <param name="LineCount">Translated lines in those scripts, not counting the lines that show a script's name.</param>
/// <param name="NameCount">Translated speaker names applied.</param>
/// <param name="WrapTest">Set for a test patch with a ruler: how to measure the window with it.</param>
/// <param name="Encryption">How the patch was encrypted to match the game, or null when it wasn't.</param>
/// <param name="ShrunkLines">Lines drawn smaller to fit the message window.</param>
/// <param name="SmallestScale">The smallest size used for those lines, in percent.</param>
/// <param name="SplitLines">Lines too long for the message window, split into several messages.</param>
/// <param name="ImageCount">Edited interface images put into the patch.</param>
/// <param name="NameTables">
/// Tables the game looks speakers up in by name (see <see cref="IScriptFormat.IsNameTable"/>) that took translated
/// names, by path.
/// </param>
/// <param name="Test">For a test patch from <see cref="RepackOptions.Test"/>: what became of each case.</param>
/// <param name="Flags">With <see cref="RepackOptions.FlagScripts"/>: every script, flagged or not.</param>
public sealed record RepackResult(
    IReadOnlyList<string> PatchPaths, int ScriptCount, int LineCount, int NameCount, WrapTestInfo? WrapTest = null,
    string? Encryption = null, int ShrunkLines = 0, int SmallestScale = 100, int SplitLines = 0, int ImageCount = 0,
    IReadOnlyList<string>? NameTables = null, TestPatchReport? Test = null, IReadOnlyList<ScriptFlag>? Flags = null)
{
    /// <summary>The first built patch archive (the only one, except when a patch replaces several archives).</summary>
    public string PatchPath => PatchPaths[0];
}

/// <param name="Script">The script whose first lines were replaced.</param>
/// <param name="DigitWidth">Width of one ruler digit: pixels in proportional mode, columns otherwise.</param>
/// <param name="ShrinkScale">The size of the test line too long for the window and drawn smaller; null when lines don't shrink.</param>
public sealed record WrapTestInfo(string Script, WrapSettings Settings, double DigitWidth, int? ShrinkScale = null);

/// <summary>
/// <c>vnt repack</c>: puts the imported translations and speaker names into copies of the original scripts, wraps
/// lines to fit the message window, and builds the patch archive. Only scripts that change go into the patch, with
/// the edited interface images imported into <c>store/images</c>. Translated names that the game also looks things up
/// by (<see cref="IScriptFormat.HasShownKeys"/>) go to the scripts that draw them. A test patch (<c>--test</c>, <c>--wrap-test</c>)
/// takes its lines from <see cref="TestPatch"/> instead. With <c>--flag-scripts</c>, every script with dialogue goes
/// in, its first dialogue line showing its name (<see cref="ScriptFlags"/>).
/// </summary>
public sealed class Repacker
{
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

        // Wraps a line's English to the window. When it needs more lines than the window shows, it's drawn smaller, or
        // split into several messages by formats that can do that.
        string Fit(TextUnit unit, string english, IScriptFormat? format)
        {
            string translation = format?.PrepareTranslation(english) ?? english;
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

        bool isTest = options.WrapTest || options.Test is not null;
        if (isTest && options.FlagScripts)
        {
            throw new VntException("A test patch can't also show the scripts' names. Build one or the other.");
        }

        Dictionary<string, string> names = isTest
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : await LoadNamesAsync(project, cancellationToken);
        (Dictionary<string, string> shownKeys, int shownLines) = isTest
            ? (new Dictionary<string, string>(StringComparer.Ordinal), 0)
            : CollectShownKeys(stores, engine);
        WrapTestInfo? testInfo = null;
        TestPatchReport? testReport = null;
        IReadOnlyDictionary<string, string>? speakers = null;
        var work = new List<(StoreFile Store, string Script, Dictionary<string, string> Translations)>();
        IReadOnlyList<ScriptFlag>? flags = options.FlagScripts ? ScriptFlags.Build(stores, engine.ScriptFormats) : null;
        HashSet<string> flagLines = [.. (flags ?? []).Where(f => f.IsFlagged).Select(f => f.Unit!.Id)];

        if (isTest)
        {
            // Test lines show their case's speaker; the word-wrap test keeps the lines' own.
            Func<string, bool>? canSetSpeakers = null;
            if (options.Test is not null)
            {
                var known = new Dictionary<string, bool>(StringComparer.Ordinal);
                canSetSpeakers = script =>
                {
                    if (!known.TryGetValue(script, out bool can))
                    {
                        StoreFile store = stores.First(s => s.Script == script).Store;
                        string rawPath = SafePaths.Combine(project.RawDirectory, script);
                        can = known[script] = File.Exists(rawPath)
                            && engine.ScriptFormats.FirstOrDefault(f => f.Id == store.Format) is { } format
                            && format.CanSetSpeakers(script, File.ReadAllBytes(rawPath));
                    }

                    return can;
                };
            }

            // A test line in a file of shown names would never be seen: other scripts draw those.
            List<(StoreFile Store, string Script)> testable = [.. TestPatch.InPlayOrder(
                stores.Where(s => !HasShownKeys(engine, s.Store)), engine.PlayOrder(project.Config.GameDirectory))];
            TestPatchContent content = TestPatch.Build(
                testable, engine.ScriptFormats, wrap, fitter, options.Test ?? TestPatch.WrapTestCases, options.TestScript,
                options.WrapTest ? "the word-wrap test" : "the test patch", canSetSpeakers);
            speakers = content.Speakers;

            // The test's script first, then the others in the order their lines were placed.
            foreach (IGrouping<string, TestLine> group in content.Lines.GroupBy(l => l.Script, StringComparer.Ordinal)
                         .OrderBy(g => g.Key == content.Report.Script ? 0 : 1))
            {
                StoreFile store = stores.First(s => s.Script == group.Key).Store;
                IScriptFormat? format = engine.ScriptFormats.FirstOrDefault(f => f.Id == store.Format);

                // The ruler stays unwrapped: the point is to see where the game itself breaks it.
                Dictionary<string, string> translations = group.ToDictionary(
                    l => l.Unit.Id, l => l.Wrap ? Fit(l.Unit, l.Text, format) : l.Text, StringComparer.Ordinal);
                work.Add((store, group.Key, translations));
            }

            testInfo = content.HasRuler
                ? new WrapTestInfo(content.Report.Script, wrap, fitter?.Measurer.Width('0') ?? 1, content.ShrinkScale)
                : null;
            testReport = options.Test is null ? null : content.Report;
        }
        else
        {
            if (flags is not null && !flags.Any(f => f.IsFlagged))
            {
                IEnumerable<string> reasons = flags.GroupBy(f => f.Problem).Select(g =>
                    $"  {g.Key}: {string.Join(", ", g.Take(5).Select(f => f.Script))}{(g.Count() > 5 ? ", …" : "")}");
                throw new VntException("No script has a dialogue line that can show its name:\n" + string.Join('\n', reasons));
            }

            Dictionary<string, ScriptFlag> flagOf = (flags ?? []).Where(f => f.IsFlagged).ToDictionary(f => f.Script, StringComparer.Ordinal);
            foreach ((StoreFile store, string script) in stores)
            {
                IScriptFormat? format = engine.ScriptFormats.FirstOrDefault(f => f.Id == store.Format);
                if (format is { HasShownKeys: true })
                {
                    continue; // Its names go to the scripts that draw them (shownKeys); the file stays as it is.
                }

                Dictionary<string, string> translations = store.Units
                    .Where(u => u.IsTranslated)
                    .ToDictionary(u => u.Id, u => Fit(u, u.FinalText, format), StringComparer.Ordinal);

                // The name goes in as it is, not wrapped, in place of the line's translation or Japanese.
                if (flagOf.TryGetValue(script, out ScriptFlag? flag))
                {
                    translations[flag.Unit!.Id] = flag.Text!;
                }

                bool hasNames = names.Count > 0 && store.Units.Any(u => u.Speaker is { } speaker && names.ContainsKey(speaker));
                if (translations.Count > 0 || hasNames)
                {
                    work.Add((store, script, translations));
                }
            }
        }

        List<(ImageEntry Image, string Stored)> images = isTest ? [] : await FindEditedImagesAsync(project, cancellationToken);
        if (work.Count == 0 && images.Count == 0 && shownKeys.Count == 0)
        {
            throw new VntException(
                "Nothing to repack: no translations have been imported yet.", new VntFix(VntFixAction.Import, "Run 'vnt import' first."));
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
                throw new VntException(
                    $"The original {script} is missing from {project.RawDirectory}.", new VntFix(VntFixAction.Unpack, "Run 'vnt unpack' again."));
            }

            byte[] patched = format.Inject(
                script, await File.ReadAllBytesAsync(rawPath, cancellationToken), new PatchContent(translations, names, speakers, shownKeys), profile);
            string target = SafePaths.Combine(filesDirectory, script);
            FileSystem.EnsureParentDirectory(target);
            await File.WriteAllBytesAsync(target, patched, cancellationToken);

            packFiles.Add(new PackFile(entryPath, target));
            lineCount += translations.Keys.Count(id => !flagLines.Contains(id));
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

        // The scripts that draw shown names take their translations, even those with no translated lines of their own.
        if (shownKeys.Count > 0)
        {
            HashSet<string> patchedScripts = [.. work.Select(w => w.Script)];
            foreach ((string path, IScriptFormat format) in FindRawScripts(project, engine, f => f.CanShowKeys))
            {
                if (patchedScripts.Contains(path))
                {
                    continue;
                }

                byte[] original = await File.ReadAllBytesAsync(SafePaths.Combine(project.RawDirectory, path), cancellationToken);
                if (!format.ShowsKeys(path, original))
                {
                    continue;
                }

                byte[] patched = format.Inject(path, original, new PatchContent(new Dictionary<string, string>(), names, null, shownKeys), profile);
                if (!patched.AsSpan().SequenceEqual(original))
                {
                    string target = SafePaths.Combine(filesDirectory, path);
                    FileSystem.EnsureParentDirectory(target);
                    await File.WriteAllBytesAsync(target, patched, cancellationToken);
                    AddFile(path, target);
                    scriptCount++;
                }
            }
        }

        lineCount += shownLines;

        // Tables the game looks speakers up in by name take the translated names too, or it wouldn't find them.
        var tables = new List<string>();
        foreach ((string path, IScriptFormat format) in names.Count == 0 ? [] : FindNameTables(project, engine))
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

        // Settings the engine's patch always carries, such as those that make the game draw English well.
        foreach (PatchSetting setting in engine.PatchSettings(project.Config.GameDirectory, profile))
        {
            string path = SafePaths.Normalize(setting.Path) ?? throw new VntException($"'{setting.Path}' isn't a usable path for the patch.");
            string target = SafePaths.Combine(filesDirectory, path);
            FileSystem.EnsureParentDirectory(target);
            await File.WriteAllBytesAsync(target, setting.Data, cancellationToken);
            AddFile(path, target);
        }

        if (!replaces)
        {
            string patchPath = Path.Combine(project.BuildDirectory, patchFileName!);
            ArchiveBuildResult built = await archive.BuildAsync(patchPath, packFiles, null, project.Root, cancellationToken);
            return new RepackResult(
                [patchPath], scriptCount, lineCount, names.Count, testInfo, built.Encryption, shrunk, smallestScale, split, images.Count, tables,
                testReport, flags);
        }

        // A patch that replaces archives: one per game archive the patched files come from, each built from its original.
        IReadOnlyDictionary<string, string> owners =
            engine.AssignPatchArchives(project.Config.GameDirectory, [.. packFiles.Select(f => f.EntryPath)]);
        List<IGrouping<string, PackFile>> groups = [.. packFiles
            .GroupBy(f => owners[f.EntryPath], StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)];
        foreach (string stale in project.Config.ReplacedArchives().Where(n => !groups.Any(g => string.Equals(g.Key, n, StringComparison.OrdinalIgnoreCase))))
        {
            if (SafePaths.IsRelativeFilePath(stale))
            {
                File.Delete(SafePaths.Combine(project.BuildDirectory, stale)); // An archive this patch no longer replaces.
            }
        }

        var patchPaths = new List<string>(groups.Count);
        var replaced = new List<string>(groups.Count);
        string? encryption = null;
        foreach (IGrouping<string, PackFile> group in groups)
        {
            // A replaced file may be in a folder of the game, such as SystemNNN's spt/a01.spt.
            RequirePatchFileName(project, group.Key, inFolder: true);
            string patchPath = SafePaths.Combine(project.BuildDirectory, group.Key);
            FileSystem.EnsureParentDirectory(patchPath);
            string original = Installer.FindOriginal(project.Config.GameDirectory, group.Key);
            ArchiveBuildResult built = await archive.BuildAsync(patchPath, [.. group], original, project.Root, cancellationToken);
            encryption ??= built.Encryption;
            patchPaths.Add(patchPath);
            replaced.Add(group.Key);

            // Files that change with the archive, such as the index of a SystemNNN picture pack, are replaced with it.
            string folder = group.Key[..(group.Key.LastIndexOf('/') + 1)];
            foreach (string companion in built.Companions ?? [])
            {
                if (!SafePaths.IsPlainFileName(companion))
                {
                    throw new VntException($"Building {group.Key} gave '{companion}', which isn't a plain file name.");
                }

                string path = folder + companion;
                if (replaced.Contains(path, StringComparer.OrdinalIgnoreCase)
                    || groups.Any(g => string.Equals(g.Key, path, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new VntException($"Building {group.Key} gave {path}, which the patch already replaces.");
                }

                if (!File.Exists(SafePaths.Combine(project.BuildDirectory, path)))
                {
                    throw new VntException($"Building {group.Key} didn't write {path} beside it.");
                }

                patchPaths.Add(SafePaths.Combine(project.BuildDirectory, path));
                replaced.Add(path);
            }
        }

        await project.UpdateAsync(c => c with { PatchFileNames = replaced }, cancellationToken);
        return new RepackResult(
            patchPaths, scriptCount, lineCount, names.Count, testInfo, encryption, shrunk, smallestScale, split, images.Count, tables,
            testReport, flags);
    }

    /// <summary>
    /// The tables in <c>raw/</c> that the game looks speakers up in by name (see <see cref="IScriptFormat.IsNameTable"/>),
    /// by path, with their format.
    /// </summary>
    internal static List<(string Path, IScriptFormat Format)> FindNameTables(Project project, IEngine engine) =>
        FindRawScripts(project, engine, f => f.IsNameTable);

    /// <summary>The scripts in <c>raw/</c> whose format matches, by path, with their format.</summary>
    private static List<(string Path, IScriptFormat Format)> FindRawScripts(Project project, IEngine engine, Func<IScriptFormat, bool> wanted)
    {
        var scripts = new List<(string, IScriptFormat)>();
        if (!engine.ScriptFormats.Any(wanted) || !Directory.Exists(project.RawDirectory))
        {
            return scripts;
        }

        foreach (string file in Directory.EnumerateFiles(project.RawDirectory, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (SafePaths.Normalize(SafePaths.ToRelative(project.RawDirectory, file)) is { } path
                && engine.ScriptFormats.FirstOrDefault(f => f.CanHandle(path)) is { } format
                && wanted(format))
            {
                scripts.Add((path, format));
            }
        }

        return scripts;
    }

    private static bool HasShownKeys(IEngine engine, StoreFile store) =>
        engine.ScriptFormats.FirstOrDefault(f => f.Id == store.Format) is { HasShownKeys: true };

    /// <summary>
    /// The translations of the names the game looks things up by and shows (<see cref="IScriptFormat.HasShownKeys"/>),
    /// Japanese → English, and how many translated lines they come from. A name in several files takes the translation
    /// of the first, by path; <c>validate</c> warns when the files disagree.
    /// </summary>
    internal static (Dictionary<string, string> Keys, int Lines) CollectShownKeys(
        IEnumerable<(StoreFile Store, string Script)> stores, IEngine engine)
    {
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        int lines = 0;
        foreach ((StoreFile store, _) in stores.Where(s => HasShownKeys(engine, s.Store)).OrderBy(s => s.Script, StringComparer.Ordinal))
        {
            foreach (TextUnit unit in store.Units.Where(u => u.IsTranslated))
            {
                keys.TryAdd(unit.Source, unit.FinalText);
                lines++;
            }
        }

        return (keys, lines);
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
            throw new VntException(
                $"The original {container} is missing from {project.RawDirectory}.", new VntFix(VntFixAction.Unpack, "Run 'vnt unpack' again."));
        }

        var pictures = new Dictionary<string, RgbaImage>(StringComparer.Ordinal);
        foreach ((ImageEntry image, string stored) in edits)
        {
            try
            {
                pictures[image.Picture ?? throw new VntException(
                    $"{ImageFiles.ListPath(project)} doesn't say which picture {image.Path} is.",
                    new VntFix(VntFixAction.Unpack, "Run 'vnt unpack' again."))] =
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

    /// <param name="inFolder">Whether the name may include folders of the game, for a file a patch replaces.</param>
    private static void RequirePatchFileName(Project project, string patchFileName, bool inFolder = false)
    {
        if (!(inFolder ? SafePaths.IsRelativeFilePath(patchFileName) : SafePaths.IsPlainFileName(patchFileName)))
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

    /// <summary>Whether lines may be drawn smaller: the settings allow it and the script format can change the size.</summary>
    public static bool CanShrink(TextFitter fitter, IScriptFormat? format) =>
        fitter.MinScale < 100 && format?.ScaleText(string.Empty, 100, fitter.FontSize) is not null;

    private static async Task<Dictionary<string, string>> LoadNamesAsync(Project project, CancellationToken cancellationToken)
    {
        string path = Path.Combine(project.StoreDirectory, NamesFile.FileName);
        return File.Exists(path)
            ? (await JsonFiles.ReadAsync(path, VntJson.Context.NamesFile, cancellationToken)).Translations()
            : new Dictionary<string, string>(StringComparer.Ordinal);
    }
}
