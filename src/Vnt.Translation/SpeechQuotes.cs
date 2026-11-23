using Vnt.Core;
using Vnt.Core.Projects;

namespace Vnt.Translation;

/// <summary>
/// The quotation marks around spoken lines. A line that is one quotation, 「…」 or 『…』 around all of its text, is
/// sent to the model without the brackets, and vnt puts the project's quotation marks around the English. The model
/// then never writes a quotation mark there: inside its JSON answer each one would have to be escaped (\"), which
/// models get wrong, sometimes leaving bits of the format in the line.
/// </summary>
public sealed class SpeechQuotes
{
    public const string Straight = "straight";
    public const string Curly = "curly";
    public const string Off = "off";

    private SpeechQuotes(string open, string close)
    {
        Open = open;
        Close = close;
    }

    public string Open { get; }

    public string Close { get; }

    /// <summary>The project's quotation marks; null when the setting is <c>off</c>.</summary>
    public static SpeechQuotes? For(TranslationSettings? settings) => (settings?.Quotes ?? Straight).ToLowerInvariant() switch
    {
        Straight => new SpeechQuotes("\"", "\""),
        Curly => new SpeechQuotes("“", "”"),
        Off => null,
        string other => throw new VntException(
            $"Unknown \"quotes\" setting '{other}' in project.json. Use \"{Straight}\", \"{Curly}\" or \"{Off}\"."),
    };

    /// <summary>
    /// The words inside a line that is one quotation: 「…」 or 『…』 around all of its text, spaces outside allowed,
    /// and closing only at the end (not 「…」「…」 or 「…」と言った). Null for any other line.
    /// </summary>
    public static string? Inside(string source)
    {
        string text = source.Trim(' ', '　', '\t', '\r', '\n');
        if (text.Length < 2)
        {
            return null;
        }

        char open = text[0];
        char close = open switch
        {
            '「' => '」',
            '『' => '』',
            _ => '\0',
        };
        if (close == '\0' || text[^1] != close)
        {
            return null;
        }

        string inside = text[1..^1];
        int depth = 0;
        foreach (char c in inside)
        {
            if (c == open)
            {
                depth++;
            }
            else if (c == close && --depth < 0)
            {
                return null; // The first quotation ends before the line does.
            }
        }

        return depth == 0 && inside.Trim(' ', '　').Length > 0 ? inside : null;
    }

    /// <summary>The English with the project's quotation marks around it, replacing any the model added anyway.</summary>
    public string Wrap(string translation) => Open + WithoutQuotes(translation) + Close;

    /// <summary>A translation without its outer quotation marks, as the model sees earlier lines.</summary>
    public string Unwrap(string translation) => WithoutQuotes(translation);

    private string WithoutQuotes(string text)
    {
        string trimmed = text.Trim();
        foreach ((string open, string close) in new[] { (Open, Close), ("\"", "\""), ("“", "”"), ("「", "」"), ("『", "』") })
        {
            if (trimmed.Length >= open.Length + close.Length && trimmed.StartsWith(open, StringComparison.Ordinal)
                && trimmed.EndsWith(close, StringComparison.Ordinal))
            {
                return trimmed[open.Length..^close.Length].Trim();
            }
        }

        return trimmed;
    }
}
