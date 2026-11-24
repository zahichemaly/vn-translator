using Vnt.Core.Models;

namespace Vnt.Core.Storage;

/// <summary>
/// A script's lines in the project's <c>store/</c> folder: the text extracted from the game plus the last
/// imported translations. Repacking reads these.
/// </summary>
public sealed record StoreFile : IVersionedFile
{
    public int FormatVersion { get; init; } = JsonFiles.CurrentFormatVersion;

    /// <summary>The script's path in <c>raw/</c>, with <c>/</c> separators.</summary>
    public required string Script { get; init; }

    /// <summary>The <see cref="Engines.IScriptFormat.Id"/> that reads and writes this script.</summary>
    public required string Format { get; init; }

    public required IReadOnlyList<TextUnit> Units { get; init; }
}

/// <summary>A script's lines in the project's <c>translation/</c> folder: what translators (and the AI step) edit.</summary>
public sealed record TranslationFile : IVersionedFile
{
    public int FormatVersion { get; init; } = JsonFiles.CurrentFormatVersion;

    public required string Script { get; init; }

    public required IReadOnlyList<TextUnit> Units { get; init; }

    /// <summary>
    /// Translations whose line no longer exists in the game, or whose Japanese changed. Kept so no work is lost.
    /// </summary>
    public IReadOnlyList<TextUnit>? Removed { get; init; }
}

/// <summary>Where per-script JSON files live: <c>&lt;folder&gt;/&lt;script path&gt;.json</c>.</summary>
public static class ScriptFiles
{
    public const string Extension = ".json";

    public static string PathFor(string root, string script) => SafePaths.Combine(root, script) + Extension;

    /// <summary>Every per-script file under the folder, leaving out names.json and images.json at its top level.</summary>
    public static IReadOnlyList<string> Enumerate(string root)
    {
        if (!Directory.Exists(root))
        {
            return [];
        }

        string names = Path.Combine(root, NamesFile.FileName);
        string images = Path.Combine(root, ImageFiles.ListFileName);
        return Directory.EnumerateFiles(root, "*" + Extension, SearchOption.AllDirectories)
            .Where(path => !string.Equals(path, names, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(path, images, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToList();
    }
}
