using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnt.Translation;

/// <summary>A request of a submitted batch: which lines it translates, and which came before them.</summary>
public sealed record BatchJobRequest(string Id, string Script, string? Label, IReadOnlyList<string> Lines, IReadOnlyList<string> Context);

/// <summary>A batch submitted with <c>vnt translate --batch</c>, waiting to be collected.</summary>
public sealed record BatchJob(
    string Provider, string Model, string BatchId, DateTimeOffset Submitted, IReadOnlyList<BatchJobRequest> Requests)
{
    public int Lines => Requests.Sum(r => r.Lines.Count);
}

/// <summary>
/// <c>cache/batches.json</c>: the batch waiting to be collected, so <c>vnt translate --batch</c> can be closed and
/// run again later. One batch at a time per project.
/// </summary>
public static class BatchJobs
{
    public const string FileName = "batches.json";

    public static BatchJob? Load(string projectRoot)
    {
        string path = PathFor(projectRoot);
        if (!File.Exists(path) || JsonNode.Parse(File.ReadAllText(path)) is not JsonObject json)
        {
            return null;
        }

        return new BatchJob(
            json["provider"]!.GetValue<string>(),
            json["model"]!.GetValue<string>(),
            json["batchId"]!.GetValue<string>(),
            DateTimeOffset.Parse(json["submitted"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture),
            (json["requests"] as JsonArray ?? []).OfType<JsonObject>().Select(r => new BatchJobRequest(
                r["id"]!.GetValue<string>(),
                r["script"]!.GetValue<string>(),
                r["label"]?.GetValue<string>(),
                Strings(r["lines"]),
                Strings(r["context"]))).ToList());
    }

    public static async Task SaveAsync(string projectRoot, BatchJob job, CancellationToken cancellationToken)
    {
        var json = new JsonObject
        {
            ["provider"] = job.Provider,
            ["model"] = job.Model,
            ["batchId"] = job.BatchId,
            ["submitted"] = job.Submitted.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            ["requests"] = new JsonArray(job.Requests.Select(r => (JsonNode)new JsonObject
            {
                ["id"] = r.Id,
                ["script"] = r.Script,
                ["label"] = r.Label,
                ["lines"] = new JsonArray(r.Lines.Select(l => (JsonNode)JsonValue.Create(l)!).ToArray()),
                ["context"] = new JsonArray(r.Context.Select(l => (JsonNode)JsonValue.Create(l)!).ToArray()),
            }).ToArray()),
        };

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            json.WriteTo(writer);
        }

        string path = PathFor(projectRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, Encoding.UTF8.GetString(buffer.ToArray()), cancellationToken);
    }

    public static void Delete(string projectRoot) => File.Delete(PathFor(projectRoot));

    private static string PathFor(string projectRoot) => Path.Combine(projectRoot, TranslationCache.FolderName, FileName);

    private static List<string> Strings(JsonNode? node) =>
        (node as JsonArray ?? []).Select(n => n?.GetValue<string>()).OfType<string>().ToList();
}
