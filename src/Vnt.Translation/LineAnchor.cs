using System.Text;
using System.Text.RegularExpressions;

namespace Vnt.Translation;

/// <summary>
/// The start of a line's Japanese, which the model copies into each answer entry as <c>"jp"</c> before the English.
/// Copying it makes the model look at the line it is about to translate, so it doesn't drift onto the next one
/// after splitting a long line in two; and when it drifts anyway, the copy no longer fits the line, so vnt sees it.
/// </summary>
/// <remarks>
/// Comparison is loose on purpose: only letters and digits count (no punctuation, brackets or spaces), full-width
/// and half-width forms are the same, placeholders are left out, and a ruby reading may be copied or left out.
/// The first two letters must agree, which two neighbouring lines rarely share.
/// </remarks>
public static partial class LineAnchor
{
    private const int Letters = 2;

    /// <summary>
    /// Whether <paramref name="anchor"/> is the start of <paramref name="source"/>. Missing anchors, and lines or
    /// anchors with no letters to compare (<c>「……」</c>), pass.
    /// </summary>
    public static bool Matches(string source, string? anchor)
    {
        if (anchor is null)
        {
            return true;
        }

        string[] copied = [Comparable(anchor, keepReadings: true), Comparable(anchor, keepReadings: false)];
        string[] line = [Comparable(source, keepReadings: true), Comparable(source, keepReadings: false)];
        return copied.Any(a => line.Any(s => Starts(s, a)));
    }

    /// <summary>The line's first few characters, as shown in a retry note.</summary>
    public static string Start(string source)
    {
        string text = Placeholder().Replace(source, "").Trim(' ', '　', '「', '『', '」', '』', '\n', '\r');
        return text.Length <= 8 ? text : text[..8];
    }

    private static bool Starts(string line, string copied)
    {
        if (line.Length == 0 || copied.Length == 0)
        {
            return true;
        }

        int length = Math.Min(Letters, Math.Min(line.Length, copied.Length));
        return line.AsSpan(0, length).SequenceEqual(copied.AsSpan(0, length));
    }

    private static string Comparable(string text, bool keepReadings)
    {
        text = Placeholder().Replace(text, "");
        text = Reading().Replace(text, keepReadings ? "$1" : "");
        var letters = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormKC))
        {
            if (char.IsLetterOrDigit(c))
            {
                letters.Append(char.ToLowerInvariant(c));
            }
        }

        return letters.ToString();
    }

    /// <summary>A placeholder for the game's codes, such as <c>{[l]}</c>.</summary>
    [GeneratedRegex(@"\{[^{}]*\}")]
    private static partial Regex Placeholder();

    /// <summary>A ruby reading before a word, as in <c>[か　ず　は,1]一葉</c> or <c>[よ]読む</c>.</summary>
    [GeneratedRegex(@"\[([^\[\],]*)(?:,\d+)?\]")]
    private static partial Regex Reading();
}
