using System.Diagnostics;

namespace Vnt.Workflows;

/// <summary>
/// Which folder the desktop app treats as vnt's tool folder, the one holding <c>vnt.settings.json</c>,
/// <c>projects\</c> and the personal templates. The app ships in an <c>app\</c> folder beside <c>vnt.exe</c>, so it
/// uses <c>vnt.exe</c>'s folder and both programs see the same projects. Only the folder above matters, not its name.
/// </summary>
public static class ToolFolder
{
    public const string CliFileName = "vnt.exe";

    /// <summary>The app's folder beside <c>vnt.exe</c> in the release zip (<c>bin\</c> until 0.8.0).</summary>
    public const string AppFolderName = "app";

    public const string AppFileName = "vnt-app.exe";

    /// <summary>Where the release puts the app: <c>app\vnt-app.exe</c> in <c>vnt.exe</c>'s folder.</summary>
    public static string AppPath(string toolDirectory) => Path.Combine(toolDirectory, AppFolderName, AppFileName);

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

    /// <summary>
    /// The version of the <c>vnt.exe</c> in the tool folder, such as "0.6.2" or "0.7.0-beta.1", read from the file
    /// without running it; null when it isn't there or has no version.
    /// </summary>
    public static string? CliVersion(string toolDirectory)
    {
        string path = Path.Combine(toolDirectory, CliFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        string? version = FileVersionInfo.GetVersionInfo(path).ProductVersion;
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        // Without the source revision that release builds add: "0.6.2+441ede4…".
        int plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 ? version[..plus] : version;
    }
}
