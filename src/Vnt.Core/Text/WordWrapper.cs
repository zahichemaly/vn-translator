using System.Text;

namespace Vnt.Core.Text;

/// <summary>Measures how wide characters are, in pixels or columns.</summary>
public interface ITextMeasurer
{
    double Width(int codePoint);
}

/// <summary>
/// Breaks translations into lines that fit a width, at spaces, so the game never splits a word. Existing line
/// breaks (<c>\n</c>) are kept, placeholders take no space, and a word wider than a whole line is split.
/// </summary>
public static class WordWrapper
{
    public static string Wrap(string text, double maxWidth, ITextMeasurer measurer)
    {
        var lines = new List<string>();
        foreach (string paragraph in text.Split('\n'))
        {
            WrapParagraph(paragraph, maxWidth, measurer, lines);
        }

        return string.Join('\n', lines);
    }

    public static int CountLines(string text, double maxWidth, ITextMeasurer measurer) =>
        Wrap(text, maxWidth, measurer).Split('\n').Length;

    /// <summary>The width of text, with placeholders taking no space.</summary>
    public static double Measure(string text, ITextMeasurer measurer) => Tokens(text, measurer).Sum(t => t.Width);

    private static void WrapParagraph(string paragraph, double maxWidth, ITextMeasurer measurer, List<string> lines)
    {
        double space = measurer.Width(' ');
        var line = new StringBuilder();
        double width = 0;

        foreach (string word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            List<(string Text, double Width)> tokens = Tokens(word, measurer);
            double wordWidth = tokens.Sum(t => t.Width);

            if (line.Length > 0 && width + space + wordWidth <= maxWidth)
            {
                line.Append(' ').Append(word);
                width += space + wordWidth;
                continue;
            }

            if (line.Length > 0)
            {
                lines.Add(line.ToString());
                line.Clear();
                width = 0;
            }

            if (wordWidth <= maxWidth)
            {
                line.Append(word);
                width = wordWidth;
                continue;
            }

            // A word wider than a whole line is split wherever it has to be.
            foreach ((string text, double tokenWidth) in tokens)
            {
                if (line.Length > 0 && width + tokenWidth > maxWidth)
                {
                    lines.Add(line.ToString());
                    line.Clear();
                    width = 0;
                }

                line.Append(text);
                width += tokenWidth;
            }
        }

        lines.Add(line.ToString());
    }

    /// <summary>Characters (by code point) and placeholders, with their widths.</summary>
    private static List<(string Text, double Width)> Tokens(string text, ITextMeasurer measurer)
    {
        var tokens = new List<(string, double)>();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if ((c == '{' || c == '}') && i + 1 < text.Length && text[i + 1] == c)
            {
                tokens.Add((text.Substring(i, 2), measurer.Width(c)));
                i++;
            }
            else if (c == '{' && text.IndexOf('}', i + 1) is int end and > 0)
            {
                tokens.Add((text[i..(end + 1)], 0));
                i = end;
            }
            else if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                tokens.Add((text.Substring(i, 2), measurer.Width(char.ConvertToUtf32(c, text[i + 1]))));
                i++;
            }
            else
            {
                tokens.Add((c.ToString(), measurer.Width(c)));
            }
        }

        return tokens;
    }
}

/// <summary>Widths in columns: one per character, two for full-width (East Asian wide) characters.</summary>
public sealed class FixedWidthMeasurer : ITextMeasurer
{
    public double Width(int codePoint) => IsWide(codePoint) ? 2 : 1;

    private static bool IsWide(int c) =>
        c is >= 0x1100 and <= 0x115F
            or >= 0x2E80 and <= 0x303E
            or >= 0x3041 and <= 0x33FF
            or >= 0x3400 and <= 0x4DBF
            or >= 0x4E00 and <= 0x9FFF
            or >= 0xA000 and <= 0xA4CF
            or >= 0xAC00 and <= 0xD7A3
            or >= 0xF900 and <= 0xFAFF
            or >= 0xFE30 and <= 0xFE4F
            or >= 0xFF00 and <= 0xFF60
            or >= 0xFFE0 and <= 0xFFE6
            or >= 0x20000 and <= 0x3FFFD;
}

/// <summary>Widths in pixels from a font's glyph advances, at a size, plus the game's extra letter spacing.</summary>
public sealed class FontMeasurer(IFontMetrics font, double fontSize, double pitch) : ITextMeasurer
{
    public double Width(int codePoint) => font.AdvancePixels(codePoint, fontSize) + pitch;
}
