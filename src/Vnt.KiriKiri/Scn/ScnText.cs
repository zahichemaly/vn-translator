using System.Text;
using System.Text.RegularExpressions;

namespace Vnt.KiriKiri.Scn;

/// <summary>
/// Turns .scn message text into translator-friendly text and back. Formatting codes (font, colour, delays, …)
/// become <c>{code}</c> placeholders that translators keep as they are; literal braces are doubled. Line breaks
/// and ruby readings (<c>[ruby]text</c>) stay as plain text, since English translations usually rewrite them.
/// <para>
/// Games store line breaks either as a newline character or as the escape <c>\n</c>; both become a newline
/// for translators, and <see cref="FromTranslation"/> writes them back in the form the file uses.
/// </para>
/// </summary>
public static partial class ScnText
{
    private const string NewlineEscape = @"\n";

    public static string ToSource(string raw)
    {
        var result = new StringBuilder(raw.Length + 8);
        int position = 0;
        foreach (Match match in ControlCode().Matches(raw))
        {
            AppendEscaped(result, raw.AsSpan(position, match.Index - position));
            if (match.Value == NewlineEscape)
            {
                result.Append('\n');
            }
            else
            {
                result.Append('{').Append(match.Value).Append('}');
            }

            position = match.Index + match.Length;
        }

        AppendEscaped(result, raw.AsSpan(position));
        return result.ToString();
    }

    /// <param name="text">A translation in the form <see cref="ToSource"/> produces.</param>
    /// <param name="escapeNewlines">Write line breaks as the escape <c>\n</c> instead of a newline character.</param>
    public static string FromTranslation(string text, bool escapeNewlines = false)
    {
        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if ((c == '{' || c == '}') && i + 1 < text.Length && text[i + 1] == c)
            {
                result.Append(c);
                i++;
            }
            else if (c == '{' && text.IndexOf('}', i + 1) is int end and > 0)
            {
                result.Append(text, i + 1, end - i - 1);
                i = end;
            }
            else if (c == '\n' && escapeNewlines)
            {
                result.Append(NewlineEscape);
            }
            else
            {
                result.Append(c);
            }
        }

        return result.ToString();
    }

    /// <summary>
    /// The text without codes or line breaks, as some games keep it next to the message for text-to-speech and
    /// text search. Line breaks become spaces, since translations are English.
    /// </summary>
    public static string ToPlainText(string text)
    {
        string unescaped = FromTranslation(WithoutPlaceholders(text));
        string withoutCodes = ControlCode().Replace(unescaped, m => m.Value == NewlineEscape ? " " : "");
        return MultipleSpaces().Replace(withoutCodes.Replace('\n', ' '), " ").Trim();
    }

    /// <summary>The text with every <c>{placeholder}</c> removed and doubled braces left in place.</summary>
    public static string WithoutPlaceholders(string text)
    {
        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if ((c == '{' || c == '}') && i + 1 < text.Length && text[i + 1] == c)
            {
                result.Append(c).Append(c);
                i++;
            }
            else if (c == '{' && text.IndexOf('}', i + 1) is int end and > 0)
            {
                i = end;
            }
            else
            {
                result.Append(c);
            }
        }

        return result.ToString();
    }

    /// <summary>Formatting codes the game would recognize in this text. The line-break escape <c>\n</c> isn't one.</summary>
    public static IEnumerable<string> FindCodes(string text) =>
        ControlCode().Matches(text).Select(m => m.Value).Where(code => code != NewlineEscape);

    private static void AppendEscaped(StringBuilder builder, ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            builder.Append(c);
            if (c is '{' or '}')
            {
                builder.Append(c);
            }
        }
    }

    /// <summary>
    /// KiriKiri / KAGEX message formatting codes, following the list documented by VNTextPatch and the message
    /// parser KAGEX games ship (<c>system/TextTagConverter.tjs</c>). Number arguments may end with a semicolon.
    /// </summary>
    [GeneratedRegex("""
        \\.                 # escape sequence (\n is a line break)
        | %f[^;]*;          # font
        | %[bise].          # bold, italic, shadow, edge on/off
        | %\d+;?            # font size
        | %;                # default font size
        | %[BSrCRL]         # big, small, reset, centre, right, left
        | \#[0-9A-Fa-f]{6,8};  # colour
        | %p-?\d*;?         # pitch (may be negative)
        | %[dawt]\d*;?      # delay, wait
        | %D\$[^;]*;        # delay until label
        | %D\d+;?           # delay in milliseconds
        | \$[^;]*;          # eval
        | &[^;]*;           # image
        """, RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex ControlCode();

    [GeneratedRegex(" {2,}", RegexOptions.CultureInvariant)]
    private static partial Regex MultipleSpaces();
}
