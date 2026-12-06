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

    private readonly char _innerOpen;
    private readonly char _innerClose;

    private SpeechQuotes(string open, string close, char innerOpen, char innerClose)
    {
        Open = open;
        Close = close;
        _innerOpen = innerOpen;
        _innerClose = innerClose;
    }

    public string Open { get; }

    public string Close { get; }

    /// <summary>The project's quotation marks; null when the setting is <c>off</c>.</summary>
    public static SpeechQuotes? For(TranslationSettings? settings) => (settings?.Quotes ?? Straight).ToLowerInvariant() switch
    {
        Straight => new SpeechQuotes("\"", "\"", '\'', '\''),
        Curly => new SpeechQuotes("“", "”", '‘', '’'),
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

    /// <summary>
    /// The English with the project's quotation marks around it, replacing any the model added anyway. Double quotes
    /// inside the words become single ones, in the project's style: next to vnt's own marks they would read as
    /// doubled ones, as in <c>""Progenitor"..."</c>. The prompt asks for single quotes there, but models still
    /// write double ones now and then, and asking again costs a request. Apostrophes are left as they are.
    /// </summary>
    public string Wrap(string translation) => Open + WithSingleQuotes(Words(translation)) + Close;

    /// <summary>A translation without its outer quotation marks, as the model sees earlier lines.</summary>
    public string Unwrap(string translation) => Words(translation);

    /// <summary>
    /// The text without quotation marks around all of it. Double quotes at both ends only count when they are one
    /// pair: <c>"Yes" and "no"</c> starts and ends with quotes, but they belong to two different quotations.
    /// </summary>
    private static string Words(string text)
    {
        string trimmed = text.Trim();
        if (trimmed.Length >= 2 && IsDoubleQuote(trimmed[0]) && IsDoubleQuote(trimmed[^1]))
        {
            return Partner(trimmed, Opening(trimmed)) == trimmed.Length - 1 ? trimmed[1..^1].Trim() : trimmed;
        }

        foreach ((char open, char close) in new[] { ('「', '」'), ('『', '』') })
        {
            if (trimmed.Length >= 2 && trimmed[0] == open && trimmed[^1] == close)
            {
                return trimmed[1..^1].Trim();
            }
        }

        return trimmed;
    }

    /// <summary>The words with each double quote turned into the project's single quote, opening or closing.</summary>
    private string WithSingleQuotes(string words)
    {
        bool[] opening = Opening(words);
        char[] chars = words.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (IsDoubleQuote(chars[i]))
            {
                chars[i] = opening[i] ? _innerOpen : _innerClose;
            }
        }

        return new string(chars);
    }

    private static bool IsDoubleQuote(char c) => c is '"' or '“' or '”';

    /// <summary>
    /// Which double quotes open a quotation: “ always and ” never. A straight one opens when it comes at the start,
    /// after a space, a bracket, a dash or another opening quote, and before a word or punctuation; any other closes.
    /// </summary>
    private static bool[] Opening(string text)
    {
        var opening = new bool[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '“')
            {
                opening[i] = true;
            }
            else if (c == '"')
            {
                bool startsHere = i == 0 || char.IsWhiteSpace(text[i - 1])
                    || text[i - 1] is '(' or '[' or '{' or '—' or '–' or '‘' or '“'
                    || (text[i - 1] == '"' && opening[i - 1]);
                opening[i] = startsHere && i + 1 < text.Length && !char.IsWhiteSpace(text[i + 1]);
            }
        }

        return opening;
    }

    /// <summary>The index of the quote that closes the quotation opened at the start of the text, or -1.</summary>
    private static int Partner(string text, bool[] opening)
    {
        int depth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (!IsDoubleQuote(text[i]))
            {
                continue;
            }

            depth += opening[i] ? 1 : -1;
            if (depth <= 0)
            {
                return depth == 0 ? i : -1; // Below 0: the text starts with a closing quote.
            }
        }

        return -1;
    }
}
