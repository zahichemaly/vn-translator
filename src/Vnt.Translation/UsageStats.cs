using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnt.Translation;

/// <summary>What runs of one model have measured: lines, tokens and time.</summary>
public sealed record MeasuredUsage(long Lines, long InputTokens, long OutputTokens, double Seconds);

/// <summary>
/// <c>cache/usage.json</c>: totals of earlier runs per provider and model, so <c>--estimate</c> can use the real
/// output size per line and, for local models, the real speed.
/// </summary>
public static class UsageStats
{
    public const string FileName = "usage.json";

    public static MeasuredUsage? Read(string projectRoot, string key)
    {
        JsonObject? entry = Load(projectRoot)[key] as JsonObject;
        return entry is null
            ? null
            : new MeasuredUsage(Long(entry["lines"]), Long(entry["inputTokens"]), Long(entry["outputTokens"]), entry["seconds"]?.GetValue<double>() ?? 0);
    }

    public static async Task AddAsync(string projectRoot, string key, int lines, TokenUsage usage, TimeSpan elapsed, CancellationToken cancellationToken)
    {
        JsonObject all = Load(projectRoot);
        MeasuredUsage before = Read(projectRoot, key) ?? new MeasuredUsage(0, 0, 0, 0);
        all[key] = new JsonObject
        {
            ["lines"] = before.Lines + lines,
            ["inputTokens"] = before.InputTokens + usage.InputTokens,
            ["outputTokens"] = before.OutputTokens + usage.OutputTokens,
            ["seconds"] = Math.Round(before.Seconds + elapsed.TotalSeconds, 1),
        };

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            all.WriteTo(writer);
        }

        string path = PathFor(projectRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, Encoding.UTF8.GetString(buffer.ToArray()), cancellationToken);
    }

    private static string PathFor(string projectRoot) => Path.Combine(projectRoot, TranslationCache.FolderName, FileName);

    private static JsonObject Load(string projectRoot)
    {
        string path = PathFor(projectRoot);
        try
        {
            return File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonObject json ? json : [];
        }
        catch (JsonException)
        {
            return []; // A damaged file only loses the measurements.
        }
    }

    private static long Long(JsonNode? node) => node is JsonValue value && value.TryGetValue(out long number) ? number : 0;
}
