using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Storage;
using Vnt.KiriKiri.Text;
using Vnt.KiriKiri.Xp3;

namespace Vnt.KiriKiri;

/// <summary>
/// Builds the <c>vnt inspect</c> report for a KiriKiri game: executables and plugins, each archive's layout,
/// sampled checksums (to spot encryption), script formats and encodings, and how the game loads patches.
/// </summary>
internal static partial class KiriKiriInspector
{
    private const int ChecksumSamplesPerArchive = 24;
    private const int ScriptSamplesPerType = 40;
    private static readonly string[] ScriptExtensions = [".scn", ".ks", ".tjs", ".csv", ".func", ".txt"];

    /// <param name="projectDirectory">The project, whose cxdec keys are used when it has them; null for none.</param>
    public static async Task<InspectionReport> InspectAsync(
        KiriKiriEngine engine, string gameDirectory, string? ownPatchFileName, string? projectDirectory, CancellationToken cancellationToken)
    {
        var sections = new List<InspectionSection>();
        var findings = new List<string>();
        CxdecPlugin? plugin = CxdecPlugin.Find(gameDirectory);
        CxdecCipher? cipher = CxdecCipher.ForGame(gameDirectory, projectDirectory);
        (InspectionSection folder, string? engineVersion) = InspectGameFolder(gameDirectory, plugin, cipher, findings);
        sections.Add(folder);

        var readers = new List<Xp3Reader>();
        try
        {
            var archiveRows = new List<InspectionRow>();
            var effective = new Dictionary<string, (Xp3Reader Reader, Xp3Entry Entry)>(StringComparer.Ordinal);
            var fixedKeys = new HashSet<string>(StringComparer.Ordinal);
            var rootFiles = new List<string>();
            int sampled = 0, failed = 0;

            foreach (string path in engine.FindArchives(gameDirectory, null))
            {
                string name = Path.GetFileName(path);
                bool own = string.Equals(name, ownPatchFileName, StringComparison.OrdinalIgnoreCase);
                Xp3Reader reader;
                try
                {
                    reader = Xp3Reader.Open(path, cipher);
                }
                catch (VntException ex)
                {
                    archiveRows.Add(new InspectionRow(name, $"can't be read: {ex.Message}"));
                    findings.Add(
                        $"{name} can't be read, so it may be encrypted. Extract the game's files with another tool " +
                        "(such as GARbro or KrkrExtract) and use 'vnt unpack --from-folder'.");
                    continue;
                }

                readers.Add(reader);
                archiveRows.Add(new InspectionRow(own ? $"{name} (our patch)" : name, DescribeArchive(path, reader)));
                (int archiveSampled, int archiveFailed) = await CheckSamplesAsync(reader, cancellationToken);
                sampled += archiveSampled;
                failed += archiveFailed;

                if (own)
                {
                    continue;
                }

                foreach (Xp3Entry entry in reader.Xp3Entries)
                {
                    if (IsDecoy(entry) || SafePaths.Normalize(entry.Path) is not { } normalized)
                    {
                        continue;
                    }

                    string key = engine.GetOverrideKey(normalized);
                    if (fixedKeys.Contains(key))
                    {
                        continue;
                    }

                    effective[key] = (reader, entry);
                    if (!engine.IsReplaceable(path, normalized))
                    {
                        fixedKeys.Add(key);
                        rootFiles.Add(normalized);
                    }
                }
            }

            sections.Add(new InspectionSection("Archives (load order)", archiveRows));
            if (rootFiles.Count > 0)
            {
                findings.Add(
                    $"{Count(rootFiles.Count, "file")} at the root of data.xp3 ({string.Join(", ", rootFiles.Order(StringComparer.OrdinalIgnoreCase))}) " +
                    "can't be replaced by a patch: the game finds them before it searches patch archives.");
            }
            // A game whose plugin shows no control block may still be one GARbro's database has the keys of.
            string? known = failed > 0 && cipher is null && plugin is null
                ? (await CxdecKnownBlocks.FindAsync(gameDirectory, null, engine.FindArchives(gameDirectory, ownPatchFileName), cancellationToken)).Cipher?.Source
                : null;
            if (known is not null)
            {
                findings.Add(
                    $"{failed} of {sampled} sampled files failed their checksums: the archives are encrypted with cxdec, and GARbro's " +
                    $"database has this game's keys ({known}). 'vnt unpack' can use them (it asks first).");
            }
            else if (sampled > 0)
            {
                findings.Add((failed, cipher, plugin) switch
                {
                    (0, null, _) => $"The archives aren't encrypted: all {sampled} sampled files passed their checksums.",
                    (0, _, _) =>
                        $"The archives are encrypted with cxdec, and the project has their keys: all {sampled} sampled files " +
                        "decrypt and pass their checksums. 'vnt repack' encrypts the patch to match.",
                    (_, null, { } cxdec) =>
                        $"{failed} of {sampled} sampled files failed their checksums: the archives are encrypted with cxdec, by " +
                        $"{cxdec.Path}. 'vnt unpack' can try to work out the keys from the game's own files (it asks first); if " +
                        "that fails, extract the files with another tool and use 'vnt unpack --from-folder'.",
                    (_, null, null) =>
                        $"{failed} of {sampled} sampled files failed their checksums or couldn't be decompressed, so the " +
                        "archives are probably encrypted. Extract them with another tool and use 'vnt unpack --from-folder'; " +
                        "vnt then also learns how to encrypt the patch so the game can read it.",
                    _ =>
                        $"{failed} of {sampled} sampled files failed their checksums even after decryption with the project's " +
                        $"keys. Delete {Path.Combine("keys", Path.GetFileName(CxdecCipher.PathFor("")))} in the project and run " +
                        "'vnt unpack' to work them out again.",
                });
            }

            List<(Xp3Reader Reader, Xp3Entry Entry)> files = effective.Values.ToList();
            sections.Add(await InspectScriptsAsync(files, findings, cancellationToken));
            await InspectPatchLoadingAsync(effective, findings, cancellationToken);
        }
        finally
        {
            foreach (Xp3Reader reader in readers)
            {
                reader.Dispose();
            }
        }

        findings.Add($"Our patch will be named {ownPatchFileName ?? engine.ChoosePatchFileName(gameDirectory)}.");
        return new InspectionReport(sections, findings, engineVersion);
    }

