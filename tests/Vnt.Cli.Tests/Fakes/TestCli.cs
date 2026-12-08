using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Commands;
using Vnt.Core.Engines;
using Vnt.Core.Projects;
using Vnt.Testing;
using Vnt.Translation;
using Vnt.Translation.Context;
using Vnt.Translation.Http;

namespace Vnt.Cli.Tests.Fakes;

internal sealed record CliResult(int Code, string Out, string Err);

internal static class TestCatalog
{
    /// <summary>Services for tests that only parse command lines or show help, and never run a command.</summary>
    public static CommandServices UnusedServices { get; } =
        new(new VntPaths("unused", "unused", "unused"), new EngineRegistry([]), new FakeShell());

    public static IReadOnlyList<CommandDefinition> Commands => CommandCatalog.Create(UnusedServices);
}

internal sealed class FakeShell : IShell
{
    public List<string> OpenedFolders { get; } = [];

    public void OpenFolder(string path) => OpenedFolders.Add(path);

    /// <summary>The programs started, each with its arguments.</summary>
    public List<(string Path, string[] Arguments)> StartedApps { get; } = [];

    public void StartApp(string path, IReadOnlyList<string> arguments) => StartedApps.Add((path, arguments.ToArray()));
}

/// <summary>Answers typed by the user, given in advance. Not interactive unless a test says so.</summary>
internal sealed class FakeInput : IConsoleInput
{
    public bool IsInteractive { get; set; }

    public Queue<string> Lines { get; } = new();

    public void Type(params string[] lines)
    {
        foreach (string line in lines)
        {
            Lines.Enqueue(line);
        }
    }

    public string? ReadLine() => Lines.TryDequeue(out string? line) ? line : null;

    public string? ReadSecret() => ReadLine();
}

/// <summary>
/// Runs vnt commands against temporary tool, app data and documents folders, with only the fake engine, the fake
/// AI provider, scripted input and an empty set of environment variables.
/// </summary>
internal sealed class TestCli : IDisposable
{
    public TestCli(IEngine? engine = null)
    {
        Temp = new TempDirectory();
        Shell = new FakeShell();
        Services = new CommandServices(
            new VntPaths(
                Temp.CreateDirectory("tool"), Temp.CreateDirectory("appdata"), Temp.CreateDirectory("documents"), Temp.CreateDirectory("localappdata")),
            new EngineRegistry([engine ?? new FakeEngine()]),
            Shell)
        {
            Providers = new ProviderRegistry([Provider]),
            Input = Input,
            Environment = name => EnvironmentVariables.GetValueOrDefault(name),
            Vndb = new VndbClient(JsonHttp.Create(VndbHttp)),
            MoveToRecycleBin = MoveToFakeRecycleBin,
        };
        App = new CliApp(CommandCatalog.Create(Services), CommandCatalog.GlobalOptions);
    }

    public TempDirectory Temp { get; }

    public FakeShell Shell { get; }

    public FakeTranslationProvider Provider { get; } = new();

    public FakeInput Input { get; } = new();

    /// <summary>Answers VNDB requests with <see cref="VndbFixtures"/>; nothing reaches the real VNDB.</summary>
    public FakeHttpHandler VndbHttp { get; } = VndbFixtures.Handler();

    /// <summary>What vnt sees as environment variables, such as FAKE_API_KEY.</summary>
    public Dictionary<string, string> EnvironmentVariables { get; } = new(StringComparer.Ordinal);

    public CommandServices Services { get; }

    public CliApp App { get; }

    /// <summary>Folders vnt moved to the Recycle Bin. The tests never use the real one: the folders are deleted.</summary>
    public List<string> Recycled { get; } = [];

    /// <summary>Acts as if Windows couldn't recycle a folder and the user chose to keep it.</summary>
    public bool KeepFoldersThatCantBeRecycled { get; set; }

    public string ProjectDirectory(string name) => Path.Combine(Services.Paths.ToolDirectory, "projects", name);

    public async Task<CliResult> RunAsync(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        int code = await App.RunAsync(args, output, error, CancellationToken.None);
        return new CliResult(code, output.ToString(), error.ToString());
    }

    public async Task<CliResult> RunOkAsync(params string[] args)
    {
        CliResult result = await RunAsync(args);
        Assert.AreEqual(ExitCodes.Success, result.Code, $"'vnt {string.Join(' ', args)}' failed:\n{result.Out}\n{result.Err}");
        return result;
    }

    public void Dispose() => Temp.Dispose();

    private bool MoveToFakeRecycleBin(string folder)
    {
        if (KeepFoldersThatCantBeRecycled)
        {
            return false;
        }

        Directory.Delete(folder, recursive: true);
        Recycled.Add(folder);
        return true;
    }
}
