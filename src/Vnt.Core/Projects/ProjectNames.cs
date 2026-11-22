namespace Vnt.Core.Projects;

/// <summary>Project names are folder names, so they must be valid file names.</summary>
public static class ProjectNames
{
    private const string Fallback = "project";
    private static readonly char[] InvalidChars = Path.GetInvalidFileNameChars();

    /// <summary>Turns any text (usually the game folder's name) into a usable project name.</summary>
    public static string FromUserInput(string text)
    {
        char[] chars = text.Trim().Select(c => Array.IndexOf(InvalidChars, c) >= 0 ? '_' : c).ToArray();
        string name = new string(chars).TrimEnd('.', ' ');
        return name.Length == 0 ? Fallback : name;
    }

    public static bool IsValid(string name) => name.Length > 0 && FromUserInput(name) == name;
}
