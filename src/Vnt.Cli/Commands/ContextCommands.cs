using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vnt.Cli.Parsing;
using Vnt.Core;
using Vnt.Core.Projects;
using Vnt.Translation;
using Vnt.Translation.Context;

namespace Vnt.Cli.Commands;

/// <summary><c>vnt context search</c> and <c>vnt context fetch</c>: the game's story and characters from VNDB.</summary>
internal static class ContextCommands
{
    public static async Task<int> RunAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        string action = invocation.Argument("action").ToLowerInvariant();
        IReadOnlyList<string> values = invocation.RepeatedArguments;
        bool replace = invocation.HasOption("replace");
        switch (action)
        {
            case "search":
            {
                Project project = await PipelineCommands.OpenProjectAsync(services, invocation, context, ct);
                string title = values.Count > 0 ? string.Join(' ', values) : DefaultTitle(project);
                await SearchAsync(services, project, title, replace, context, ct);
                return ExitCodes.Success;
            }

            case "fetch":
            {
                string? id = values.Count == 1 ? VndbClient.NormalizeId(values[0]) : null;
                if (id is null)
                {
                    context.Error.WriteLine("error: Give the game's VNDB ID, such as 'vnt context fetch v17'. 'vnt context search' finds it.");
                    return ExitCodes.Usage;
                }

                Project project = await PipelineCommands.OpenProjectAsync(services, invocation, context, ct);
                await FetchAsync(services, project, id, replace, context, ct);
                return ExitCodes.Success;
            }

            default:
                context.Error.WriteLine("error: Use 'vnt context search [<title>]' or 'vnt context fetch <id>'.");
                return ExitCodes.Usage;
        }
    }

    /// <summary>The title to search for when none is given: the game folder's name.</summary>
    public static string DefaultTitle(Project project) => Path.GetFileName(project.Config.GameDirectory.TrimEnd('\\', '/'));

    /// <summary>Lists VNDB's matches and, in a terminal, fetches the one chosen. Returns true when one was fetched.</summary>
    public static async Task<bool> SearchAsync(
        CommandServices services, Project project, string title, bool replace, CommandContext context, CancellationToken ct)
    {
        context.Out.WriteLine($"Searching VNDB for \"{title}\". Only the title is sent.");
        IReadOnlyList<VndbEntry> entries = await services.Vndb.SearchAsync(title, ct);
        if (entries.Count == 0)
        {
            context.Out.WriteLine($"VNDB found nothing for \"{title}\". Try another title: vnt context search <title>");
            return false;
        }

        int idWidth = entries.Max(e => e.Id.Length);
        for (int i = 0; i < entries.Count; i++)
        {
            VndbEntry entry = entries[i];
            string original = entry.Original is { } alt && alt != entry.Title ? $" ({alt})" : "";
            string year = entry.Released is { Length: >= 4 } released ? released[..4] : "";
            string details = string.Join(", ", new[] { year, string.Join(", ", entry.Developers) }.Where(s => s.Length > 0));
            context.Out.WriteLine($"  {i + 1}. {entry.Id.PadRight(idWidth)}  {entry.Title}{original}{(details.Length > 0 ? $" - {details}" : "")}");
        }

        if (!services.Input.IsInteractive)
        {
            context.Out.WriteLine("Fetch one with: vnt context fetch <id>");
            return false;
        }

        while (true)
        {
            context.Out.Write("Number to fetch (Enter to skip): ");
            string answer = services.Input.ReadLine()?.Trim() ?? "";
            if (answer.Length == 0)
            {
                return false;
            }

            if (int.TryParse(answer, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) && number >= 1 && number <= entries.Count)
            {
                await FetchAsync(services, project, entries[number - 1].Id, replace, context, ct);
                return true;
            }

            context.Out.WriteLine($"Type a number from 1 to {entries.Count}, or press Enter to skip.");
        }
    }

    /// <summary>
    /// Writes context/story.md, context/characters.md and context/vndb.json, fills speaker names in names.json, and
    /// remembers the ID in project.json. Context files you already have are replaced only when you agree.
    /// </summary>
    public static async Task FetchAsync(
        CommandServices services, Project project, string id, bool replace, CommandContext context, CancellationToken ct)
    {
        context.Out.WriteLine($"Fetching {id} from VNDB. Only the ID is sent.");
        (VndbGame game, IReadOnlyList<VndbCharacter> characters, JsonObject raw) = await services.Vndb.FetchAsync(id, ct);

        string folder = Path.Combine(project.Root, PromptInputs.ContextFolder);
        Directory.CreateDirectory(folder);
        await WriteAsync(Path.Combine(folder, "vndb.json"), Indented(raw), ct);

        string story = Path.Combine(folder, PromptInputs.StoryFile);
        string cast = Path.Combine(folder, PromptInputs.CharactersFile);
        bool exists = File.Exists(story) || File.Exists(cast);
        if (exists && !replace && !Confirm(services, context,
                $"{PromptInputs.ContextFolder}/{PromptInputs.StoryFile} or {PromptInputs.CharactersFile} already exists. Replace them with VNDB's? [y/N]: "))
        {
            context.Out.WriteLine("Kept your context files. Add --replace to overwrite them with VNDB's.");
        }
        else
        {
            await WriteAsync(story, GameContextWriter.Story(game), ct);
            await WriteAsync(cast, GameContextWriter.Characters(game, characters), ct);
            context.Out.WriteLine(
                $"Wrote {PromptInputs.ContextFolder}/{PromptInputs.StoryFile} and {PromptInputs.ContextFolder}/{PromptInputs.CharactersFile} " +
                $"({characters.Count:N0} characters) for {game.Title}.");
            context.Out.WriteLine("Read them once: VNDB is written by its users, and parts that give away the story are marked.");
        }

        await project.UpdateAsync(c => c with { VndbId = id }, ct);

        NameFill? names = await GameContextWriter.FillNamesAsync(project, characters, ct);
        if (names is null)
        {
            context.Out.WriteLine($"Run 'vnt export', then 'vnt context fetch {id}' again to fill speaker names from VNDB.");
            return;
        }

        if (names.Filled.Count > 0)
        {
            context.Out.WriteLine($"Filled {names.Filled.Count:N0} speaker {(names.Filled.Count == 1 ? "name" : "names")} in names.json:");
            foreach (FilledName name in names.Filled)
            {
                context.Out.WriteLine($"  {name.Speaker} → {name.English} ({name.Match} of {name.Character})");
            }
        }

        if (names.Ambiguous.Count > 0)
        {
            context.Out.WriteLine($"Left empty, since more than one character matches: {string.Join(", ", names.Ambiguous)}");
        }

        if (names.StillEmpty > 0)
        {
            context.Out.WriteLine(
                $"{names.StillEmpty:N0} {(names.StillEmpty == 1 ? "name is" : "names are")} still empty. Translate them with " +
                "'vnt translate --names', then review names.json.");
        }
    }

    private static bool Confirm(CommandServices services, CommandContext context, string question)
    {
        if (!services.Input.IsInteractive)
        {
            return false;
        }

        context.Out.Write(question);
        return services.Input.ReadLine()?.Trim().ToLowerInvariant() is "y" or "yes";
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

    private static Task WriteAsync(string path, string text, CancellationToken ct) =>
        File.WriteAllTextAsync(path, text.ReplaceLineEndings("\r\n"), new UTF8Encoding(false), ct);
}
