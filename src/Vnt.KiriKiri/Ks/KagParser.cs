using System.Text;

namespace Vnt.KiriKiri.Ks;

/// <summary>A tag attribute and where its value is in the script.</summary>
/// <param name="ValueStart">Where the value starts, after any opening quote.</param>
/// <param name="Quote">The quote around the value, or null when it has none.</param>
internal sealed record KagAttribute(string Name, string Value, int ValueStart, int ValueLength, char? Quote);

/// <summary>A tag (<c>[name a=1]</c>, or a whole <c>@name a=1</c> line) with its attributes.</summary>
/// <param name="Raw">The tag in bracket form, <c>[name a=1]</c>, whichever way it was written.</param>
internal sealed record KagTag(string Name, string Raw, IReadOnlyList<KagAttribute> Attributes);

/// <summary>A message's speaker, and where the name the game shows is written.</summary>
/// <param name="Name">The name translators see, which <c>names.json</c> translates.</param>
/// <param name="Start">Where the shown name starts in the script, or where an English one is inserted.</param>
/// <param name="Length">The shown name's length; 0 when an English one is inserted.</param>
/// <param name="Quote">For a tag attribute, the quote around its value.</param>
/// <param name="InText">Written in the text of a line-mode name line (<c>【name/shown】</c>), not in a tag attribute.</param>
/// <param name="Prefix">Written before an English name: <c>/</c> when a name line shows the speaker's own name.</param>
/// <param name="Hidden">The game shows no name (a blank shown name): the name is context for translators and stays.</param>
/// <param name="Tag">For a name tag: the tag's name as written, such as <c>name</c>.</param>
/// <param name="Attribute">For a name tag: the attribute holding the name, such as <c>fn</c>.</param>
/// <param name="SpanStart">Where the whole name tag, or line-mode name line, starts.</param>
/// <param name="SpanEnd">Where it ends (after <c>]</c> or <c>】</c>).</param>
/// <param name="Lookup">For a line-mode name line: the name the game looks the character up by, before any <c>/</c>.</param>
internal sealed record KagSpeaker(
    string Name, int Start, int Length, char? Quote, bool InText = false, string Prefix = "", bool Hidden = false,
    string? Tag = null, string? Attribute = null, int SpanStart = -1, int SpanEnd = -1, string? Lookup = null);

/// <summary>A message: text shown together, with its inline tags, and where it is in the script.</summary>
/// <param name="Label">The label it's under (without <c>*</c> and the save title), or null before the first label.</param>
/// <param name="Index">Its position among the messages under that label.</param>
/// <param name="Start">The first text character.</param>
/// <param name="End">Just after the last text character.</param>
/// <param name="StartsLine">Nothing but tabs comes before it on its line, so a leading <c>*</c>, <c>;</c> or <c>@</c> would change the line's meaning.</param>
/// <param name="Source">The text for translators (see <see cref="KagParser"/>).</param>
/// <param name="Speaker">The speaker, from a name tag just before the message or, in line mode, the page's name line.</param>
/// <param name="LineMode">The script is in line mode (see <see cref="KagParser"/>), where a leading <c>【</c> starts a name.</param>
internal sealed record KagMessage(
    string? Label, int Index, int Start, int End, bool StartsLine, string Source, KagSpeaker? Speaker, bool LineMode = false);

