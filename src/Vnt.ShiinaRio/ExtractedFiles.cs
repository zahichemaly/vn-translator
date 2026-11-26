using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.ShiinaRio.Warc;

namespace Vnt.ShiinaRio;

/// <summary>
/// Checks story scripts extracted by another tool (for <c>unpack --from-folder</c>) against the game's archive
/// indexes, which vnt can read even when the files are encrypted: each script must be in an archive, with the
/// unpacked size the index gives. Patches need nothing from the extracted files: their scripts are stored
/// unencrypted, which the game reads.
/// </summary>
internal static class ExtractedFiles
{
    private const int Examples = 3;

    public static PatchEncryptionResult? Check(ShiinaRioEngine engine, string gameDirectory, string extractedFolder)
    {
        var indexed = new Dictionary<string, WarcRow>(StringComparer.OrdinalIgnoreCase);
        foreach (string archive in engine.FindArchives(gameDirectory, null))
        {
            try
            {
                using WarcReader reader = WarcReader.Open(archive);
                foreach (WarcEntry entry in reader.WarcEntries)
                {
                    indexed.TryAdd(entry.Path, entry.Row);
                }
            }
            catch (VntException)
            {
                // An archive vnt can't read can't be checked against; the others still can.
            }
        }

        if (indexed.Count == 0 || !Directory.Exists(extractedFolder))
        {
            return null;
        }

        int matched = 0;
        var wrongSize = new List<string>();
        var unknown = new List<string>();
        foreach (string file in Directory.EnumerateFiles(extractedFolder, "*", SearchOption.AllDirectories)
                     .Where(f => ShiinaRioEngine.IsStoryScript(f) || ShiinaRioEngine.IsSystemScript(f))
                     .Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(file);
            long size = new FileInfo(file).Length;
            if (!indexed.TryGetValue(name, out WarcRow? row))
            {
                unknown.Add(name);
            }
            else if (size != row.UnpackedSize)
            {
                wrongSize.Add($"{name} ({size:N0} bytes; the index says {row.UnpackedSize:N0})");
            }
            else
            {
                matched++;
            }
        }

        string notInArchives = unknown.Count == 0
            ? ""
            : $" {unknown.Count:N0} .TXT {(unknown.Count == 1 ? "file isn't" : "files aren't")} in the game's archives " +
              $"(for example {string.Join(", ", unknown.Take(Examples))}).";
        if (wrongSize.Count > 0)
        {
            return new PatchEncryptionResult(
                false,
                $"{wrongSize.Count:N0} of the extracted scripts don't match the game's archive index, so they may come " +
                $"from another version of the game or be damaged: {string.Join(", ", wrongSize.Take(Examples))}." +
                notInArchives);
        }

        return new PatchEncryptionResult(
            true,
            $"The {matched:N0} extracted scripts match the game's archive index; the patch stores them unencrypted, " +
            "which the game reads." + notInArchives);
    }
}