    /// <summary>
    /// The game folder's executables, plugins and cxdec encryption, and the engine as the first KiriKiri executable
    /// names it, such as "KiriKiri Z (krkr.exe)"; null when no executable is recognized.
    /// </summary>
    private static (InspectionSection Section, string? Engine) InspectGameFolder(
        string gameDirectory, CxdecPlugin? cxdec, CxdecCipher? cipher, List<string> findings)
    {
        var rows = new List<InspectionRow>();
        string? engine = null;
        foreach (string exe in Directory.EnumerateFiles(gameDirectory, "*.exe").Order(StringComparer.OrdinalIgnoreCase))
        {
            if (DetectCoreVersion(exe) is { } version)
            {
                rows.Add(new InspectionRow("Executable", $"{Path.GetFileName(exe)} ({version})"));
                engine ??= $"{version} ({Path.GetFileName(exe)})";
            }
        }

        if (rows.Count == 0)
        {
            findings.Add("No KiriKiri executable was recognized in the game folder.");
        }

        List<string> plugins = Directory.EnumerateFiles(gameDirectory, "*.tpm", SearchOption.AllDirectories)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (string plugin in plugins)
        {
            rows.Add(new InspectionRow("Plugin", $"{Path.GetRelativePath(gameDirectory, plugin)} ({FormatSize(new FileInfo(plugin).Length)})"));
        }

        if (cxdec is not null || cipher is not null)
        {
            string keys = cipher switch
            {
                null => "",
                { Source: { } source } => $"; the project has its keys, from GARbro's database ({source})",
                _ => "; the project has its keys",
            };
            rows.Add(new InspectionRow("Encryption", (cxdec is null ? "cxdec" : $"cxdec in {cxdec.Path}") + keys));
        }
        else if (plugins.Count > 0)
        {
            findings.Add(
                $"Found {Count(plugins.Count, ".tpm plugin")}. Games keep their archive encryption in these; " +
                "if the game ignores our patch, KirikiriTools' version.dll can make it load.");
        }

        return (new InspectionSection("Game folder", rows), engine);
    }

