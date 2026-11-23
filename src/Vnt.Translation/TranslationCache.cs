using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnt.Translation;

/// <summary>
/// Saved answers in the project's <c>cache/</c> folder, keyed by provider, model, options and the full prompt, so
/// repeating a run (after an interruption, or with the same prompt) costs nothing.
/// </summary>
public sealed class TranslationCache
{
    public const string FolderName = "cache";

    private readonly string _directory;

    public TranslationCache(string projectRoot, bool enabled)
    {
        _directory = Path.Combine(projectRoot, FolderName);
        Enabled = enabled;
    }

    public bool Enabled { get; }

    /// <summary>A hash of everything that decides the answer.</summary>
    public static string Key(string provider, string model, JsonObject? options, string system, string user)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string part in new[] { provider, model, options?.ToJsonString() ?? "", system, user })
        {
            hash.AppendData(Encoding.UTF8.GetBytes(part));
            hash.AppendData([0]);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    public async Task<ProviderReply?> GetAsync(string key, CancellationToken cancellationToken)
    {
        string path = PathFor(key);
        if (!Enabled || !File.Exists(path))
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(await File.ReadAllBytesAsync(path, cancellationToken));
            JsonElement root = document.RootElement;
            return new ProviderReply(
                OptionalString(root, "text"),
                OptionalString(root, "refusal"),
                TokenUsage.None,
                OptionalString(root, "model"));
        }
        catch (JsonException)
        {
            return null; // A damaged entry is simply asked again.
        }
    }

    public async Task SaveAsync(string key, ProviderReply reply, CancellationToken cancellationToken)
    {
        if (!Enabled)
        {
            return;
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            WriteOptional(writer, "text", reply.Text);
            WriteOptional(writer, "refusal", reply.Refusal);
            WriteOptional(writer, "model", reply.ModelUsed);
            writer.WriteEndObject();
        }

        string path = PathFor(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        await File.WriteAllBytesAsync(temporary, buffer.ToArray(), cancellationToken);
        File.Move(temporary, path, overwrite: true);
    }

    private string PathFor(string key) => Path.Combine(_directory, key[..2], key + ".json");

    private static string? OptionalString(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static void WriteOptional(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }
}
