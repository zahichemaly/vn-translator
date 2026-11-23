using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vnt.Core;
using Vnt.Core.Models;
using Vnt.Core.Storage;

namespace Vnt.Workflows;

public sealed class DocumentConflictException(string path) : IOException($"The file changed outside the editor: {path}");

/// <summary>An optimistic editing snapshot; callers hold the project lock while saving.</summary>
public sealed class EditableDocument
{
    private string? _fingerprint;
    public string Path { get; }
    public string Text { get; private set; }

    // WinUI multiline TextBox normalizes CRLF/LF to CR. That is not a user edit.
    public bool HasChanges(string draft) => draft.ReplaceLineEndings("\n") != Text.ReplaceLineEndings("\n");

    private EditableDocument(string path, string text, string? fingerprint)
    { Path = path; Text = text; _fingerprint = fingerprint; }

    public static async Task<EditableDocument> OpenAsync(string path, CancellationToken ct)
    {
        byte[]? bytes = File.Exists(path) ? await File.ReadAllBytesAsync(path, ct) : null;
        return new(path, bytes is null ? "" : Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'), Fingerprint(bytes));
    }

    public async Task SaveAsync(string text, CancellationToken ct)
    {
        byte[]? current = File.Exists(Path) ? await File.ReadAllBytesAsync(Path, ct) : null;
        if (Fingerprint(current) != _fingerprint) throw new DocumentConflictException(Path);
        await WriteTextAsync(Path, text, ct);
        Text = text;
        _fingerprint = Fingerprint(Encoding.UTF8.GetBytes(text));
    }

    public async Task<string> SaveCopyAsync(string text, CancellationToken ct)
    {
        string copy = Path + ".conflict-" + Guid.NewGuid().ToString("N") + ".txt";
        await WriteTextAsync(copy, text, ct);
        return copy;
    }

    public static async Task WriteTextAsync(string path, string text, CancellationToken ct)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, text, new UTF8Encoding(false), ct);
            ct.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static string? Fingerprint(byte[]? bytes) => bytes is null ? null : Convert.ToHexString(SHA256.HashData(bytes));
}

public sealed class TranslationDocument
{
    public EditableDocument Document { get; }
    private readonly JsonObject _json;
    public IReadOnlyList<TextUnit> Lines { get; }

    private TranslationDocument(EditableDocument document, JsonObject json, IReadOnlyList<TextUnit> lines)
    { Document = document; _json = json; Lines = lines; }

    public static async Task<TranslationDocument> OpenAsync(string path, CancellationToken ct)
    {
        var document = await EditableDocument.OpenAsync(path, ct);
        var file = JsonSerializer.Deserialize(document.Text, VntJson.Context.TranslationFile)
            ?? throw new VntException("The translation file is empty.");
        if (file.FormatVersion > JsonFiles.CurrentFormatVersion) throw new VntException("Update vnt to open this newer file format.");
        var json = JsonNode.Parse(document.Text, documentOptions: new JsonDocumentOptions
            { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }) as JsonObject
            ?? throw new VntException("Invalid translation file.");
        return new(document, json, file.Units);
    }

    public string Serialize(IReadOnlyList<TextUnit> edited)
    {
        if (edited.Count != Lines.Count) throw new VntException("The line count changed. Reload the script.");
        var json = (JsonObject)_json.DeepClone();
        var units = json["units"]!.AsArray();
        for (int i = 0; i < edited.Count; i++)
        {
            var before = Lines[i]; var after = edited[i];
            if (after.Id != before.Id || after.Source != before.Source)
                throw new VntException("Original text and line IDs cannot be edited.");
            var node = units[i]!.AsObject();
            string translation = after.Translation;
            var status = translation.Length == 0 ? TranslationStatus.Untranslated
                : translation != before.Translation ? TranslationStatus.Reviewed : after.Status;
            node["translation"] = translation;
            node["status"] = status.ToString().ToLowerInvariant();
            if (translation.Length == 0) node.Remove("origin");
        }
        return json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }
}
