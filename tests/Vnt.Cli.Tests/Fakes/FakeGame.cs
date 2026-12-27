using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vnt.Testing;

namespace Vnt.Cli.Tests.Fakes;

/// <summary>
/// Builds fake games and edits translation files the way a translator would. Also compiled into
/// Vnt.Workflows.Tests, with <see cref="FakeEngine"/>.
/// </summary>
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
    public static void Translate(string translationFile, Dictionary<string, string> translations) =>
        SetField(translationFile, "translation", translations);

    /// <summary>Writes reviewed English into lines of a translation file, as a person reviewing them would.</summary>
    public static void Review(string translationFile, Dictionary<string, string> reviewed) =>
        SetField(translationFile, "reviewed", reviewed);

    /// <summary>Writes an error into lines of a translation file, as a translation run that couldn't translate them would.</summary>
    public static void SetErrors(string translationFile, Dictionary<string, string> errors) =>
        SetField(translationFile, "error", errors);

    private static void SetField(string translationFile, string field, Dictionary<string, string> values)
    {
        JsonNode root = JsonNode.Parse(File.ReadAllText(translationFile))!;
        foreach (JsonNode? unit in root["units"]!.AsArray())
        {
            if (values.TryGetValue(unit!["id"]!.GetValue<string>(), out string? value))
            {
                unit[field] = value;
            }
        }

        File.WriteAllText(translationFile, root.ToJsonString(WriteOptions), new UTF8Encoding(false));
    }
}
