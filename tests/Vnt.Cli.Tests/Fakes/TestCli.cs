using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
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
}

/// <summary>Builds fake games and edits translation files the way a translator would.</summary>
internal static class FakeGame
{
    public const string Chapter1 = "*start\nハル: おはよう！\n今日はいい天気だ。\n# not a line\nハル: 行こう。\n";
    public const string Chapter2Original = "ナツ: こんにちは\n";
    public const string Chapter2Patched = "ナツ: こんにちは！\nまたね。\n";

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// A game whose data archive has two scripts and an image, and whose official patch replaces chapter 2.
    /// </summary>
    public static string Create(TempDirectory temp, string folderName = "Some Game")
    {
        string directory = temp.CreateDirectory("games", folderName);
        File.WriteAllText(Path.Combine(directory, FakeEngine.MarkerFile), "fake");
        WriteArchive(Path.Combine(directory, "data.fakearc"), new()
        {
            ["scenario/ch01.fakescript"] = Chapter1,
            ["scenario/ch02.fakescript"] = Chapter2Original,
            ["images/bg.png"] = "not really a png",
        });
        WriteArchive(Path.Combine(directory, "patch.fakearc"), new()
        {
            ["scenario/ch02.fakescript"] = Chapter2Patched,
        });
        return directory;
    }

    public static void WriteArchive(string path, Dictionary<string, string> files)
    {
        File.Delete(path);
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach ((string name, string content) in files)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
            writer.Write(content);
        }
    }

    /// <summary>Adds binary files, such as images, to an archive, keeping what it holds.</summary>
    public static void AddToArchive(string path, Dictionary<string, byte[]> files)
    {
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Update);
        foreach ((string name, byte[] content) in files)
        {
            zip.GetEntry(name)?.Delete();
            using Stream stream = zip.CreateEntry(name).Open();
            stream.Write(content);
        }
    }

    /// <summary>One file's bytes from an archive.</summary>
    public static byte[] ReadArchiveFile(string path, string name)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        using var buffer = new MemoryStream();
        using (Stream stream = zip.GetEntry(name)?.Open() ?? throw new FileNotFoundException(name))
        {
            stream.CopyTo(buffer);
        }

        return buffer.ToArray();
    }

    public static Dictionary<string, string> ReadArchive(string path)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            files[entry.FullName] = reader.ReadToEnd();
        }

        return files;
    }

    /// <summary>Fills in translations (line ID → English) in an exported translation file.</summary>
    public static void Translate(string translationFile, Dictionary<string, string> translations)
    {
        JsonNode root = JsonNode.Parse(File.ReadAllText(translationFile))!;
        foreach (JsonNode? unit in root["units"]!.AsArray())
        {
            if (translations.TryGetValue(unit!["id"]!.GetValue<string>(), out string? translation))
            {
                unit["translation"] = translation;
            }
        }

        File.WriteAllText(translationFile, root.ToJsonString(WriteOptions), new UTF8Encoding(false));
    }
}
