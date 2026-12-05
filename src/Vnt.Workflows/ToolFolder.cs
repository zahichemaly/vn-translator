namespace Vnt.Workflows;

/// <summary>
/// Which folder the desktop app treats as vnt's tool folder, the one holding <c>vnt.settings.json</c>,
/// <c>projects\</c> and the personal templates. The app ships in an <c>app\</c> folder beside <c>vnt.exe</c>, so it
/// uses <c>vnt.exe</c>'s folder and both programs see the same projects.
/// </summary>
public static class ToolFolder
{
    public const string CliFileName = "vnt.exe";

    /// <param name="appDirectory">The folder holding <c>vnt-app.exe</c>.</param>
    /// <param name="given">A folder given with <c>--tool-dir</c>, which wins.</param>
    public static string Find(string appDirectory, string? given)
    {
        if (!string.IsNullOrWhiteSpace(given))
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(given));
        }

        string app = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDirectory));
        string? parent = Path.GetDirectoryName(app);
        return parent is not null && File.Exists(Path.Combine(parent, CliFileName)) ? parent : app;
    }
}
