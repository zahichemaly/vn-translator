using Vnt.Core.Projects;
using Vnt.Translation;
using Vnt.Translation.Context;

namespace Vnt.Workflows;

public static class ContextWorkflow
{
    public static async Task<ContextFetchResult> FetchAsync(VndbClient client, Project project, string id,
        Func<bool> allowReplacement, CancellationToken ct)
    {
        var (game, characters, raw) = await client.FetchAsync(id, ct);
        string folder = Path.Combine(project.Root, PromptInputs.ContextFolder);
        string story = Path.Combine(folder, PromptInputs.StoryFile), cast = Path.Combine(folder, PromptInputs.CharactersFile);
        using var buffer = new MemoryStream();
        using (var writer = new System.Text.Json.Utf8JsonWriter(buffer, new System.Text.Json.JsonWriterOptions
        { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            raw.WriteTo(writer);
        await EditableDocument.WriteTextAsync(Path.Combine(folder, "vndb.json"), System.Text.Encoding.UTF8.GetString(buffer.ToArray()), ct);
        bool written = (!File.Exists(story) && !File.Exists(cast)) || allowReplacement();
        if (written)
        {
            await EditableDocument.WriteTextAsync(story, GameContextWriter.Story(game).ReplaceLineEndings("\r\n"), ct);
            await EditableDocument.WriteTextAsync(cast, GameContextWriter.Characters(game, characters).ReplaceLineEndings("\r\n"), ct);
        }
        await project.UpdateAsync(c => c with { VndbId = id }, ct);
        var names = await GameContextWriter.FillNamesAsync(project, characters, ct);
        return new(game.Title, written, names, characters.Count);
    }
}
