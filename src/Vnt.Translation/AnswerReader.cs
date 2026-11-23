using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vnt.Translation;

/// <summary>What an answer contained: the text for each line number, or why it couldn't be read.</summary>
/// <param name="Error">Set when the answer as a whole couldn't be read.</param>
/// <param name="Duplicates">Line numbers that appeared more than once.</param>
public sealed record ParsedAnswer(IReadOnlyDictionary<int, string> Texts, string? Error, IReadOnlySet<int> Duplicates);

/// <summary>
/// Reads <c>{"translations": [{"n": 1, "text": "…"}]}</c> answers leniently, as local models without structured
/// output may wrap them: thinking text (<c>&lt;think&gt;…&lt;/think&gt;</c>), code fences or words around the JSON.
/// </summary>
public static partial class AnswerReader
{
    public static ParsedAnswer Read(string? reply)
    {
        var texts = new Dictionary<int, string>();
        var duplicates = new HashSet<int>();
        if (string.IsNullOrWhiteSpace(reply))
        {
            return new ParsedAnswer(texts, "the answer was empty", duplicates);
        }

        string text = Thinking().Replace(reply, "");
        int closedThinking = text.IndexOf("</think>", StringComparison.OrdinalIgnoreCase);
        if (closedThinking >= 0)
        {
            text = text[(closedThinking + "</think>".Length)..];
        }

        int start = text.IndexOf('{', StringComparison.Ordinal);
        int end = text.LastIndexOf('}');
        if (start < 0 || end < start)
        {
            return new ParsedAnswer(texts, "the answer wasn't JSON", duplicates);
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(text.AsMemory(start, end - start + 1), new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });

            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("translations", out JsonElement list)
                || list.ValueKind != JsonValueKind.Array)
            {
                return new ParsedAnswer(texts, "the answer had no \"translations\" list", duplicates);
            }

            foreach (JsonElement item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !item.TryGetProperty("n", out JsonElement number)
                    || !TryGetNumber(number, out int n)
                    || !item.TryGetProperty("text", out JsonElement value)
                    || value.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                if (!texts.TryAdd(n, value.GetString() ?? ""))
                {
                    duplicates.Add(n);
                }
            }
        }
        catch (JsonException)
        {
            return new ParsedAnswer(texts, "the answer wasn't valid JSON", duplicates);
        }

        return new ParsedAnswer(texts, null, duplicates);
    }

    private static bool TryGetNumber(JsonElement element, out int n)
    {
        n = 0;
        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetInt32(out n),
            JsonValueKind.String => int.TryParse(element.GetString(), out n),
            _ => false,
        };
    }

    [GeneratedRegex(@"<think>.*?</think>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Thinking();
}
