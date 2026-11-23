using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vnt.Translation;

/// <summary>What an answer contained: the text for each line number, or why it couldn't be read.</summary>
/// <param name="Error">Set when the answer as a whole couldn't be read.</param>
/// <param name="Duplicates">Line numbers that appeared more than once.</param>
/// <param name="Anchors">The start of the Japanese the model copied for each line number (<see cref="LineAnchor"/>), when it did.</param>
public sealed record ParsedAnswer(
    IReadOnlyDictionary<int, string> Texts, string? Error, IReadOnlySet<int> Duplicates, IReadOnlyDictionary<int, string> Anchors);

/// <summary>
/// Reads <c>{"translations": [{"n": 1, "jp": "…", "text": "…"}]}</c> answers leniently, as local models without structured
/// output may wrap them: thinking text (<c>&lt;think&gt;…&lt;/think&gt;</c>), code fences or words around the JSON.
/// </summary>
public static partial class AnswerReader
{
    public static ParsedAnswer Read(string? reply)
    {
        var texts = new Dictionary<int, string>();
        var duplicates = new HashSet<int>();
        var anchors = new Dictionary<int, string>();
        ParsedAnswer Failed(string error) => new(texts, error, duplicates, anchors);
        if (string.IsNullOrWhiteSpace(reply))
        {
            return Failed("the answer was empty");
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
            return Failed("the answer wasn't JSON");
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
                return Failed("the answer had no \"translations\" list");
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
                else if (item.TryGetProperty("jp", out JsonElement anchor) && anchor.ValueKind == JsonValueKind.String)
                {
                    anchors[n] = anchor.GetString() ?? "";
                }
            }
        }
        catch (JsonException)
        {
            return Failed("the answer wasn't valid JSON");
        }

        return new ParsedAnswer(texts, null, duplicates, anchors);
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
