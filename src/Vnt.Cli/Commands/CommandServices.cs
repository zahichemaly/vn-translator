using System.Diagnostics;
using System.Text;
using Vnt.Core.Engines;
using Vnt.Core.Projects;
using Vnt.Translation;
using Vnt.Translation.Context;
using Vnt.Translation.Http;
using Vnt.Workflows;

namespace Vnt.Cli.Commands;

/// <summary>
/// Everything commands depend on, so tests can swap in temporary folders, a fake engine, a fake AI provider,
/// scripted keyboard input and their own environment variables.
/// </summary>
public sealed record CommandServices(VntPaths Paths, EngineRegistry Engines, IShell Shell)
{
    /// <summary>The AI providers <c>vnt config model</c> offers.</summary>
    public ProviderRegistry Providers { get; init; } = ProviderRegistry.CreateDefault(JsonHttp.Shared);

    /// <summary>Answers typed by the user, for questions such as which model to use.</summary>
    public IConsoleInput Input { get; init; } = new SystemConsoleInput();

    /// <summary>Reads environment variables, such as <c>ANTHROPIC_API_KEY</c>.</summary>
    public Func<string, string?> Environment { get; init; } = System.Environment.GetEnvironmentVariable;

    /// <summary>Saved API keys, in <c>%LOCALAPPDATA%\vnt\keys.json</c>.</summary>
    public ApiKeyStore Keys => new(Paths.KeysDirectory, Environment);

    /// <summary>VNDB, for the game's story and characters.</summary>
    public VndbClient Vndb { get; init; } = new(JsonHttp.Shared);

    /// <summary>Moves a deleted project's folder to the Recycle Bin; false when the user keeps it.</summary>
    public Func<string, bool> MoveToRecycleBin { get; init; } = RecycleBin.Move;

    /// <summary>The same services, for the workflows that do the commands' work.</summary>
    public VntServices Workflows => new(Paths, Engines)
    {
        Providers = Providers, Environment = Environment, Vndb = Vndb, MoveToRecycleBin = MoveToRecycleBin,
    };

    public static CommandServices CreateDefault()
    {
        VntServices services = VntServices.CreateDefault(AppContext.BaseDirectory);
        return new CommandServices(services.Paths, services.Engines, new SystemShell());
    }
}

/// <summary>Things that open windows on the user's desktop.</summary>
public interface IShell
{
    void OpenFolder(string path);

    /// <summary>Starts a program with a window, such as the desktop app, without waiting for it.</summary>
    void StartApp(string path, IReadOnlyList<string> arguments);
}

internal sealed class SystemShell : IShell
{
    public void OpenFolder(string path)
    {
        using Process? process = Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
    }

    public void StartApp(string path, IReadOnlyList<string> arguments)
    {
        // Through the shell, so the app doesn't inherit vnt's output: a terminal or script reading it would otherwise
        // wait until the app closes.
        using Process? process = Process.Start(new ProcessStartInfo
        {
            FileName = path,
            Arguments = CommandLine.Join(arguments),
            WorkingDirectory = Path.GetDirectoryName(path),
            UseShellExecute = true,
        });
    }
}

/// <summary>Arguments for a program started through the shell, which takes them as one string.</summary>
public static class CommandLine
{
    /// <summary>
    /// The arguments as Windows programs read them back: each quoted, with the backslashes before its closing quote
    /// doubled, so "C:\" stays C:\. Paths and project names have no quotes of their own.
    /// </summary>
    public static string Join(IEnumerable<string> arguments) =>
        string.Join(' ', arguments.Select(argument =>
        {
            int trailing = argument.Length - argument.TrimEnd('\\').Length;
            return $"\"{argument}{new string('\\', trailing)}\"";
        }));
}

/// <summary>Reads answers from the user.</summary>
public interface IConsoleInput
{
    /// <summary>A person is typing: questions can be asked. False when input is piped or redirected.</summary>
    bool IsInteractive { get; }

    /// <summary>One line, or null at the end of the input.</summary>
    string? ReadLine();

    /// <summary>One line without showing what's typed (for API keys), or null at the end of the input.</summary>
    string? ReadSecret();
}

internal sealed class SystemConsoleInput : IConsoleInput
{
    public bool IsInteractive => !Console.IsInputRedirected;

    public string? ReadLine() => Console.ReadLine();

    /// <summary>Shows a * for each character typed; piped input is read as a plain line.</summary>
    public string? ReadSecret()
    {
        if (Console.IsInputRedirected)
        {
            return Console.ReadLine();
        }

        var secret = new StringBuilder();
        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return secret.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (secret.Length > 0)
                {
                    secret.Length--;
                    Console.Write("\b \b");
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                secret.Append(key.KeyChar);
                Console.Write('*');
            }
        }
    }
}
