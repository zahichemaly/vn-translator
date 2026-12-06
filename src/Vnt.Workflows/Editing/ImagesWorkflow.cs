using Vnt.Core;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;

namespace Vnt.Workflows.Editing;

/// <summary>Where an interface image's editable copy stands.</summary>
public enum ImageEditState
{
    /// <summary>The copy shows the same picture as the game's.</summary>
    NotEdited,

    /// <summary>The copy was changed: import puts it into the patch.</summary>
    Edited,

    /// <summary>There's no copy to edit: export writes one, or restoring the original does.</summary>
    NoCopy,
}

/// <summary>An interface image: the game's original, the translator's copy, and what validate thinks of it.</summary>
/// <param name="CopyPath">The copy to edit, in <c>translation/images</c>.</param>
/// <param name="OriginalPath">The game's picture, never changed.</param>
/// <param name="Error">Why import would refuse the copy, such as another size; null when it's fine.</param>
/// <param name="Warning">What's worth a look in an edited copy; null when nothing is.</param>
public sealed record ImageItem(ImageEntry Image, string CopyPath, string OriginalPath, ImageEditState State, string? Error, string? Warning)
{
    /// <summary>The image's path, as the translation folder and validate name it: <c>images/…</c>.</summary>
    public string Name => $"{ImageFiles.FolderName}/{Image.Path}";
}

/// <summary>
/// The interface images editor: which copies in <c>translation/images</c> were edited, replacing one with another
/// picture, and putting the original back. The pictures themselves are edited in an image editor.
/// </summary>
public static class ImagesWorkflow
{
    /// <summary>Every interface image with its copy's state, in the order unpack listed them; empty when the game has none.</summary>
    public static async Task<IReadOnlyList<ImageItem>> LoadAsync(Project project, CancellationToken cancellationToken)
    {
        IReadOnlyList<ImageEntry> images = await ImageFiles.ReadListAsync(project, cancellationToken);
        var items = new ImageItem[images.Count];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, images.Count),
            new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, 8) },
            (i, _) =>
            {
                items[i] = Inspect(project, images[i]);
                return ValueTask.CompletedTask;
            });
        return items;
    }

    /// <summary>One image's copy as it is now, after it was edited outside the app, for example.</summary>
    public static ImageItem Inspect(Project project, ImageEntry image)
    {
        string copy = ImageFiles.EditPath(project.TranslationDirectory, image.Path);
        string original = ImageFiles.OriginalPath(project, image);
        if (!File.Exists(copy))
        {
            return new ImageItem(image, copy, original, ImageEditState.NoCopy, null, null);
        }

        if (!File.Exists(original))
        {
            return new ImageItem(image, copy, original, ImageEditState.Edited, "the game's original is missing from the project; unpack the game again", null);
        }

        if (ImageFiles.SamePicture(original, copy, image))
        {
            return new ImageItem(image, copy, original, ImageEditState.NotEdited, null, null);
        }

        (string? error, string? warning) = Importer.CompareEdit(image, File.ReadAllBytes(copy));
        return new ImageItem(image, copy, original, ImageEditState.Edited, error, warning);
    }

    /// <summary>
    /// Makes another picture the image's copy, after checking import would take it: the same format, and a PNG vnt can
    /// read for a picture it converts back into the game's own format.
    /// </summary>
    public static async Task<ImageItem> ReplaceAsync(Project project, ImageEntry image, string file, CancellationToken cancellationToken)
    {
        byte[] picture = await File.ReadAllBytesAsync(file, cancellationToken);
        (string? error, _) = Importer.CompareEdit(image, picture);
        if (error is not null)
        {
            throw new VntException($"{Path.GetFileName(file)} can't replace {image.Path}: {error}.");
        }

        string copy = ImageFiles.EditPath(project.TranslationDirectory, image.Path);
        FileSystem.EnsureParentDirectory(copy);
        await File.WriteAllBytesAsync(copy, picture, cancellationToken);
        return Inspect(project, image);
    }

    /// <summary>Puts the game's picture back as the copy, undoing the edits; the next import takes the edit out of the patch.</summary>
    public static ImageItem Restore(Project project, ImageEntry image)
    {
        string copy = ImageFiles.EditPath(project.TranslationDirectory, image.Path);
        string original = ImageFiles.OriginalPath(project, image);
        if (!File.Exists(original))
        {
            throw new VntException(
                $"The original {image.Path} is missing from {Path.GetDirectoryName(original)}.",
                new VntFix(VntFixAction.Unpack, "Run 'vnt unpack' again."));
        }

        FileSystem.EnsureParentDirectory(copy);
        File.Copy(original, copy, overwrite: true);
        return Inspect(project, image);
    }
}
