using System.Text.RegularExpressions;

namespace Vnt.Core.Text;

/// <summary>
/// A note an AI model sometimes writes in place of a translation, such as "[Not translated]", "[Omitted]",
/// "[Content removed]" or "[Translation unavailable]": the whole English is one bracketed note saying the line wasn't
/// translated. Narrow on purpose, so real English passes: English with brackets in it, a bracketed sound or action
/// ("[Phone rings]"), and a line whose Japanese is itself in brackets.
/// </summary>
public static partial class StandInNote
{
    private static readonly char[] Quotes = ['"', '\'', '“', '”', '‘', '’', '「', '」', '『', '』'];

    /// <summary>The note, when the English is only one; null when it's a translation.</summary>
    /// <param name="source">The Japanese: a note there is the line's own text, not a stand-in.</param>
    public static string? Find(string source, string english)
    {
        if (string.IsNullOrEmpty(english) || english.IndexOfAny(['[', '(']) < 0)
        {
            return null;
        }

        string text = WithoutPlaceholders(english).Trim().Trim(Quotes).Trim();
        Match match = Bracketed().Match(text);
        if (!match.Success || !Note().IsMatch(match.Groups["note"].Value.Trim().TrimEnd('.', '!'))
            || IsBracketed(WithoutPlaceholders(source).Trim()))
        {
            return null;
        }

        return text;
    }

    /// <summary>The text without its <c>{code}</c> placeholders, which a stand-in keeps like any line.</summary>
    private static string WithoutPlaceholders(string text) =>
        string.Concat(Placeholders.Split(text).Where(p => !p.IsPlaceholder).Select(p => p.Text));

    private static bool IsBracketed(string source) =>
        source.Length >= 2 && "[［【〔（(〈《<".Contains(source[0], StringComparison.Ordinal)
        && "]］】〕）)〉》>".Contains(source[^1], StringComparison.Ordinal);

    /// <summary>One note in square brackets or parentheses, and nothing else.</summary>
    [GeneratedRegex(@"^(?:\[(?<note>[^\[\]]+)\]|\((?<note>[^()]+)\))$")]
    private static partial Regex Bracketed();

    /// <summary>
    /// What such a note says: an optional subject ("translation", "content", "this line was"), then that it wasn't
    /// translated ("not translated", "omitted", "removed", "unable to translate"), then optionally why ("for …",
    /// "due to …", "- …").
    /// </summary>
    [GeneratedRegex(
        @"^(?:(?:the|this)\s+)?" +
        @"(?:(?:translation|content|text|lines?|passage|dialogue|scene|section|sentence|original(?:\s+text)?|japanese(?:\s+text)?|(?:explicit|sensitive|adult|sexual|mature)\s+content)\s+)?" +
        @"(?:(?:was|is|were|are|has\s+been|have\s+been)\s+)?" +
        @"(?:not\s+translated|untranslated|untranslatable|left\s+untranslated|omitted|removed|redacted|censored|skipped|withheld|unavailable|not\s+available|not\s+provided|declined|refused" +
        @"|cannot\s+be\s+translated|can't\s+be\s+translated|could\s+not\s+be\s+translated|couldn't\s+be\s+translated|intentionally\s+left\s+blank" +
        @"|no\s+translation(?:\s+(?:available|provided))?" +
        @"|(?:i\s+)?(?:cannot|can't|can\s+not|won't|will\s+not|am\s+unable\s+to|unable\s+to|declined?\s+to|refuse[sd]?\s+to)\s+translate(?:\s+this(?:\s+line)?)?)" +
        @"(?:\s*[-–—:;,(].*|\s+(?:for|due\s+to|per|because|pending)\b.*)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Note();
}
