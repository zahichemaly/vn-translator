using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;

namespace Vnt.Translation;

/// <summary>What goes into the fixed part of every prompt, read from the project folder.</summary>
/// <param name="Golden">prompt.md as written.</param>
/// <param name="Story">context/story.md, if it exists.</param>
/// <param name="Characters">context/characters.md, if it exists.</param>
/// <param name="Names">Speaker names, most frequent first, as in names.json.</param>
public sealed record PromptInputs(
    string Golden, string? Story, string? Characters, IReadOnlyList<NameEntry> Names, IReadOnlyList<GlossaryTerm> Glossary)
{
    public const string ContextFolder = "context";
    public const string StoryFile = "story.md";
    public const string CharactersFile = "characters.md";

    /// <summary>
    /// Reads prompt.md (creating it from the template first if needed), the context files, names.json (the
    /// translator's copy in translation/, or the imported one) and glossary.json.
    /// </summary>
    public static async Task<PromptInputs> LoadAsync(Project project, string toolDirectory, CancellationToken cancellationToken)
    {
        await GoldenPrompt.EnsureAsync(project.Root, toolDirectory, cancellationToken);
        string golden = await File.ReadAllTextAsync(GoldenPrompt.PathFor(project.Root), cancellationToken);

        string contextFolder = Path.Combine(project.Root, ContextFolder);
        string? story = await ReadOptionalTextAsync(Path.Combine(contextFolder, StoryFile), cancellationToken);
        string? characters = await ReadOptionalTextAsync(Path.Combine(contextFolder, CharactersFile), cancellationToken);

        NamesFile? names = await ReadOptionalAsync(Path.Combine(project.TranslationDirectory, NamesFile.FileName), VntJson.Context.NamesFile, cancellationToken)
            ?? await ReadOptionalAsync(Path.Combine(project.StoreDirectory, NamesFile.FileName), VntJson.Context.NamesFile, cancellationToken);
        GlossaryFile? glossary = await ReadOptionalAsync(Path.Combine(project.Root, GlossaryFile.FileName), VntJson.Context.GlossaryFile, cancellationToken);

        return new PromptInputs(golden, story, characters, names?.Names ?? [], glossary?.Terms ?? []);
    }

    private static async Task<string?> ReadOptionalTextAsync(string path, CancellationToken cancellationToken) =>
        File.Exists(path) && (await File.ReadAllTextAsync(path, cancellationToken)).Trim() is { Length: > 0 } text ? text : null;

    private static async Task<T?> ReadOptionalAsync<T>(string path, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
        where T : class =>
        File.Exists(path) ? await JsonFiles.ReadAsync(path, typeInfo, cancellationToken) : null;
}

/// <summary>
/// Builds the prompts. The fixed part (the system prompt) is identical for every request of a run, so providers
/// can cache it: the golden prompt, the game context, names and glossary, then vnt's own rules and the answer
/// format, last so they stay prominent. Each batch is a user message with its place in the script, the lines
/// before it for continuity, and the numbered lines to translate.
/// </summary>
public sealed class PromptBuilder
{
    private static readonly JsonWriterOptions CompactJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <param name="formatRules">The script formats' own rules (<c>IScriptFormat.TranslationRules</c>).</param>
    /// <param name="lengthBudget">About how many characters fit in the message window, or null without word wrap.</param>
    /// <param name="maxLines">How many rows the message window shows, for the length rule.</param>
    /// <param name="quotes">The quotation marks vnt adds around quoted lines; null when the model writes its own.</param>
    public PromptBuilder(PromptInputs inputs, IReadOnlyList<string> formatRules, int? lengthBudget, int maxLines, SpeechQuotes? quotes = null)
    {
        Quotes = quotes;
        System = BuildSystem(inputs, formatRules, lengthBudget, maxLines, quotes is not null);
        Hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(System)))[..8];
        LengthBudget = lengthBudget;
    }

    /// <summary>The quotation marks vnt adds around quoted lines; null when the model writes its own.</summary>
    public SpeechQuotes? Quotes { get; }

    /// <summary>The fixed instructions, sent as the system prompt.</summary>
    public string System { get; }

    /// <summary>A short hash of <see cref="System"/>, recorded with each translation.</summary>
    public string Hash { get; }

    public int? LengthBudget { get; }

    /// <summary>The answer format, for providers with structured output.</summary>
    public static JsonObject OutputSchema() => new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["translations"] = new JsonObject
            {
                ["type"] = "array",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["n"] = new JsonObject { ["type"] = "integer" },
                        ["jp"] = new JsonObject { ["type"] = "string" },
                        ["text"] = new JsonObject { ["type"] = "string" },
                    },
                    ["required"] = new JsonArray("n", "jp", "text"),
                    ["additionalProperties"] = false,
                },
            },
        },
        ["required"] = new JsonArray("translations"),
        ["additionalProperties"] = false,
    };

    /// <summary>
    /// The user message for a batch: lines are numbered from 1 in the order given. <paramref name="notes"/> explain
    /// what was wrong with a previous answer, for retries.
    /// </summary>
    public string BatchMessage(string script, string? label, IReadOnlyList<TextUnit> context, IReadOnlyList<TextUnit> lines, IReadOnlyList<string>? notes = null)
    {
        var message = new StringBuilder();
        message.Append("Script: ").Append(script).Append('\n');
        if (label is not null)
        {
            message.Append("Scene: ").Append(label).Append('\n');
        }

        if (context.Count > 0)
        {
            message.Append("\nEarlier lines, for context only (don't translate them):\n");
            AppendArray(message, context.Select(u => Line(writer =>
            {
                WriteSpeaker(writer, u);
                bool quoted = WriteSource(writer, u);
                // A note an earlier run stored in place of the English ("[Not translated]") isn't sent as one.
                if (u.IsTranslated && StandInNote.Find(u.Source, u.FinalText) is null)
                {
                    writer.WriteString("translation", quoted ? Quotes!.Unwrap(u.FinalText) : u.FinalText);
                }
            })));
        }

        AppendNotes(message, notes);
        message.Append("\nTranslate these lines:\n");
        AppendArray(message, lines.Select((u, i) => Line(writer =>
        {
            writer.WriteNumber("n", i + 1);
            WriteSpeaker(writer, u);
            if (u.Kind != TextKind.Dialogue)
            {
                writer.WriteString("kind", u.Kind.ToString().ToLowerInvariant());
            }

            if (u.Context.Note is { } note)
            {
                writer.WriteString("note", note);
            }

            WriteSource(writer, u);
        })));
        return message.ToString();
    }

    /// <summary>Whether vnt adds the quotation marks around this line's translation (see <see cref="SpeechQuotes"/>).</summary>
    public bool IsQuoted(TextUnit unit) => Quotes is not null && SpeechQuotes.Inside(unit.Source) is not null;

    /// <summary>
    /// The line's Japanese. A line that is one 「…」 quotation is sent without the brackets and marked quoted, when
    /// vnt adds the quotation marks itself. Returns whether it was.
    /// </summary>
    private bool WriteSource(Utf8JsonWriter writer, TextUnit unit)
    {
        if (Quotes is not null && SpeechQuotes.Inside(unit.Source) is { } inside)
        {
            writer.WriteBoolean("quoted", true);
            writer.WriteString("source", inside);
            return true;
        }

        writer.WriteString("source", unit.Source);
        return false;
    }

    /// <summary>The user message for translating speaker names (<c>vnt translate --names</c>).</summary>
    public string NamesMessage(IReadOnlyList<NameEntry> names, IReadOnlyList<string>? notes = null)
    {
        var message = new StringBuilder();
        message.Append(
            "Translate these speaker names, shown in the game's name box. Romanize personal names (Hepburn, " +
            "without macrons), and translate titles and descriptions such as メイド or 謎の男 into short English. " +
            "\"lines\" is how often the name appears. In your answer, \"jp\" is the start of the Japanese name.\n");
        AppendNotes(message, notes);
        message.Append("\nTranslate these names:\n");
        AppendArray(message, names.Select((name, i) => Line(writer =>
        {
            writer.WriteNumber("n", i + 1);
            writer.WriteString("name", name.Source);
            writer.WriteNumber("lines", name.Lines);
        })));
        return message.ToString();
    }

    private static string BuildSystem(PromptInputs inputs, IReadOnlyList<string> formatRules, int? lengthBudget, int maxLines, bool quotes)
    {
        var system = new StringBuilder();
        system.Append(GoldenPrompt.ForModel(inputs.Golden)).Append("\n\n");

        if (inputs.Story is not null || inputs.Characters is not null)
        {
            system.Append("# The game\n\n");
            if (inputs.Story is not null)
            {
                system.Append("## Story\n\n").Append(inputs.Story.ReplaceLineEndings("\n")).Append("\n\n");
            }

            if (inputs.Characters is not null)
            {
                system.Append("## Characters\n\n").Append(inputs.Characters.ReplaceLineEndings("\n")).Append("\n\n");
            }
        }

        List<NameEntry> names = inputs.Names.Where(n => !string.IsNullOrWhiteSpace(n.Translation)).ToList();
        if (names.Count > 0)
        {
            system.Append("# Names\n\nUse these English names for speakers and characters:\n");
            foreach (NameEntry name in names)
            {
                system.Append("- ").Append(name.Source).Append(": ").Append(name.Translation.Trim()).Append('\n');
            }

            system.Append('\n');
        }

        List<GlossaryTerm> terms = inputs.Glossary.Where(t => t.Source.Length > 0 && t.Translation.Length > 0).ToList();
        if (terms.Count > 0)
        {
            system.Append("# Glossary\n\nAlways translate these terms this way:\n");
            foreach (GlossaryTerm term in terms)
            {
                system.Append("- ").Append(term.Source).Append(": ").Append(term.Translation);
                if (!string.IsNullOrWhiteSpace(term.Note))
                {
                    system.Append(" (").Append(term.Note.Trim()).Append(')');
                }

                system.Append('\n');
            }

            system.Append('\n');
        }

        system.Append(
            "# Rules\n\n" +
            "These rules come from vnt, the tool that puts your translations into the game. Follow them exactly.\n" +
            "- Keep every placeholder in braces, such as {[l]} or {%p-1;}, exactly as written. They are the game's own " +
            "codes. You may move them to where they fit the English sentence, but never change, add or drop one.\n" +
            "- \"{{\" and \"}}\" are literal braces. Write them the same way.\n" +
            "- Write each line as one paragraph, without line breaks: vnt breaks lines to fit the game's message window.\n");
        if (lengthBudget is { } budget)
        {
            system.Append(
                $"- Keep each line within about {budget} characters: the message window shows {maxLines} " +
                (maxLines == 1 ? "row" : "rows") + ". Shorter is better.\n");
        }

        foreach (string rule in formatRules)
        {
            system.Append("- ").Append(rule).Append('\n');
        }

        if (quotes)
        {
            system.Append(
                "- Lines marked \"quoted\": true are spoken lines that the game shows in quotation marks. Translate only " +
                "the words: vnt adds the quotation marks. If the words themselves quote something, use single quotes " +
                "('like this').\n");
        }

        system.Append(
            "- Translate every numbered line, including short ones, sound effects and lines of only punctuation.\n" +
            "- Each numbered line gets exactly one entry, even when it holds several sentences: all of them go in that " +
            "entry's \"text\". Never split a line into two entries or join two lines into one.\n" +
            "- \"Readings\" in square brackets before a word, as in [よ]読む, show how to read it. Don't copy them; " +
            "just translate the word.\n" +
            "- Earlier lines are given for context only. Don't translate them again.\n\n" +
            "# Answer format\n\n" +
            "Answer with JSON only, in this form:\n" +
            "{\"translations\": [{\"n\": 1, \"jp\": \"...\", \"text\": \"...\"}, {\"n\": 2, \"jp\": \"...\", \"text\": \"...\"}]}\n" +
            "Give exactly one entry for every numbered line, in order:\n" +
            "- \"n\": the line's number.\n" +
            "- \"jp\": the first few characters (3 to 5) of that line's \"source\", copied exactly. Write it before the " +
            "English, so you know which line you are translating.\n" +
            "- \"text\": your English for the whole line, and nothing else. A double quote inside it is written \\\".\n" +
            "For example, for the lines {\"n\": 1, \"source\": \"またか。\"} and {\"n\": 2, \"source\": \"看板には『休業』とあった。だから帰った。\"}:\n" +
            "{\"translations\": [{\"n\": 1, \"jp\": \"またか\", \"text\": \"Not again.\"}, {\"n\": 2, \"jp\": \"看板には\", \"text\": \"The sign said \\\"Closed\\\", so we went home.\"}]}\n");
        return system.ToString();
    }

    private static void AppendNotes(StringBuilder message, IReadOnlyList<string>? notes)
    {
        if (notes is { Count: > 0 })
        {
            message.Append("\nYour previous answer for these lines had problems. Fix them this time:\n");
            foreach (string note in notes)
            {
                message.Append("- ").Append(note).Append('\n');
            }
        }
    }

    private static void WriteSpeaker(Utf8JsonWriter writer, TextUnit unit)
    {
        if (unit.Speaker is { } speaker)
        {
            writer.WriteString("speaker", speaker);
        }
    }

    /// <summary>
    /// One JSON object on one line, with Japanese written as it is. The encoder still escapes the ideographic space
    /// that indents many scripts' lines; it's put back as itself, which JSON allows, so prompts stay readable.
    /// </summary>
    private static string Line(Action<Utf8JsonWriter> write)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, CompactJson))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()).Replace("\\u3000", "　", StringComparison.Ordinal);
    }

    private static void AppendArray(StringBuilder message, IEnumerable<string> lines) =>
        message.Append("[\n").AppendJoin(",\n", lines).Append("\n]\n");
}

/// <summary>About how many characters of English fit in the message window, for the prompt's length rule.</summary>
public static class LengthBudget
{
    private const string Sample = "The quick brown fox jumps over the lazy dog, and then says: \"Well, I never saw that coming!\"";

    /// <summary>
    /// Rows × the window's width ÷ the average width of a character of English text, less 10% for rows that end
    /// before the edge. Null without word wrap.
    /// </summary>
    public static int? Characters(WrapSettings? wrap, ITextMeasurer? measurer)
    {
        if (wrap is null || wrap.Mode == WrapMode.Off || measurer is null || wrap.Width <= 0)
        {
            return null;
        }

        double average = WordWrapper.Measure(Sample, measurer) / Sample.Length;
        return average <= 0 ? null : (int)(wrap.Width / average * Math.Max(1, wrap.MaxLines) * 0.9);
    }
}
