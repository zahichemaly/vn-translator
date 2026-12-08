using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;

namespace Vnt.Core.Pipeline;

public sealed record ScriptStatus(string Script, int Lines, int Translated, int Machine, int Reviewed, int Unusable);

/// <param name="FromTranslationFiles">True when counted from translation/ (the working copy), false when from store/.</param>
/// <param name="ImageCount">Interface images in the project.</param>
/// <param name="ImagesEdited">Of those, how many have an edited copy (in translation/images, or imported).</param>
public sealed record StatusResult(
    IReadOnlyList<ScriptStatus> Scripts, bool FromTranslationFiles, int NameCount, int NamesTranslated, int GlossaryTerms,
    int ImageCount = 0, int ImagesEdited = 0)
{
    public int Lines => Scripts.Sum(s => s.Lines);

    public int Translated => Scripts.Sum(s => s.Translated);
}

/// <summary>
/// <c>vnt status</c>: translation progress per script, counted from the translation files (what translators have
/// written so far), or from the project's own copy before the first export.
/// </summary>
public static class StatusReporter
{
    public static async Task<StatusResult> RunAsync(Project project, CancellationToken cancellationToken)
    {
        bool fromTranslation = ScriptFiles.Enumerate(project.TranslationDirectory).Count > 0;
        string folder = fromTranslation ? project.TranslationDirectory : project.StoreDirectory;
        IReadOnlyList<string> paths = ScriptFiles.Enumerate(folder);
        IReadOnlyList<ImageEntry> images = await ImageFiles.ReadListAsync(project, cancellationToken);
        if (paths.Count == 0 && images.Count == 0)
        {
            throw new VntException("Nothing to report yet.", new VntFix(VntFixAction.Unpack, "Run 'vnt unpack' first."));
        }

        var scripts = new List<ScriptStatus>(paths.Count);
        foreach (string path in paths)
        {
            (string script, IReadOnlyList<TextUnit> units) = fromTranslation
                ? Read(await JsonFiles.ReadAsync(path, VntJson.Context.TranslationFile, cancellationToken))
                : Read(await JsonFiles.ReadAsync(path, VntJson.Context.StoreFile, cancellationToken));

            scripts.Add(new ScriptStatus(
                script,
                units.Count,
                units.Count(u => u.IsTranslated),
                units.Count(u => u.IsTranslated && u.EffectiveStatus == TranslationStatus.Machine),
                units.Count(u => u.IsTranslated && u.EffectiveStatus == TranslationStatus.Reviewed),
                units.Count(u => u.EffectiveStatus is TranslationStatus.Refused or TranslationStatus.Failed)));
        }

        NamesFile? names = await ReadOptionalAsync(Path.Combine(folder, NamesFile.FileName), VntJson.Context.NamesFile, cancellationToken);
        GlossaryFile? glossary = await ReadOptionalAsync(Path.Combine(project.Root, GlossaryFile.FileName), VntJson.Context.GlossaryFile, cancellationToken);
        return new StatusResult(
            scripts,
            fromTranslation,
            names?.Names.Count ?? 0,
            names?.Translations().Count ?? 0,
            glossary?.Terms.Count ?? 0,
            images.Count,
            images.Count(image => IsEdited(project, image)));
    }

    /// <summary>
    /// Whether the image has an edited copy: in translation/images when it differs from the original, otherwise an
    /// imported one in store/images.
    /// </summary>
    private static bool IsEdited(Project project, ImageEntry image)
    {
        string copy = ImageFiles.EditPath(project.TranslationDirectory, image.Path);
        string original = ImageFiles.OriginalPath(project, image);
        return File.Exists(copy) && File.Exists(original)
            ? !ImageFiles.SamePicture(original, copy, image)
            : File.Exists(ImageFiles.EditPath(project.StoreDirectory, image.Path));
    }

    private static (string, IReadOnlyList<TextUnit>) Read(TranslationFile file) => (file.Script, file.Units);

    private static (string, IReadOnlyList<TextUnit>) Read(StoreFile file) => (file.Script, file.Units);

    internal static async Task<T?> ReadOptionalAsync<T>(
        string path, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
        where T : class =>
        File.Exists(path) ? await JsonFiles.ReadAsync(path, typeInfo, cancellationToken) : null;
}
