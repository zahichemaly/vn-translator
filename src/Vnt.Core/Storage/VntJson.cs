using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vnt.Core.Projects;

namespace Vnt.Core.Storage;

/// <summary>Compile-time generated JSON code for vnt's files (reflection-based JSON doesn't work in trimmed builds).</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(ProjectConfig))]
[JsonSerializable(typeof(StoreFile))]
[JsonSerializable(typeof(TranslationFile))]
[JsonSerializable(typeof(NamesFile))]
[JsonSerializable(typeof(GlossaryFile))]
[JsonSerializable(typeof(ImagesFile))]
[JsonSerializable(typeof(TestRunFile))]
internal sealed partial class VntJsonContext : JsonSerializerContext
{
}

/// <summary>The JSON settings for every vnt file.</summary>
internal static class VntJson
{
    /// <summary>
    /// Indented, camelCase, nulls left out, comments and trailing commas allowed when reading, and Japanese
    /// written as-is instead of as <c>\uXXXX</c> escapes so translators can read it.
    /// </summary>
    public static VntJsonContext Context { get; } = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        NewLine = "\n",
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });
}
