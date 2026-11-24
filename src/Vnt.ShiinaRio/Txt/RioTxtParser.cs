using System.Text;

namespace Vnt.ShiinaRio.Txt;

internal enum RioLineKind
{
    Blank,

    /// <summary><c>;</c> or <c>;;</c>.</summary>
    Comment,

    /// <summary><c>$NAME,arg,…</c>.</summary>
    Command,

    /// <summary><c>【name】</c>, optionally followed by <c>,args</c>: the speaker of the next message.</summary>
    Speaker,

    /// <summary>Anything else: a row of a message.</summary>
    Message,
}

/// <summary>One line of a script.</summary>
/// <param name="Start">Where the line's bytes start in the file.</param>
/// <param name="Length">The line's length in bytes, without its <c>\r\n</c>.</param>
/// <param name="End">Where the next line starts (or the file ends): the line break is between Start + Length and End.</param>
internal sealed record RioLine(int Start, int Length, int End, string Text, RioLineKind Kind);

/// <summary>A speaker line: <see cref="Name"/> is the text between <c>【</c> and <c>】</c>.</summary>
internal sealed record RioSpeaker(int Line, string Name);

/// <summary>A message: a run of message lines with nothing between them, each one a row in the game.</summary>
/// <param name="Index">Its position among the script's messages, from 0.</param>
/// <param name="Source">The rows for translators, joined with <c>\n</c>: ruby as <c>[よみ]字</c>, literal braces doubled.</param>
internal sealed record RioMessage(int Index, int FirstLine, int LastLine, RioSpeaker? Speaker, string Source);

/// <summary>
/// Reads Shiina Rio story scripts (<c>.TXT</c>, Shift-JIS, one statement per line). Lines are split on their bytes,
/// so a line that isn't changed is written back exactly, whatever its characters.
/// </summary>
internal static class RioTxtParser
{
    private static ReadOnlySpan<char> RubyCode => "_t!";

    /// <summary>The engine's line break inside a message; vnt writes it between the rows of a translation.</summary>
    private static ReadOnlySpan<char> LineBreakCode => "_r";

    public static (IReadOnlyList<RioLine> Lines, IReadOnlyList<RioMessage> Messages) Parse(byte[] data)
    {
        List<RioLine> lines = SplitLines(data);
        var messages = new List<RioMessage>();
        RioSpeaker? speaker = null;
        for (int i = 0; i < lines.Count; i++)
        {
            switch (lines[i].Kind)
            {
                case RioLineKind.Speaker:
                    speaker = new RioSpeaker(i, SpeakerName(lines[i].Text));
                    break;
                case RioLineKind.Message:
                    int last = i;
                    while (last + 1 < lines.Count && lines[last + 1].Kind == RioLineKind.Message)
                    {
                        last++;
                    }

                    string source = string.Join('\n', lines.Skip(i).Take(last - i + 1).Select(l => ToDisplay(l.Text.Trim())));
                    messages.Add(new RioMessage(messages.Count, i, last, speaker, source));
                    speaker = null;
                    i = last;
                    break;
            }
        }

        return (lines, messages);
    }

    /// <summary>The kind of a line, from its first character after any whitespace (full-width spaces included).</summary>
    public static RioLineKind Classify(string text)
    {
        string trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return RioLineKind.Blank;
        }