    private static string? DetectCoreVersion(string exe)
    {
        if (new FileInfo(exe).Length > 64L * 1024 * 1024)
        {
            return null;
        }

        byte[] bytes = File.ReadAllBytes(exe);
        return ContainsUtf16(bytes, "TVP(KIRIKIRI) Z") ? "KiriKiri Z"
            : ContainsUtf16(bytes, "TVP(KIRIKIRI) 2") ? "KiriKiri 2"
            : ContainsUtf16(bytes, "TVP(KIRIKIRI)") ? "KiriKiri"
            : null;
    }

    private static bool ContainsUtf16(byte[] data, string text) => data.AsSpan().IndexOf(Encoding.Unicode.GetBytes(text)) >= 0;

    private static string DescribeArchive(string path, Xp3Reader reader)
    {
        var parts = new List<string>
        {
            FormatSize(new FileInfo(path).Length),
            Count(reader.Xp3Entries.Count, "file"),
            $"header v{reader.HeaderVersion}",
            reader.IndexCompressed ? "compressed index" : "plain index",
        };

        List<string> extra = reader.Xp3Entries.SelectMany(e => e.ExtraChunks).Distinct().Order(StringComparer.Ordinal).ToList();
        if (extra.Count > 0)
        {
            parts.Add($"extra file data: {string.Join(", ", extra)}");
        }

        if (reader.OtherChunks.Count > 0)
        {
            parts.Add($"extra index chunks: {string.Join(", ", reader.OtherChunks.Keys)} (possibly hashed file names)");
        }

        if (reader.Xp3Entries.Any(IsDecoy))
        {
            parts.Add("anti-extraction decoy entry");
        }

        return string.Join(", ", parts);
    }

    private static async Task<(int Sampled, int Failed)> CheckSamplesAsync(Xp3Reader reader, CancellationToken cancellationToken)
    {
        List<Xp3Entry> candidates = reader.Xp3Entries.Where(e => !IsDecoy(e) && e.Size > 0).ToList();
        IEnumerable<Xp3Entry> samples = candidates
            .Where(e => IsScript(e.Path))
            .Take(ChecksumSamplesPerArchive / 2)
            .Concat(candidates.Where(e => !IsScript(e.Path)).OrderBy(e => e.Size).Take(ChecksumSamplesPerArchive / 2));

        int sampled = 0, failed = 0;
        foreach (Xp3Entry entry in samples)
        {
            sampled++;
            try
            {
                await reader.ExtractAsync(entry, Stream.Null, cancellationToken);
            }
            catch (VntException)
            {
                failed++;
            }
        }

        return (sampled, failed);
    }

    private static async Task<InspectionSection> InspectScriptsAsync(
        List<(Xp3Reader Reader, Xp3Entry Entry)> files, List<string> findings, CancellationToken cancellationToken)
    {
        Dictionary<string, List<(Xp3Reader Reader, Xp3Entry Entry)>> byExtension = files
            .GroupBy(f => Path.GetExtension(f.Entry.Path).ToLowerInvariant())
            .ToDictionary(g => g.Key, g => g.ToList());

        var rows = new List<InspectionRow>();
        foreach (string extension in ScriptExtensions)
        {
            if (byExtension.TryGetValue(extension, out List<(Xp3Reader Reader, Xp3Entry Entry)>? group))
            {
                string detail = extension == ".scn"
                    ? await DescribeScenariosAsync(group, cancellationToken)
                    : await DescribeTextAsync(group, cancellationToken);
                rows.Add(new InspectionRow(extension, $"{Count(group.Count, "file")}; {detail}"));
            }
        }

        int scenarios = byExtension.GetValueOrDefault(".scn")?.Count ?? 0;
        int scripts = byExtension.GetValueOrDefault(".ks")?.Count ?? 0;
        if (scenarios > 0)
        {
            findings.Add(
                $"Found {Count(scenarios, "compiled .scn scenario")}: the story text is most likely in these, " +
                $"with {Count(scripts, ".ks script")} for the system and menus.");
        }
        else if (scripts > 0)
        {
            findings.Add($"Found {Count(scripts, ".ks script")}: the story text is in these.");
        }
        else
        {
            findings.Add("No .ks or .scn scripts were found.");
        }

        return new InspectionSection("Scripts (after patches)", rows);
    }