/// <summary>
/// Finds the messages in a KAG scenario (<c>.ks</c>). KAG is line-based:
/// <list type="bullet">
/// <item>lines starting with <c>;</c> are comments, <c>*</c> labels (<c>*name|save title</c>) and <c>@</c> a single tag;</item>
/// <item>other lines mix text and <c>[tags]</c>, where <c>[[</c> is a literal bracket and leading tabs are ignored;</item>
/// <item><c>iscript</c>…<c>endscript</c> (TJS) and <c>macro</c>…<c>endmacro</c> blocks hold no text to translate.</item>
/// </list>
/// A message runs from its first text character to the first tag that isn't an inline one (usually a click wait
/// such as <c>[p]</c> or a game's own page macro). In the text translators see, <c>[r]</c> is a line break, ruby
/// (<c>[ruby text=よみ]字</c>, or <c>[字'よみ]</c> and <c>[字|よみ]</c>) is shown as <c>[よみ]字</c> like in <c>.scn</c>
/// files, and other inline tags become <c>{[tag]}</c> placeholders.
/// <para>
/// <b>Line mode</b> (KAGEX's <c>linemode</c>, seen in SINCLIENT, dev-docs/games/sinclient.md): the line ends do the
/// work of click waits. A line on its own like <c>【name/shown name】</c> names the speaker of the page, which runs to
/// the next blank line. Each text line is a message, with a click after it in novel mode or a new row in window mode;
/// <c>[nor]</c> cancels the next line end, so the line after it belongs to the same message. A script is read this way
/// when it has a name line or a <c>[nor]</c>.
/// </para>
/// </summary>
internal static class KagParser
{
    /// <summary>Tags that can appear inside a message; any other tag after text ends the message.</summary>
    private static readonly HashSet<string> InlineTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "r", "l", "ruby", "font", "resetfont", "ch", "emb", "graph", "wc", "wait", "nowait", "endnowait",
        "delay", "style", "resetstyle",
    };

    /// <summary>Tags that name the speaker of the next message, with the attributes that hold the name, in order.</summary>
    private static readonly Dictionary<string, string[]> NameTags = new(StringComparer.OrdinalIgnoreCase)
    {
        ["name"] = ["text", "t", "fn", "name", "n"],
        ["nm"] = ["t", "text", "name", "n"],
        ["speaker"] = ["name", "text", "t", "n"],
        ["talk"] = ["name", "text", "t", "n"],
        ["cn"] = ["name", "text", "t", "n"],
        ["名前"] = ["name", "text", "t", "n"],
    };

    public static List<KagMessage> Parse(string text) => new Scanner(text, UsesLineMode(text)).Run();

    /// <summary>Whether a script is in line mode: a line other than a comment is a name line or has a <c>[nor]</c>.</summary>
    internal static bool UsesLineMode(string text)
    {
        foreach (string line in text.Split('\n'))
        {
            string content = line.TrimStart('\t').TrimEnd();
            if (content.StartsWith(';'))
            {
                continue;
            }

            if ((content.StartsWith('【') && content.EndsWith('】')) || content.Contains("[nor]", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// A ruby tag's text and reading, or null: KAGEX writes <c>[字'よみ]</c> for a reading over the whole text and
    /// <c>[字|よ,み]</c> for one per character, with the text in the tag's name.
    /// </summary>
    internal static (string Text, string Reading)? RubyTag(string tagName)
    {
        int split = tagName.IndexOf('|', StringComparison.Ordinal);
        if (split <= 0)
        {
            split = tagName.IndexOf('\'', StringComparison.Ordinal);
        }

        return split > 0 ? (tagName[..split], tagName[(split + 1)..]) : null;
    }

    /// <summary>
    /// Where the tag starting at <paramref name="start"/> (a <c>[</c>) closes, or -1 when it doesn't close on this line.
    /// Like KAG, a quote only quotes when it starts an attribute value (right after <c>=</c>), so a stray quote
    /// elsewhere, such as the doubled one in <c>charac="…"" leftc="92"</c> found in a real game, doesn't hide the
    /// closing bracket.
    /// </summary>
    internal static int FindTagEnd(string text, int start, int lineEnd)
    {
        for (int i = start + 1; i < lineEnd; i++)
        {
            char c = text[i];
            if (c == ']')
            {
                return i;
            }

            if (c != '=')
            {
                continue;
            }

            int value = i + 1;
            while (value < lineEnd && text[value] is ' ' or '\t')
            {
                value++;
            }

            if (value < lineEnd && text[value] is '"' or '\'')
            {
                int close = text.IndexOf(text[value], value + 1, lineEnd - value - 1);
                if (close < 0)
                {
                    return -1;
                }

                i = close;
            }
        }

        return -1;
    }

    /// <summary>Reads a tag's name and attributes from its inside (between the brackets, or after <c>@</c>).</summary>
    internal static KagTag ParseTag(string text, int innerStart, int innerEnd)
    {
        int i = innerStart;
        while (i < innerEnd && char.IsWhiteSpace(text[i]))
        {
            i++;
        }

        int nameStart = i;
        while (i < innerEnd && !char.IsWhiteSpace(text[i]) && text[i] != '=')
        {
            i++;
        }

        string name = text[nameStart..i];
        var attributes = new List<KagAttribute>();
        while (i < innerEnd)
        {
            while (i < innerEnd && char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            int attributeStart = i;
            while (i < innerEnd && !char.IsWhiteSpace(text[i]) && text[i] != '=')
            {
                i++;
            }

            string attribute = text[attributeStart..i];
            while (i < innerEnd && char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            if (i >= innerEnd || text[i] != '=')
            {
                if (attribute.Length > 0)
                {
                    attributes.Add(new KagAttribute(attribute, "", i, 0, null));
                }

                continue;
            }

            i++;
            while (i < innerEnd && char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            if (i < innerEnd && text[i] is '"' or '\'')
            {
                char quote = text[i];
                int valueStart = i + 1;
                int close = text.IndexOf(quote, valueStart);
                int valueEnd = close < 0 || close > innerEnd ? innerEnd : close;
                attributes.Add(new KagAttribute(attribute, text[valueStart..valueEnd], valueStart, valueEnd - valueStart, quote));
                i = Math.Min(innerEnd, valueEnd + 1);
            }
            else
            {
                int valueStart = i;
                while (i < innerEnd && !char.IsWhiteSpace(text[i]))
                {
                    i++;
                }

                attributes.Add(new KagAttribute(attribute, text[valueStart..i], valueStart, i - valueStart, null));
            }
        }

        return new KagTag(name, $"[{text[innerStart..innerEnd].Trim()}]", attributes);
    }

    private sealed class Scanner(string text, bool lineMode)
    {
        private readonly List<KagMessage> _messages = [];
        private readonly Dictionary<string, int> _labelUses = new(StringComparer.Ordinal);
        private readonly StringBuilder _source = new();
        private readonly StringBuilder _pending = new();

        private string? _label;
        private int _index;
        private string? _block;
        private KagSpeaker? _speaker;

        private int _start = -1;
        private int _end;
        private bool _startsLine;
        private string? _ruby;

        /// <summary>The first inline tag on this line before a message's text, which then belongs to the message.</summary>
        private int _preStart = -1;

        /// <summary>Line mode: a <c>[nor]</c> on this line, so its end doesn't end the message.</summary>
        private bool _noLineEnd;

        public List<KagMessage> Run()
        {
            int position = 0;
            while (position <= text.Length)
            {
                int lineEnd = text.IndexOf('\n', position);
                if (lineEnd < 0)
                {
                    lineEnd = text.Length;
                }

                int contentEnd = lineEnd > position && text[lineEnd - 1] == '\r' ? lineEnd - 1 : lineEnd;
                ScanLine(position, contentEnd);
                position = lineEnd + 1;
            }

            Close();
            return _messages;
        }

        private void ScanLine(int lineStart, int lineEnd)
        {
            int first = lineStart;
            while (first < lineEnd && text[first] == '\t')
            {
                first++;
            }

            if (first >= lineEnd)
            {
                if (lineMode && _block is null)
                {
                    // A blank line ends the page, and with it the speaker.
                    Close();
                    _speaker = null;
                }

                return;
            }

            if (_start < 0)
            {
                // Inline tags count towards a message only when its text follows on the same line.
                ResetPrefix();
            }

            if (_block is not null)
            {
                if (text[first] is '[' or '@' && BlockName(first, lineEnd) == "end" + _block)
                {
                    _block = null;
                }

                return;
            }

            switch (text[first])
            {
                case ';':
                    return; // A comment: it doesn't interrupt a message.
                case '*':
                    Close();
                    StartLabel(first + 1, lineEnd);
                    return;
                case '@':
                    HandleTag(ParseTag(text, first + 1, lineEnd), first, lineEnd);
                    return;
            }

            // Line mode: a line ending in \ goes on in the next one, on the same row (KAG's line continuation).
            bool continued = lineMode && text[lineEnd - 1] == '\\';
            if (continued)
            {
                lineEnd--;
            }

            int i = first;
            if (lineMode && text[first] == '【' && text.IndexOf('】', first, lineEnd - first) is int nameEnd and > 0)
            {
                Close();
                _speaker = NameLine(first, first + 1, nameEnd);
                i = nameEnd + 1;
            }

            while (i < lineEnd)
            {
                char c = text[i];
                if (c == '[' && i + 1 < lineEnd && text[i + 1] == '[')
                {
                    AddText(i, 2, "[", first);
                    i += 2;
                }
                else if (c == '[' && FindTagEnd(text, i, lineEnd) is int close and >= 0)
                {
                    KagTag tag = ParseTag(text, i + 1, close);
                    if (RubyTag(tag.Name) is ({ } rubyText, { } reading))
                    {
                        AddRuby(i, close + 1, rubyText, reading, first);
                    }
                    else
                    {
                        HandleTag(tag, i, close + 1);
                        if (_block is not null)
                        {
                            return; // The rest of the line belongs to the script or macro.
                        }
                    }

                    i = close + 1;
                }
                else
                {
                    int length = char.IsHighSurrogate(c) && i + 1 < lineEnd && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
                    AddText(i, length, text.Substring(i, length), first);
                    i += length;
                }
            }

            if (lineMode && _start >= 0 && !continued)
            {
                if (_noLineEnd && !IsBlank(_source))
                {
                    // [nor]: the next line goes on in the same message, on a new row.
                    _pending.Append('\n');
                    _noLineEnd = false;
                }
                else
                {
                    // A spacer line (a full-width space and [nor], for an empty row) stays as it is.
                    Close();
                }
            }
        }

        /// <summary>
        /// A line-mode name line, <c>【name】</c> or <c>【name/shown name】</c>: the shown name when there is one, which
        /// an English name replaces, or the name, after which an English one is inserted as the shown name. A blank shown
        /// name shows no name at all, so it stays; <c>【】</c> clears the speaker.
        /// </summary>
        private KagSpeaker? NameLine(int lineStart, int innerStart, int innerEnd)
        {
            string inner = text[innerStart..innerEnd];
            int slash = inner.IndexOf('/', StringComparison.Ordinal);
            int spanEnd = innerEnd + 1;
            if (slash < 0)
            {
                return inner.Length == 0
                    ? null
                    : new KagSpeaker(inner, innerEnd, 0, null, InText: true, Prefix: "/", SpanStart: lineStart, SpanEnd: spanEnd, Lookup: inner);
            }

            string name = inner[..slash];
            string shown = inner[(slash + 1)..];
            return shown.Trim(' ', '　', '\t').Length == 0
                ? (name.Length == 0
                    ? null
                    : new KagSpeaker(name, innerStart, slash, null, InText: true, Hidden: true, SpanStart: lineStart, SpanEnd: spanEnd, Lookup: name))
                : new KagSpeaker(
                    shown, innerStart + slash + 1, shown.Length, null, InText: true, SpanStart: lineStart, SpanEnd: spanEnd,
                    Lookup: name.Length == 0 ? null : name);
        }

        private string? BlockName(int first, int lineEnd)
        {
            int innerStart = first + 1;
            int innerEnd = lineEnd;
            if (text[first] == '[')
            {
                int close = FindTagEnd(text, first, lineEnd);
                innerEnd = close < 0 ? lineEnd : close;
            }

            return ParseTag(text, innerStart, innerEnd).Name.ToLowerInvariant();
        }

        private void StartLabel(int nameStart, int lineEnd)
        {
            int bar = text.IndexOf('|', nameStart, lineEnd - nameStart);
            string name = text[nameStart..(bar < 0 ? lineEnd : bar)].Trim();
            int uses = _labelUses[name] = _labelUses.GetValueOrDefault(name) + 1;
            _label = uses == 1 ? name : $"{name}~{uses}";
            _index = 0;
            _speaker = null;
        }

        /// <param name="position">Where the tag starts: its <c>[</c>, or the <c>@</c> of a tag line.</param>
        /// <param name="end">Where it ends: after its <c>]</c>, or at the end of the tag line.</param>
        private void HandleTag(KagTag tag, int position, int end)
        {
            string name = tag.Name.ToLowerInvariant();
            if (name is "iscript" or "macro")
            {
                Close();
                _block = name == "iscript" ? "script" : "macro";
                return;
            }

            if (lineMode && name == "nor")
            {
                _noLineEnd = _start >= 0;
                return;
            }

            bool inline = InlineTags.Contains(name);
            if (_start >= 0)
            {
                if (inline)
                {
                    AddInlineTag(name, tag);
                    return;
                }

                Close();
            }

            if (inline)
            {
                // Before the text, such as ruby on its first character: part of the message if text follows.
                if (_preStart < 0)
                {
                    _preStart = position;
                }

                AddInlineTag(name, tag);
                return;
            }

            ResetPrefix();
            if (NameTags.TryGetValue(tag.Name, out string[]? attributes)
                && attributes
                    .Select(a => tag.Attributes.FirstOrDefault(x => x.Name.Equals(a, StringComparison.OrdinalIgnoreCase)))
                    .FirstOrDefault(a => a is { Value.Length: > 0 }) is { } attribute)
            {
                _speaker = new KagSpeaker(
                    attribute.Value, attribute.ValueStart, attribute.ValueLength, attribute.Quote,
                    Tag: tag.Name, Attribute: attribute.Name, SpanStart: position, SpanEnd: end);
            }
            else if (NameTags.ContainsKey(tag.Name))
            {
                _speaker = null;
            }
        }

        private void AddInlineTag(string name, KagTag tag)
        {
            switch (name)
            {
                case "r":
                    _pending.Append('\n');
                    break;
                case "ruby":
                    _ruby = tag.Attributes.FirstOrDefault(a => a.Name.Equals("text", StringComparison.OrdinalIgnoreCase))?.Value;
                    break;
                default:
                    _pending.Append('{');
                    AppendEscaped(_pending, tag.Raw);
                    _pending.Append('}');
                    break;
            }
        }

        private void AddText(int position, int length, string value, int firstOnLine)
        {
            Begin(position, firstOnLine);
            if (_ruby is not null)
            {
                _source.Append('[');
                AppendEscaped(_source, _ruby);
                _source.Append(']');
                _ruby = null;
            }

            AppendEscaped(_source, value);
            _end = position + length;
        }

        /// <summary>A KAGEX ruby tag (<see cref="RubyTag"/>): its text, shown with the reading like other ruby.</summary>
        private void AddRuby(int position, int end, string rubyText, string reading, int firstOnLine)
        {
            Begin(position, firstOnLine);
            _source.Append('[');
            AppendEscaped(_source, reading);
            _source.Append(']');
            AppendEscaped(_source, rubyText);
            _end = end;
        }

        /// <summary>Starts the message at its first text, or adds what came since the last text.</summary>
        private void Begin(int position, int firstOnLine)
        {
            if (_start < 0)
            {
                _start = _preStart >= 0 ? _preStart : position;
                _startsLine = _start == firstOnLine;
            }

            _source.Append(_pending);
            _pending.Clear();
        }

        private static bool IsBlank(StringBuilder source) => source.ToString().Trim(' ', '　', '\t').Length == 0;

        private void Close()
        {
            if (_start >= 0)
            {
                string source = _source.ToString();
                if (!IsBlank(_source))
                {
                    _messages.Add(new KagMessage(_label, _index++, _start, _end, _startsLine, source, _speaker, lineMode));
                }
            }

            _start = -1;
            _source.Clear();
            _noLineEnd = false;
            ResetPrefix();

            // A name tag names one message; in line mode the name line names the whole page.
            if (!lineMode)
            {
                _speaker = null;
            }
        }

        private void ResetPrefix()
        {
            _preStart = -1;
            _pending.Clear();
            _ruby = null;
        }

        /// <summary>Doubles braces, which mark placeholders in translator text.</summary>
        private static void AppendEscaped(StringBuilder builder, string value)
        {
            foreach (char c in value)
            {
                builder.Append(c);
                if (c is '{' or '}')
                {
                    builder.Append(c);
                }
            }
        }
    }
}

