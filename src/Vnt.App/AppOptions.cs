namespace Vnt.App;

/// <summary>
/// The app's command line, for development and release checks. People start the app without one. Unknown arguments
/// are ignored: a window has nowhere to print them.
/// </summary>
/// <param name="ToolDirectory">
/// <c>--tool-dir &lt;folder&gt;</c>: the folder whose <c>vnt.settings.json</c> and projects to use, such as the debug
/// <c>vnt.exe</c>'s folder in development. By default, <see cref="Workflows.ToolFolder.Find"/> decides.
/// </param>
/// <param name="SmokeTestReport">
/// <c>--smoke-test &lt;file&gt;</c>: once the projects are shown, write a short report to this file and close.
/// </param>
internal sealed record AppOptions(string? ToolDirectory, string? SmokeTestReport)
{
    public static AppOptions Parse(IReadOnlyList<string> args)
    {
        string? toolDirectory = null;
        string? smokeTestReport = null;
        for (int i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--tool-dir" when i + 1 < args.Count:
                    toolDirectory = args[++i];
                    break;
                case "--smoke-test" when i + 1 < args.Count:
                    smokeTestReport = args[++i];
                    break;
            }
        }

        return new AppOptions(toolDirectory, smokeTestReport);
    }
}
