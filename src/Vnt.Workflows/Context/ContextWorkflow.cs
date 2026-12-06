using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vnt.Core.Projects;
using Vnt.Translation;
using Vnt.Translation.Context;

namespace Vnt.Workflows.Context;

/// <summary>A game's entry, story and characters, fetched from VNDB and not saved yet.</summary>
/// <param name="Raw">VNDB's answer, saved as context/vndb.json.</param>
public sealed record VndbFetch(string Id, VndbGame Game, IReadOnlyList<VndbCharacter> Characters, JsonObject Raw);

/// <summary>What saving a fetch did.</summary>
/// <param name="WroteFiles">context/story.md and context/characters.md were written; false when the user's own were kept.</param>
/// <param name="Names">Speaker names filled from the characters; null when there's no names.json yet.</param>
public sealed record ContextSaved(bool WroteFiles, NameFill? Names);

/// <summary>
/// <c>vnt context</c>: the game's story and characters from VNDB, for the AI model. Only the title or ID is sent.
/// </summary>
public static class ContextWorkflow
{
    /// <summary>VNDB's answer, kept in the context folder.</summary>
    public const string VndbFile = "vndb.json";

    /// <summary>The title to search for when none is given: the game folder's name.</summary>
    public static string DefaultTitle(Project project) => Path.GetFileName(project.Config.GameDirectory.TrimEnd('\\', '/'));

    /// <summary>VNDB's entries matching a title.</summary>
    public static Task<IReadOnlyList<VndbEntry>> SearchAsync(VntServices services, string title, CancellationToken cancellationToken) =>
        services.Vndb.SearchAsync(title, cancellationToken);

    /// <summary>A game's entry and characters from VNDB, by its ID, such as v17.</summary>
    public static async Task<VndbFetch> FetchAsync(VntServices services, string id, CancellationToken cancellationToken)
    {
        (VndbGame game, IReadOnlyList<VndbCharacter> characters, JsonObject raw) = await services.Vndb.FetchAsync(id, cancellationToken);
        return new VndbFetch(id, game, characters, raw);
    }

    /// <summary>The project has context files, written by hand or fetched earlier, which a fetch would replace.</summary>
    public static bool HasContextFiles(Project project)
    {
        string folder = Path.Combine(project.Root, PromptInputs.ContextFolder);
        return File.Exists(Path.Combine(folder, PromptInputs.StoryFile)) || File.Exists(Path.Combine(folder, PromptInputs.CharactersFile));
    }

    /// <summary>
    /// Writes context/vndb.json, context/story.md and context/characters.md, remembers the ID in project.json, and
    /// fills speaker names in names.json. Context files the project already has are replaced only when asked.
    /// </summary>
    /// <param name="replace">Replace the project's own context files with VNDB's.</param>
    public static async Task<ContextSaved> SaveAsync(Project project, VndbFetch fetch, bool replace, CancellationToken cancellationToken)
    {
        string folder = Path.Combine(project.Root, PromptInputs.ContextFolder);
        bool exists = HasContextFiles(project);
        Directory.CreateDirectory(folder);
        await WriteAsync(Path.Combine(folder, VndbFile), Indented(fetch.Raw), cancellationToken);

        bool write = !exists || replace;
        if (write)
        {
            await WriteAsync(Path.Combine(folder, PromptInputs.StoryFile), GameContextWriter.Story(fetch.Game), cancellationToken);
            await WriteAsync(
                Path.Combine(folder, PromptInputs.CharactersFile), GameContextWriter.Characters(fetch.Game, fetch.Characters), cancellationToken);
        }

        await project.UpdateAsync(c => c with { VndbId = fetch.Id }, cancellationToken);
        NameFill? names = await GameContextWriter.FillNamesAsync(project, fetch.Characters, cancellationToken);
        return new ContextSaved(write, names);
    }

    /// <summary>The game as fetched from VNDB, read back from context/vndb.json; null before a fetch, or when it can't be read.</summary>
    public static async Task<VndbGame?> LoadGameAsync(Project project, CancellationToken cancellationToken)
    {
        string path = Path.Combine(project.Root, PromptInputs.ContextFolder, VndbFile);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            await using FileStream stream = File.OpenRead(path);
            JsonNode? root = await JsonNode.ParseAsync(stream, cancellationToken: cancellationToken);
            return root?["vn"] is JsonObject vn
                ? VndbClient.GameFrom(vn, project.Config.VndbId ?? (vn["id"] as JsonValue)?.ToString() ?? "")
                : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null; // Edited by hand into something else: the overview just shows no title.
        }
    }

    /// <summary>VNDB's answer as readable JSON, with Japanese written as it is.</summary>
    private static string Indented(JsonObject json)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions
        {
            Indented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }))
        {
            json.WriteTo(writer);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static Task WriteAsync(string path, string text, CancellationToken cancellationToken) =>
        File.WriteAllTextAsync(path, text.ReplaceLineEndings("\r\n"), new UTF8Encoding(false), cancellationToken);
}