        return trimmed[0] switch
        {
            ';' => RioLineKind.Comment,
            '$' => RioLineKind.Command,
            '【' when trimmed.Contains('】', StringComparison.Ordinal) => RioLineKind.Speaker,
            _ => RioLineKind.Message,
        };
    }

    public static string SpeakerName(string line)
    {
        int open = line.IndexOf('【', StringComparison.Ordinal);
        int close = line.IndexOf('】', open + 1);
        return line[(open + 1)..close];
    }

    /// <summary>
    /// A row as translators see it: ruby <c>_t!250,2,2,りさ/里紗</c> becomes <c>[りさ]里紗</c>, the line-break code
    /// <c>_r</c> a line break, and literal braces are doubled, since <c>{…}</c> marks placeholders.
    /// </summary>
    public static string ToDisplay(string row)
    {
        var result = new StringBuilder(row.Length);
        int i = 0;
        while (i < row.Length)
        {
            if (TryParseRuby(row, i, out int end, out _, out string display))
            {
                result.Append(display);
                i = end;
                continue;
            }

            if (row.AsSpan(i).StartsWith(LineBreakCode, StringComparison.Ordinal))
            {
                result.Append('\n');
                i += LineBreakCode.Length;
                continue;
            }

            AppendEscaped(result, row[i]);
            i++;
        }

        return result.ToString();
    }

    /// <summary>
    /// Ruby: <c>_t!</c>, a number, the reading's and the base's lengths in characters, the reading, <c>/</c>, then the
    /// base. The reading runs to the <c>/</c>: the test game has readings longer than their stated length
    /// (<c>_t!250,5,4,クリーニング/通常分解</c>) and empty ones (<c>_t!250,4,1,/ブレード刀</c>). A base can itself hold
    /// ruby (once in the test game), which counts as its own base's length.
    /// </summary>
    private static bool TryParseRuby(string text, int start, out int end, out int baseLength, out string display)
    {
        end = start;
        baseLength = 0;
        display = "";
        if (!text.AsSpan(start).StartsWith(RubyCode, StringComparison.Ordinal))
        {
            return false;
        }

        int at = start + RubyCode.Length;
        if (!ReadNumber(text, ref at, out _) || !Expect(text, ref at, ',')
            || !ReadNumber(text, ref at, out _) || !Expect(text, ref at, ',')
            || !ReadNumber(text, ref at, out int baseCount) || !Expect(text, ref at, ',')
            || text.IndexOf('/', at) is not (>= 0 and var slash))
        {
            return false;
        }

        string reading = text[at..slash];
        at = slash + 1;
        var result = new StringBuilder();
        if (reading.Length > 0)
        {
            result.Append('[');
            foreach (char c in reading)
            {
                AppendEscaped(result, c);
            }

            result.Append(']');
        }
        for (int units = 0; units < baseCount;)
        {
            if (at >= text.Length)
            {
                return false;
            }

            if (TryParseRuby(text, at, out int innerEnd, out int innerBase, out string inner) && innerBase > 0)
            {
                result.Append(inner);
                at = innerEnd;
                units += innerBase;
            }
            else
            {
                AppendEscaped(result, text[at]);
                at++;
                units++;
            }
        }

        end = at;
        baseLength = baseCount;
        display = result.ToString();
        return true;
    }

    private static bool ReadNumber(string text, ref int at, out int value)
    {
        int start = at;
        value = 0;
        while (at < text.Length && char.IsAsciiDigit(text[at]) && at - start < 6)
        {
            value = value * 10 + (text[at] - '0');
            at++;
        }

        return at > start;
    }

    private static bool Expect(string text, ref int at, char c)
    {
        if (at < text.Length && text[at] == c)
        {
            at++;
            return true;
        }

        return false;
    }

    private static void AppendEscaped(StringBuilder result, char c)
    {
        if (c is '{' or '}')
        {
            result.Append(c);
        }

        result.Append(c);
    }

    private static List<RioLine> SplitLines(byte[] data)
    {
        var lines = new List<RioLine>();
        int start = 0;
        while (true)
        {
            // 0x0A is never a Shift-JIS trail byte, so splitting on it is safe.
            int newline = Array.IndexOf(data, (byte)'\n', start);
            int end = newline < 0 ? data.Length : newline;
            int length = (end > start && data[end - 1] == '\r' ? end - 1 : end) - start;
            string text;
            try
            {
                text = RioText.ShiftJis.GetString(data, start, length);
            }
            catch (DecoderFallbackException)
            {
                // Bytes .NET's code page 932 can't decode show as U+FFFD; the line's bytes are kept unless it's
                // translated, so nothing is lost.
                text = RioText.LenientShiftJis.GetString(data, start, length);
            }

            lines.Add(new RioLine(start, length, newline < 0 ? data.Length : newline + 1, text, Classify(text)));
            if (newline < 0)
            {
                return lines;
            }

            start = newline + 1;
        }
    }
}
