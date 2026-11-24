using System.Globalization;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.ShiinaRio.Warc;

namespace Vnt.ShiinaRio;

/// <summary>
/// Builds the <c>vnt inspect</c> report for a Shiina Rio game: RIO.INI and the folder the registry says the game
/// reads, each archive's files and how many are encrypted, where the scripts are, and whether the game's keys for
/// the encrypted ones were found in its executable.
/// </summary>
internal static class ShiinaRioInspector
{
    public static InspectionReport Inspect(
        ShiinaRioEngine engine, string gameDirectory, Func<string?, RegisteredInstall?> registry, CancellationToken cancellationToken)
    {
        var sections = new List<InspectionSection>();
        var findings = new List<string>();
        RioIni? ini = RioIni.Load(gameDirectory);
        sections.Add(InspectFolder(ini, gameDirectory, registry, findings));

        var archiveRows = new List<InspectionRow>();
        var stories = new List<(string Archive, int Count, int Encrypted)>();
        var systems = new List<(string Archive, int Count, int Encrypted)>();
        bool searched = false;
        WarcScheme? keys = null;
        int unsupported = 0;
        foreach (string path in engine.FindArchives(gameDirectory, null))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = ShiinaRioEngine.ArchiveName(path);
            string label = path.EndsWith(ShiinaRioEngine.BackupSuffix, StringComparison.OrdinalIgnoreCase)
                ? $"{name} (original: {name}{ShiinaRioEngine.BackupSuffix})"
                : name;
            try
            {
                using WarcReader reader = WarcReader.Open(path);
                archiveRows.Add(new InspectionRow(label, Describe(reader)));
                Count(reader, name, ShiinaRioEngine.IsStoryScript, stories);
                Count(reader, name, ShiinaRioEngine.IsSystemScript, systems);
                if (!searched && reader.WarcEntries.Any(e => ShiinaRioEngine.IsStoryScript(e.Path) && e.Row.IsEncrypted))
                {
                    searched = true;
                    keys = engine.FindKeys(gameDirectory, reader);
                    unsupported = reader.WarcEntries.Count(e => ShiinaRioEngine.IsStoryScript(e.Path) && e.Row.UsesDecodeTable);
                }
            }
            catch (VntException ex)
            {
                archiveRows.Add(new InspectionRow(label, $"can't be read: {ex.Message}"));
            }
        }

        sections.Add(new InspectionSection("Archives", archiveRows));
        var scriptRows = new List<InspectionRow>
        {
            new(".TXT story scripts", DescribePlaces(stories)),
            new(".SCN system scripts", DescribePlaces(systems)),
        };
        if (searched)
        {
            scriptRows.Add(new InspectionRow("Keys", keys is null ? "not found in the game's executables" : $"found in {keys.Executable}"));
        }

        sections.Add(new InspectionSection("Scripts", scriptRows));

        int storyCount = stories.Sum(s => s.Count);
        int encryptedStories = stories.Sum(s => s.Encrypted);
        if (storyCount == 0)
        {
            findings.Add("No .TXT scripts were found in the game's archives.");
        }
        else if (encryptedStories > 0 && keys is null)
        {
            findings.Add(
                $"{encryptedStories} of the {storyCount} .TXT scripts are encrypted with the game's own keys, and vnt " +
                "didn't find them in the game's executables. Extract the scripts with GARbro, which knows many Shiina " +
                "Rio games, and use 'vnt unpack --from-folder'.");
        }
        else if (unsupported > 0)
        {
            findings.Add(
                $"{unsupported} of the {storyCount} .TXT scripts use an extra encryption step vnt doesn't support. " +
                "Extract the scripts with GARbro and use 'vnt unpack --from-folder'.");
        }

        string? engineName = ini is { IsShiinaRio: true, Version: { } version } ? $"Shiina Rio {version} (from RIO.INI)" : null;
        return new InspectionReport(sections, findings, engineName);
    }

    private static InspectionSection InspectFolder(
        RioIni? ini, string gameDirectory, Func<string?, RegisteredInstall?> registry, List<string> findings)
    {
        var rows = new List<InspectionRow>();
        if (ini is null)
        {
            rows.Add(new InspectionRow(RioIni.FileName, "missing"));
            return new InspectionSection("Game folder", rows);
        }

        rows.Add(new InspectionRow(RioIni.FileName, $"[{ini.Section}]"));
        if (ini.StartArchive is { } start)
        {
            rows.Add(new InspectionRow("Starts from", start));
        }

        if (ini.WindowWidth is { } width && ini.WindowHeight is { } height)
        {
            rows.Add(new InspectionRow("Window", $"{width}×{height}"));
        }

        if (ini.RegistryKey is not { } key)
        {
            return new InspectionSection("Game folder", rows);
        }

        rows.Add(new InspectionRow("Registry key", $@"HKEY_CURRENT_USER\{key}"));
        RegisteredInstall? install = registry(key);
        if (install?.InstallPath is not { } installPath)
        {
            rows.Add(new InspectionRow("Installed in", "not in the registry"));
        }
        else if (install.PointsElsewhere(gameDirectory))
        {
            rows.Add(new InspectionRow("Installed in", $"{installPath} (another folder)"));
            findings.Add(
                $"The game reads its files from {installPath}, the folder its registry entry names, not from this " +
                $"folder. A patch only works there: to work on that copy, run 'vnt config game \"{installPath}\"'.");
        }
        else
        {
            rows.Add(new InspectionRow("Installed in", $"{installPath} (this folder)"));
        }

        return new InspectionSection("Game folder", rows);
    }

    /// <summary>For example "WARC 1.7, 92 files (84 encrypted), 11 leftover rows: 88 .txt, 4 .bin".</summary>
    private static string Describe(WarcReader reader)
    {
        IReadOnlyList<WarcEntry> files = reader.WarcEntries;
        int encrypted = files.Count(e => e.Row.IsEncrypted);
        int leftover = reader.Index.Rows.Count(r => r.IsLeftover);
        int repeated = reader.Index.Rows.Count - leftover - files.Count;
        string types = string.Join(", ", files
            .GroupBy(e => Path.GetExtension(e.Path).ToLowerInvariant())
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => $"{g.Count().ToString(CultureInfo.InvariantCulture)} {(g.Key.Length > 0 ? g.Key : "without extension")}"));
        string extra = (leftover > 0 ? $", {leftover} leftover rows" : "") + (repeated > 0 ? $", {repeated} repeated names" : "");
        return $"WARC 1.{reader.Version / 10 % 10}, {files.Count} files ({encrypted} encrypted){extra}: {types}";
    }

    private static void Count(WarcReader reader, string archive, Func<string, bool> kind, List<(string, int, int)> places)
    {
        List<WarcEntry> matches = reader.WarcEntries.Where(e => kind(e.Path)).ToList();
        if (matches.Count > 0)
        {
            places.Add((archive, matches.Count, matches.Count(e => e.Row.IsEncrypted)));
        }
    }

    private static string DescribePlaces(List<(string Archive, int Count, int Encrypted)> places) =>
        places.Count == 0
            ? "none"
            : string.Join("; ", places.Select(p => $"{p.Count} in {p.Archive} ({p.Encrypted} encrypted)"));
}