    private static async Task<string> DescribeTextAsync(
        List<(Xp3Reader Reader, Xp3Entry Entry)> files, CancellationToken cancellationToken)
    {
        var encodings = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int sampled = 0;
        foreach ((Xp3Reader reader, Xp3Entry entry) in files.Where(f => f.Entry.Size > 0).Take(ScriptSamplesPerType))
        {
            sampled++;
            string encoding;
            try
            {
                encoding = KiriKiriText.Decode(await ReadAsync(reader, entry, cancellationToken)).Encoding;
            }
            catch (VntException)
            {
                encoding = "unreadable";
            }

            encodings[encoding] = encodings.GetValueOrDefault(encoding) + 1;
        }

        return sampled == 0 ? "all empty" : $"{Tally(encodings)} ({sampled} sampled)";
    }

    private static async Task<string> DescribeScenariosAsync(
        List<(Xp3Reader Reader, Xp3Entry Entry)> files, CancellationToken cancellationToken)
    {
        var formats = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int sampled = 0;
        foreach ((Xp3Reader reader, Xp3Entry entry) in files.Take(ScriptSamplesPerType))
        {
            sampled++;
            string format;
            try
            {
                byte[] data = await ReadAsync(reader, entry, cancellationToken);
                format = data.AsSpan().StartsWith("PSB\0"u8) && data.Length >= 8
                    ? $"PSB v{BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4))}" +
                      (BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6)) != 0 ? " encrypted" : "")
                    : data.AsSpan().StartsWith("mdf\0"u8) ? "MDF-compressed PSB"
                    : "unknown format";
            }
            catch (VntException)
            {
                format = "unreadable";
            }

            formats[format] = formats.GetValueOrDefault(format) + 1;
        }

        return $"{Tally(formats)} ({sampled} sampled)";
    }

    private static async Task InspectPatchLoadingAsync(
        Dictionary<string, (Xp3Reader Reader, Xp3Entry Entry)> files, List<string> findings, CancellationToken cancellationToken)
    {
        if (!files.TryGetValue("initialize.tjs", out (Xp3Reader Reader, Xp3Entry Entry) startup))
        {
            findings.Add("Couldn't find system/Initialize.tjs to check how the game loads patches.");
            return;
        }

        string text;
        try
        {
            text = KiriKiriText.Decode(await ReadAsync(startup.Reader, startup.Entry, cancellationToken)).Text;
        }
        catch (VntException)
        {
            findings.Add($"Couldn't read {startup.Entry.Path} to check how the game loads patches.");
            return;
        }

        bool loadsPatch = text.Contains("patch.xp3", StringComparison.OrdinalIgnoreCase);
        bool loadsNumbered = NumberedPatchPattern().IsMatch(text) || text.Contains("patch2.xp3", StringComparison.OrdinalIgnoreCase);
        findings.Add((loadsPatch, loadsNumbered) switch
        {
            (true, true) => $"{startup.Entry.Path} loads patch.xp3 and numbered patches (patch2.xp3, patch3.xp3, ...), so the game should pick up our patch.",
            (true, false) => $"{startup.Entry.Path} loads patch.xp3 but no numbered patches, so a patch2.xp3 may be ignored.",
            _ => $"Couldn't find patch loading in {startup.Entry.Path}.",
        });
    }

    private static async Task<byte[]> ReadAsync(Xp3Reader reader, Xp3Entry entry, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream((int)Math.Min(entry.Size, int.MaxValue));
        await reader.ExtractAsync(entry, buffer, cancellationToken);
        return buffer.ToArray();
    }

    /// <summary>KiriKiri's anti-extraction warning entry, named "$$$ This is a protected archive. $$$ …".</summary>
    private static bool IsDecoy(Xp3Entry entry) => entry.Path.StartsWith("$$$", StringComparison.Ordinal);

    private static bool IsScript(string path) =>
        ScriptExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    private static string Tally(SortedDictionary<string, int> counts) =>
        counts.Count == 1 ? counts.Keys.First() : string.Join(", ", counts.Select(c => $"{c.Key} {c.Value}"));

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count:N0} {noun}s";

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.#} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.##} GB",
    };

    /// <summary>Code like <c>"patch" + i + ".xp3"</c> that loads patch2.xp3, patch3.xp3, ….</summary>
    [GeneratedRegex("""["']patch["']\s*\+""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumberedPatchPattern();
}
