namespace Vnt.Core.Projects;

/// <summary>Project names are folder names, so they must be valid file names.</summary>
public static class ProjectNames
{
    private const string Fallback = "project";
    private static readonly char[] InvalidChars = Path.GetInvalidFileNameChars();

    /// <summary>Turns any text (usually the game folder's name) into a usable project name.</summary>
    public static string FromUserInput(string text)
    {
        string name = ReplaceInvalidChars(text.Trim()).TrimEnd('.', ' ');
        return name.Length == 0 ? Fallback : name;
    }

    /// <summary>
    /// Replaces the characters a folder name can't have with '_', keeping everything else as typed, so a name box can
    /// clean a name while it's typed without moving the caret.
    /// </summary>
    public static string ReplaceInvalidChars(string text) =>
        new(text.Select(c => Array.IndexOf(InvalidChars, c) >= 0 ? '_' : c).ToArray());

    public static bool IsValid(string name) => name.Length > 0 && FromUserInput(name) == name;
}
