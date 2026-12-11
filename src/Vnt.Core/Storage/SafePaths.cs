namespace Vnt.Core.Storage;

/// <summary>
/// Turns paths from archives, folders and JSON files into safe relative paths (<c>a/b/c.ks</c>),
/// so a malformed or malicious name can never write outside the project folder.
/// </summary>
public static class SafePaths
{
    private const int MaxNameLength = 255;
    private static readonly char[] InvalidNameChars = ['<', '>', ':', '"', '|', '?', '*'];

    /// <summary>
    /// The path with <c>/</c> separators, or null when it can't be a file inside a folder:
    /// <c>..</c>, drive letters, characters Windows doesn't allow, names ending in a dot or space, or over-long names.
    /// </summary>
    public static string? Normalize(string path)
    {
        var parts = new List<string>();
        foreach (string part in path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".")
            {
                continue;
            }

            if (part == ".."
                || part.Length > MaxNameLength
                || part.IndexOfAny(InvalidNameChars) >= 0
                || part.Any(char.IsControl)
                || part[^1] is '.' or ' ')
            {
                return null;
            }

            parts.Add(part);
        }

        return parts.Count == 0 ? null : string.Join('/', parts);
    }

    /// <summary>Whether <paramref name="name"/> is a plain file name with no folders, safe to combine with a folder.</summary>
    public static bool IsPlainFileName(string name) => Normalize(name) == name && !name.Contains('/', StringComparison.Ordinal);

    /// <summary>
    /// Whether <paramref name="path"/> is a relative file path as <see cref="Normalize"/> gives it, such as
    /// <c>spt/a01.spt</c>: safe to combine with a folder like a plain file name, but possibly in a subfolder.
    /// </summary>
    public static bool IsRelativeFilePath(string path) => Normalize(path) == path;

    /// <summary>Joins a folder and a path returned by <see cref="Normalize"/>.</summary>
    public static string Combine(string root, string normalizedPath) =>
        Path.Combine(root, normalizedPath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The path of <paramref name="fullPath"/> relative to <paramref name="root"/>, with <c>/</c> separators.</summary>
    public static string ToRelative(string root, string fullPath) =>
        Path.GetRelativePath(root, fullPath).Replace(Path.DirectorySeparatorChar, '/');
}
