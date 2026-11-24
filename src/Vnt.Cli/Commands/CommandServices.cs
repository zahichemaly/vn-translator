using System.Diagnostics;
using System.Text;
using Vnt.Core.Engines;
using Vnt.Core.Projects;
using Vnt.KiriKiri;
using Vnt.ShiinaRio;
using Vnt.Translation;
using Vnt.Translation.Context;
using Vnt.Translation.Http;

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

    public static CommandServices CreateDefault() => new(
        new VntPaths(
            AppContext.BaseDirectory,
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments),
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData)),
        new EngineRegistry([new KiriKiriEngine(), new ShiinaRioEngine()]),
        new SystemShell());
}

/// <summary>Things that open windows on the user's desktop.</summary>
public interface IShell
{
    void OpenFolder(string path);
}

internal sealed class SystemShell : IShell
{
    public void OpenFolder(string path)
    {
        using Process? process = Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
    }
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
