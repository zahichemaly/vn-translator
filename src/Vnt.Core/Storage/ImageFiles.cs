using Vnt.Core.Projects;

namespace Vnt.Core.Storage;

/// <summary>
/// <c>store/images.json</c>: the game's interface images that <c>unpack</c> extracted into <c>raw/</c> for editing.
/// </summary>
public sealed record ImagesFile : IVersionedFile
{
    public int FormatVersion { get; init; } = JsonFiles.CurrentFormatVersion;

    public IReadOnlyList<ImageEntry> Images { get; init; } = [];
}

/// <param name="Path">The image's path in <c>raw/</c>, with <c>/</c> separators.</param>
/// <param name="Format"><c>png</c>, <c>jpeg</c> or <c>bmp</c>.</param>
public sealed record ImageEntry(string Path, string Format, int Width, int Height);

/// <summary>
/// Where interface images live in a project:
/// <list type="bullet">
/// <item><c>raw/&lt;path&gt;</c>: the game's original, never changed;</item>
/// <item><c>translation/images/&lt;path&gt;</c>: the copy translators edit, written by <c>export</c>;</item>
/// <item><c>store/images/&lt;path&gt;</c>: the last imported edit, which <c>repack</c> puts into the patch.</item>
/// </list>
/// </summary>
public static class ImageFiles
{
    /// <summary>The list's file name in <c>store/</c>.</summary>
    public const string ListFileName = "images.json";

    /// <summary>The folder for edited copies, in <c>translation/</c> and <c>store/</c>.</summary>
    public const string FolderName = "images";

    public static string ListPath(Project project) => Path.Combine(project.StoreDirectory, ListFileName);

    /// <summary>The edited copy's path under <paramref name="root"/> (<c>translation/</c> or <c>store/</c>).</summary>
    public static string EditPath(string root, string imagePath) => SafePaths.Combine(Path.Combine(root, FolderName), imagePath);

    /// <summary>The project's interface images, or an empty list when none were extracted.</summary>
    public static async Task<IReadOnlyList<ImageEntry>> ReadListAsync(Project project, CancellationToken cancellationToken)
    {
        string path = ListPath(project);
        if (!File.Exists(path))
        {
            return [];
        }

        ImagesFile file = await JsonFiles.ReadAsync(path, VntJson.Context.ImagesFile, cancellationToken);
        var images = new List<ImageEntry>(file.Images.Count);
        foreach (ImageEntry image in file.Images)
        {
            string normalized = SafePaths.Normalize(image.Path ?? "")
                ?? throw new VntException($"{path} names an invalid image path '{image.Path}'.");
            images.Add(image with { Path = normalized });
        }

        return images;
    }

    /// <summary>Whether two files hold the same bytes.</summary>
    public static bool SameContents(string first, string second)
    {
        var a = new FileInfo(first);
        var b = new FileInfo(second);
        return a.Length == b.Length && File.ReadAllBytes(first).AsSpan().SequenceEqual(File.ReadAllBytes(second));
    }
}
