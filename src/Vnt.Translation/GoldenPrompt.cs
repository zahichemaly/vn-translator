using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace Vnt.Translation;

/// <summary>
/// The golden prompt: <c>prompt.md</c> in the project folder, the translation brief sent with every request. It's
/// created from a template: <c>prompt-template.md</c> in the tool folder when there is one, otherwise the template
/// built into vnt.
/// </summary>
public static partial class GoldenPrompt
{
    public const string FileName = "prompt.md";

    /// <summary>A personal template in the tool folder that replaces the built-in one for new projects.</summary>
    public const string TemplateFileName = "prompt-template.md";

    private static readonly Lazy<string> BuiltIn = new(() =>
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Vnt.Translation.DefaultPrompt.md")
            ?? throw new InvalidOperationException("The built-in prompt template is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    });

    /// <summary>The template built into vnt.</summary>
    public static string BuiltInTemplate => BuiltIn.Value;

    public static string PathFor(string projectRoot) => Path.Combine(projectRoot, FileName);

    /// <summary>Creates prompt.md from the template when the project has none. Returns true when it was created.</summary>
    public static async Task<bool> EnsureAsync(string projectRoot, string toolDirectory, CancellationToken cancellationToken)
    {
        string path = PathFor(projectRoot);
        if (File.Exists(path))
        {
            return false;
        }

        string template = await ReadTemplateAsync(toolDirectory, cancellationToken);
        await File.WriteAllTextAsync(path, template.ReplaceLineEndings("\r\n"), new UTF8Encoding(false), cancellationToken);
        return true;
    }

    /// <summary>The template new projects get: the personal one in the tool folder, otherwise the built-in one.</summary>
    public static async Task<string> ReadTemplateAsync(string toolDirectory, CancellationToken cancellationToken)
    {
        string personal = Path.Combine(toolDirectory, TemplateFileName);
        return File.Exists(personal)
            ? await File.ReadAllTextAsync(personal, cancellationToken)
            : BuiltInTemplate;
    }

    /// <summary>The text sent to the model: prompt.md without its HTML comments, which are notes for the user.</summary>
    public static string ForModel(string promptText) =>
        CollapsedBlankLines().Replace(Comments().Replace(promptText.ReplaceLineEndings("\n"), ""), "\n\n").Trim();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"\n[ \t]*\n(?:[ \t]*\n)+")]
    private static partial Regex CollapsedBlankLines();
}
