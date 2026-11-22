using System.Text;
using System.Text.RegularExpressions;

namespace Vnt.KiriKiri.Scn;

/// <summary>
/// Turns .scn message text into translator-friendly text and back. Formatting codes (font, colour, delays, …)
/// become <c>{code}</c> placeholders that translators keep as they are; literal braces are doubled. Line breaks
/// and ruby readings (<c>[ruby]text</c>) stay as plain text, since English translations usually rewrite them.
/// </summary>
public static partial class ScnText
{
    public static string ToSource(string raw)
    {
        var result = new StringBuilder(raw.Length + 8);
        int position = 0;
        foreach (Match match in ControlCode().Matches(raw))
        {
            AppendEscaped(result, raw.AsSpan(position, match.Index - position));
            result.Append('{').Append(match.Value).Append('}');
            position = match.Index + match.Length;
        }

        AppendEscaped(result, raw.AsSpan(position));
        return result.ToString();
    }

    public static string FromTranslation(string text)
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
            else
            {
                result.Append(c);
            }
        }

        return result.ToString();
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

    /// <summary>Formatting codes the game would recognize in this text.</summary>
    public static IEnumerable<string> FindCodes(string text) => ControlCode().Matches(text).Select(m => m.Value);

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

    /// <summary>KiriKiri / E-mote message formatting codes (based on the list documented by VNTextPatch).</summary>
    [GeneratedRegex("""
        \\.                 # escape sequence
        | %f[^;]*;          # font
        | %[bise].          # bold, italic, shadow, edge on/off
        | %\d+;             # font size
        | %[BSrCRL]         # big, small, reset, centre, right, left
        | \#[0-9A-Fa-f]{6,8};  # colour
        | %[pdw]\d*;        # pitch, delay, wait
        | %D\$[^;]*;        # delay until label
        | %D\d+;?           # delay in milliseconds
        | \$[^;]*;          # eval
        | &[^;]*;           # image
        """, RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex ControlCode();
}
