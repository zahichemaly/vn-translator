using Vnt.Core.Images;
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

/// <param name="Path">
/// The image's path in <c>raw/</c>, with <c>/</c> separators. For a picture inside a file of the engine's own format
/// (<see cref="Container"/>), where its format offers it (<see cref="Images.IImageContainerFormat.PicturePath"/>): usually
/// the file's path and the picture's PNG name, such as <c>SYSTEM.S25/0011.png</c>.
/// </param>
/// <param name="Format"><c>png</c>, <c>jpeg</c> or <c>bmp</c>.</param>
/// <param name="Container">
/// For a picture inside a file in one of the engine's own formats (<see cref="Engines.IEngine.ImageContainers"/>): that
/// file's path in <c>raw/</c>, such as <c>SYSTEM.S25</c>. Null for an image offered as it is.
/// </param>
/// <param name="Picture">The picture's name in <see cref="Container"/>, such as <c>0011</c>.</param>
public sealed record ImageEntry(string Path, string Format, int Width, int Height, string? Container = null, string? Picture = null)
{
    /// <summary>The path of a picture inside a file: the file's path, then the picture's name as a PNG.</summary>
    public static string PicturePath(string container, string picture) => $"{container}/{picture}.png";
}

/// <summary>
/// Where interface images live in a project:
/// <list type="bullet">
/// <item><c>raw/&lt;path&gt;</c>: the game's original, never changed;</item>
/// <item><c>store/originals/&lt;path&gt;</c>: for a picture inside a file in the engine's own format, the original
/// picture as a PNG (the file itself is in <c>raw/</c>);</item>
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

    /// <summary>The folder in <c>store/</c> for the original pictures taken out of files in an engine's own format.</summary>
    public const string OriginalsFolderName = "originals";

    public static string ListPath(Project project) => Path.Combine(project.StoreDirectory, ListFileName);

    /// <summary>The edited copy's path under <paramref name="root"/> (<c>translation/</c> or <c>store/</c>).</summary>
    public static string EditPath(string root, string imagePath) => SafePaths.Combine(Path.Combine(root, FolderName), imagePath);

    /// <summary>The original image, as a file the translator's copy is compared with.</summary>
    public static string OriginalPath(Project project, ImageEntry image) =>
        OriginalPath(project.RawDirectory, project.StoreDirectory, image);

    /// <summary>The original image under these <c>raw/</c> and <c>store/</c> folders (unpack builds both next to the old ones).</summary>
    public static string OriginalPath(string rawDirectory, string storeDirectory, ImageEntry image) =>
        image.Container is null
            ? SafePaths.Combine(rawDirectory, image.Path)
            : SafePaths.Combine(Path.Combine(storeDirectory, OriginalsFolderName), image.Path);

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
            string? container = image.Container is null ? null : SafePaths.Normalize(image.Container)
                ?? throw new VntException($"{path} names an invalid image path '{image.Container}'.");
            images.Add(image with { Path = normalized, Container = container });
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

    /// <summary>
    /// Whether the translator's copy shows the same picture as the original: the same bytes, or, for a picture vnt
    /// converted to PNG, the same pixels, so a copy saved again by an image editor without changes, or an original
    /// written by another version of vnt, doesn't count as edited.
    /// </summary>
    public static bool SamePicture(string original, string copy, ImageEntry image)
    {
        if (SameContents(original, copy))
        {
            return true;
        }

        if (image.Container is null)
        {
            return false;
        }

        try
        {
            return Png.Decode(File.ReadAllBytes(original)).LooksLike(Png.Decode(File.ReadAllBytes(copy)));
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
