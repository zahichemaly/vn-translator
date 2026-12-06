using System.Text;
using Vnt.Core.Projects;
using Vnt.Translation;

namespace Vnt.Workflows.Editing;

/// <summary>The project's text files that go into every AI request.</summary>
public enum ProjectTextFile
{
    /// <summary><c>prompt.md</c>: the translation brief.</summary>
    Prompt,

    /// <summary><c>context/story.md</c>: what the game is about.</summary>
    Story,

    /// <summary><c>context/characters.md</c>: who's in it.</summary>
    Characters,
}

/// <summary>A text file's contents.</summary>
/// <param name="Exists">The file exists; saving creates it.</param>
/// <param name="NewLine">The line ending the file uses, which saving keeps: Windows' for a new file, as export writes prompt.md.</param>
public sealed record TextFileData(ProjectTextFile File, string Path, string Text, bool Exists, string NewLine);

/// <summary>The editor for prompt.md and the game context files, which the AI step sends with every request.</summary>
public static class TextFilesWorkflow
{
    public static string PathOf(Project project, ProjectTextFile file) => file switch
    {
        ProjectTextFile.Story => Path.Combine(project.Root, PromptInputs.ContextFolder, PromptInputs.StoryFile),
        ProjectTextFile.Characters => Path.Combine(project.Root, PromptInputs.ContextFolder, PromptInputs.CharactersFile),
        _ => GoldenPrompt.PathFor(project.Root),
    };

    /// <summary>The file as it is; empty when it doesn't exist yet, which reading leaves so.</summary>
    public static async Task<TextFileData> LoadAsync(Project project, ProjectTextFile file, CancellationToken cancellationToken)
    {
        string path = PathOf(project, file);
        if (!File.Exists(path))
        {
            return new TextFileData(file, path, "", false, "\r\n");
        }

        string text = await File.ReadAllTextAsync(path, cancellationToken);
        string newLine = text.Contains("\r\n", StringComparison.Ordinal) || !text.Contains('\n', StringComparison.Ordinal) ? "\r\n" : "\n";
        return new TextFileData(file, path, text, true, newLine);
    }

    /// <summary>The template prompt.md is created from: the personal one in the tool folder, otherwise vnt's own.</summary>
    public static Task<string> PromptTemplateAsync(VntServices services, CancellationToken cancellationToken) =>
        GoldenPrompt.ReadTemplateAsync(services.Paths.ToolDirectory, cancellationToken);

    /// <summary>
    /// Writes the file in UTF-8, with every line ending as <paramref name="newLine"/>, whatever the text box used.
    /// Writes through a temporary file, so an interrupted save never leaves half a file.
    /// </summary>
    public static async Task SaveAsync(Project project, ProjectTextFile file, string text, string newLine, CancellationToken cancellationToken)
    {
        string path = PathOf(project, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, text.ReplaceLineEndings(newLine), new UTF8Encoding(false), cancellationToken);
        File.Move(temporary, path, overwrite: true);
    }
}
