using System.Text.Encodings.Web;
using System.Text.Json;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;

namespace Vnt.Testing;

/// <summary>Projects with translation files, written and read the way vnt does.</summary>
internal static class TestProjects
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
    };

    public static Task<Project> CreateAsync(TempDirectory temp, WrapSettings? wrap = null) =>
        Project.CreateAsync(
            temp.CreateDirectory("project"),
            new ProjectConfig { Engine = "fake", GameDirectory = temp.CreateDirectory("game"), Wrap = wrap },
            CancellationToken.None);

    public static TextUnit Unit(
        string id, string source, string? speaker = null, string? label = null, int order = 1,
        string translation = "", TranslationStatus status = TranslationStatus.Untranslated, TextKind kind = TextKind.Dialogue) =>
        new()
        {
            Id = id,
            Source = source,
            Speaker = speaker,
            Kind = kind,
            Translation = translation,
            Status = status,
            Context = new TextContext(order, label),
        };

    public static void WriteTranslationFile(Project project, string script, params TextUnit[] units)
    {
        string path = ScriptFiles.PathFor(project.TranslationDirectory, script);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(new TranslationFile { Script = script, Units = units }, Json));
    }

    public static TranslationFile ReadTranslationFile(Project project, string script) =>
        JsonSerializer.Deserialize<TranslationFile>(File.ReadAllText(ScriptFiles.PathFor(project.TranslationDirectory, script)), Json)!;

    public static void WriteNames(Project project, params NameEntry[] names)
    {
        Directory.CreateDirectory(project.TranslationDirectory);
        File.WriteAllText(
            Path.Combine(project.TranslationDirectory, NamesFile.FileName),
            JsonSerializer.Serialize(new NamesFile { Names = names }, Json));
    }

    public static NamesFile ReadNames(Project project) =>
        JsonSerializer.Deserialize<NamesFile>(File.ReadAllText(Path.Combine(project.TranslationDirectory, NamesFile.FileName)), Json)!;
}
