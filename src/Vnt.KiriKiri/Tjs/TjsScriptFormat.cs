using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.KiriKiri.Text;

namespace Vnt.KiriKiri.Tjs;

/// <summary>
/// The interface text in TJS scripts (<c>*.tjs</c>): the window's menu bar, captions, tooltips and message boxes.
/// <para>
/// Most Japanese in a TJS script is never shown: layer names, debug messages, file names and keys. So only string
/// literals in places that are shown become lines, and only when they hold Japanese:
/// <list type="bullet">
/// <item>arguments of <c>KAGMenuItem</c>, <c>MenuItem</c>, <c>askYesNo</c>, <c>inform</c> and <c>confirm</c>;</item>
/// <item>values of <c>caption</c>, <c>hint</c>, <c>title</c> and <c>message</c>, assigned (<c>.caption = "…"</c>) or in a
/// dictionary (<c>caption:"…"</c>, <c>"caption" =&gt; "…"</c>).</item>
/// </list>
/// A literal counts only when it's the whole value: pieces of <c>"a" + b</c> or <c>"…".sprintf()</c> are left alone.
/// Text that a script also uses as a key (<see cref="FindLookupKeys"/>) is left out by <c>unpack</c>: the first test
/// game finds the picture for each question by its Japanese.
/// </para>
/// <para>
/// Line IDs are <c>path#line.n</c>: the n-th string literal (from 0) that starts on that line, counting every literal,
/// so IDs don't move when the rules above change. In the text translators see, <c>\n</c> is a line break, and tabs,
/// <c>${…}</c> expressions in <c>@"…"</c> strings and <c>%s</c>-style codes are placeholders. Translations are written
/// back with TJS escapes, in a script saved as UTF-16 with a byte order mark.
/// </para>
/// </summary>
public sealed partial class TjsScriptFormat : IScriptFormat
{
    /// <summary>Calls whose string arguments the player sees, with what translators are told about them.</summary>
    private static readonly Dictionary<string, string> DisplayCalls = new(StringComparer.Ordinal)
    {
        ["KAGMenuItem"] = "menu item",
        ["MenuItem"] = "menu item",
        ["askYesNo"] = "yes/no question",
        ["confirm"] = "yes/no question",
        ["inform"] = "message box",
    };

    /// <summary>Properties whose string value the player sees, with what translators are told about them.</summary>
    private static readonly Dictionary<string, string> DisplayProperties = new(StringComparer.Ordinal)
    {
        ["caption"] = "caption",
        ["hint"] = "tooltip",
        ["title"] = "title",
        ["message"] = "message",
    };

    public string Id => "tjs";

    public bool CanHandle(string path) => path.EndsWith(".tjs", StringComparison.OrdinalIgnoreCase);

    public bool UsesLookupKeys => true;

    public IReadOnlyList<string> TranslationRules { get; } =
    [
        "Lines with \"kind\": \"system\" are the game's interface, and their \"note\" says where they appear: a menu " +
        "item, a caption, a tooltip or a message box. Keep them short, like the Japanese.",
        "In interface lines, \"&\" before a letter, as in \"(&S)\", marks a menu's shortcut key. Keep one: put \"&\" " +
        "before a letter of your English, as in \"&Save\", or keep the form \"Save(&S)\".",
    ];

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile)
    {
        int order = 0;
        return Read(path, data)
            .Where(l => l.Note is not null && HasJapanese(l.Source))
            .Select(l => new TextUnit
            {
                Id = l.Id,
                Kind = TextKind.System,
                Source = l.Source,
                Context = new TextContext(++order, Line: l.Line, Note: l.Note),
            })
            .ToList();
    }

    public IReadOnlyCollection<string> FindLookupKeys(string path, byte[] data) =>
        Read(path, data).Where(l => l.IsKey && HasJapanese(l.Source)).Select(l => l.Source).ToHashSet(StringComparer.Ordinal);

    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile)
    {
        if (IsCompiled(data))
        {
            return data;
        }

        string text = KiriKiriText.Decode(data).Text;
        var edits = new List<(int Start, int End, string Replacement)>();
        foreach (Literal literal in Read(path, text))
        {
            if (content.Translations.TryGetValue(literal.Id, out string? translation) && translation != literal.Source)
            {
                edits.Add((literal.Start, literal.End, literal.Write(translation)));
            }
        }

        if (edits.Count == 0)
        {
            return data;
        }

        var result = new StringBuilder(text);
        foreach ((int start, int end, string replacement) in edits.OrderByDescending(e => e.Start))
        {
            result.Remove(start, end - start).Insert(start, replacement);
        }

        return KiriKiriText.Encode(result.ToString());
    }

    /// <summary>Nothing to flag: quotes, backslashes and line breaks are escaped when the text is written.</summary>
    public IReadOnlyList<string> CheckTranslation(string translation) => [];

    /// <summary>Japanese characters: kana, kanji, and full-width forms and punctuation.</summary>
    internal static bool HasJapanese(string text) =>
        text.Any(c => c is (>= '　' and <= 'ヿ') or (>= '㐀' and <= '鿿') or (>= '豈' and <= '﫿') or (>= '＀' and <= '￯'));

    /// <summary>Compiled TJS (bytecode starting with <c>TJS2</c>), which has no text to read.</summary>
    private static bool IsCompiled(byte[] data) => data.AsSpan().StartsWith("TJS2"u8);

    private static List<Literal> Read(string path, byte[] data) =>
        IsCompiled(data) ? [] : Read(path, KiriKiriText.Decode(data).Text);

    /// <summary>Every string literal in the script, with its ID, its text for translators and where it's shown.</summary>
    private static List<Literal> Read(string path, string text)
    {
        List<TjsToken> tokens = TjsLexer.Tokenize(text);
        var literals = new List<Literal>();
        int line = 0, onLine = 0;
        for (int i = 0; i < tokens.Count; i++)
        {
            TjsToken token = tokens[i];
            if (token.Kind != TjsTokenKind.String)
            {
                continue;
            }

            onLine = token.Line == line ? onLine + 1 : 0;
            line = token.Line;
            if (Literal.Parse(token) is not (string body, bool embeddable, char quote) || ToSource(body, embeddable) is not { } source)
            {
                continue; // Not closed on its line, or an expression vnt can't show as a placeholder.
            }

            literals.Add(new Literal(
                $"{path}#{line.ToString(CultureInfo.InvariantCulture)}.{onLine.ToString(CultureInfo.InvariantCulture)}",
                source, token.Start, token.End, token.Line, embeddable, quote, NoteFor(tokens, i), IsKey(tokens, i)));
        }

        return literals;
    }

    /// <summary>What translators are told about a literal the player sees (see the class summary), or null.</summary>
    private static string? NoteFor(List<TjsToken> tokens, int i)
    {
        TjsToken? previous = i > 0 ? tokens[i - 1] : null;
        TjsToken? next = i + 1 < tokens.Count ? tokens[i + 1] : null;

        // The literal must be the whole value: not joined to another literal, added to or called a method on.
        bool wholeValue = (next is null || next is { Kind: TjsTokenKind.Punctuation, Text: "," or ")" or ";" or "]" or "}" or ":" })
            && previous is not { Kind: TjsTokenKind.String };
        if (!wholeValue || previous is not { Kind: TjsTokenKind.Punctuation })
        {
            return null;
        }

        string? note;
        TjsToken? name = i >= 2 ? tokens[i - 2] : null;
        if (previous.Text == "=" && name is { Kind: TjsTokenKind.Identifier } && DisplayProperties.TryGetValue(name.Text, out note))
        {
            return note;
        }

        if (previous.Text == ":" && name is { Kind: TjsTokenKind.Identifier } && DisplayProperties.TryGetValue(name.Text, out note)
            && i >= 3 && tokens[i - 3] is { Kind: TjsTokenKind.Punctuation, Text: "%[" or "," })
        {
            return note;
        }

        if (previous.Text == "=>" && name is { Kind: TjsTokenKind.String } && Literal.Parse(name) is (string key, _, _)
            && DisplayProperties.TryGetValue(key, out note))
        {
            return note;
        }

        if (previous.Text is "(" or "," or "?" or ":"
            && FindOpener(tokens, i) is int open and > 0
            && tokens[open].IsPunctuation("(")
            && tokens[open - 1] is { Kind: TjsTokenKind.Identifier } function
            && DisplayCalls.TryGetValue(function.Text, out note))
        {
            return note;
        }

        return null;
    }

    /// <summary>The bracket that the literal is directly inside, or -1 when it's at the top of a statement.</summary>
    private static int FindOpener(List<TjsToken> tokens, int i)
    {
        int depth = 0;
        for (int j = i - 1; j >= 0; j--)
        {
            TjsToken token = tokens[j];
            if (token.Kind != TjsTokenKind.Punctuation)
            {
                continue;
            }

            switch (token.Text)
            {
                case ")" or "]" or "}":
                    depth++;
                    break;
                case "(" or "[" or "%[" or "{":
                    if (depth == 0)
                    {
                        return j;
                    }

                    depth--;
                    break;
                case ";" when depth == 0:
                    return -1;
            }
        }

        return -1;
    }

    /// <summary>
    /// Whether the literal is used as a key: a dictionary key (<c>"…" =&gt;</c>), an index (<c>["…"]</c>), a
    /// <c>case</c>, or compared with <c>==</c>, <c>!=</c>, <c>===</c> or <c>!==</c>.
    /// </summary>
    private static bool IsKey(List<TjsToken> tokens, int i)
    {
        TjsToken? previous = i > 0 ? tokens[i - 1] : null;
        TjsToken? next = i + 1 < tokens.Count ? tokens[i + 1] : null;
        static bool Compares(TjsToken? token) =>
            token is { Kind: TjsTokenKind.Punctuation, Text: "==" or "!=" or "===" or "!==" };

        return next is { Kind: TjsTokenKind.Punctuation, Text: "=>" }
            || (previous is { Kind: TjsTokenKind.Punctuation, Text: "[" } && next is { Kind: TjsTokenKind.Punctuation, Text: "]" })
            || previous is { Kind: TjsTokenKind.Identifier, Text: "case" }
            || Compares(previous)
            || Compares(next);
    }

    /// <summary>
    /// A literal's contents as translators see them, or null when it holds an expression with braces, which a
    /// placeholder can't show. Escapes are decoded and <c>\n</c> is a line break; tabs and other control escapes,
    /// <c>${…}</c> expressions (as <c>{$…}</c>) and <c>%s</c>-style codes become placeholders; braces are doubled.
    /// </summary>
    internal static string? ToSource(string body, bool embeddable)
    {
        var source = new StringBuilder(body.Length + 8);
        int i = 0;
        while (i < body.Length)
        {
            char c = body[i];
            if (c == '\\' && i + 1 < body.Length)
            {
                char escaped = body[i + 1];
                i += 2;
                switch (escaped)
                {
                    case 'n':
                        source.Append('\n');
                        break;
                    case 'r':
                        break;
                    case 't' or 'a' or 'b' or 'f' or 'v':
                        source.Append("{\\").Append(escaped).Append('}');
                        break;
                    case 'x':
                        int digits = 0;
                        while (i + digits < body.Length && digits < 4 && char.IsAsciiHexDigit(body[i + digits]))
                        {
                            digits++;
                        }

                        if (digits == 0)
                        {
                            AppendText(source, 'x');
                            break;
                        }

                        char value = (char)int.Parse(body.AsSpan(i, digits), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        i += digits;
                        if (char.IsControl(value) && value != '\n')
                        {
                            source.Append("{\\x").Append(((int)value).ToString("X2", CultureInfo.InvariantCulture)).Append('}');
                        }
                        else
                        {
                            AppendText(source, value);
                        }

                        break;
                    default:
                        AppendText(source, escaped);
                        break;
                }
            }
            else if (c == '$' && i + 1 < body.Length && body[i + 1] == '{')
            {
                // In "…" strings too: games fill such templates in later, as the second test game's font licence caption.
                int close = body.IndexOf('}', i + 2);
                string expression = close < 0 ? "" : body[(i + 2)..close];
                if (close < 0 || expression.IndexOfAny(['{', '"', '\'']) >= 0)
                {
                    return null;
                }

                source.Append("{$").Append(expression).Append('}');
                i = close + 1;
            }
            else if (c == '%' && PrintfCode().Match(body, i) is { Success: true, Index: var at } code && at == i)
            {
                source.Append('{').Append(code.Value).Append('}');
                i += code.Length;
            }
            else
            {
                AppendText(source, c);
                i++;
            }
        }

        return source.ToString();
    }

    private static void AppendText(StringBuilder source, char c)
    {
        source.Append(c);
        if (c is '{' or '}')
        {
            source.Append(c);
        }
    }

    /// <summary>A <c>%s</c>-style code, as <c>sprintf</c> reads it.</summary>
    [GeneratedRegex(@"%[-+ #0]*(?:\d+|\*)?(?:\.(?:\d+|\*))?[sdiouxXfeEgGc%]")]
    private static partial Regex PrintfCode();

    /// <summary>A string literal in a script.</summary>
    /// <param name="Start">Its first character (the <c>@</c> of an embeddable string).</param>
    /// <param name="End">Just after its closing quote.</param>
    /// <param name="Note">Where the player sees it, or null when vnt doesn't know it's shown.</param>
    /// <param name="IsKey">Whether it's used to look something up (see <see cref="IsKey(List{TjsToken}, int)"/>).</param>
    private sealed record Literal(
        string Id, string Source, int Start, int End, int Line, bool Embeddable, char Quote, string? Note, bool IsKey)
    {
        /// <summary>The literal's raw contents, whether it's embeddable, and its quote; null when it isn't closed.</summary>
        public static (string Body, bool Embeddable, char Quote)? Parse(TjsToken token)
        {
            bool embeddable = token.Text[0] == '@';
            int open = embeddable ? 1 : 0;
            char quote = token.Text[open];
            return token.Text.Length >= open + 2 && token.Text[^1] == quote
                ? (token.Text[(open + 1)..^1], embeddable, quote)
                : null;
        }

        /// <summary>The literal with <paramref name="translation"/> as its contents, in TJS form.</summary>
        public string Write(string translation)
        {
            var result = new StringBuilder(translation.Length + 8);
            if (Embeddable)
            {
                result.Append('@');
            }

            result.Append(Quote);
            string text = translation.Replace("\r", "", StringComparison.Ordinal);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if ((c == '{' || c == '}') && i + 1 < text.Length && text[i + 1] == c)
                {
                    AppendCharacter(result, c);
                    i++;
                }
                else if (c == '{' && text.IndexOf('}', i + 1) is int end and > 0)
                {
                    AppendCode(result, text[(i + 1)..end]);
                    i = end;
                }
                else
                {
                    AppendCharacter(result, c);
                }
            }

            return result.Append(Quote).ToString();
        }

        /// <summary>A placeholder's code: an escape, an expression or a <c>%s</c> code goes back as it was.</summary>
        private void AppendCode(StringBuilder result, string code)
        {
            if (code.StartsWith('\\') || code.StartsWith('%'))
            {
                result.Append(code);
            }
            else if (code.StartsWith('$'))
            {
                result.Append("${").Append(code.AsSpan(1)).Append('}');
            }
            else
            {
                foreach (char c in "{" + code + "}")
                {
                    AppendCharacter(result, c);
                }
            }
        }

        private void AppendCharacter(StringBuilder result, char c)
        {
            switch (c)
            {
                case '\\':
                    result.Append(@"\\");
                    break;
                case '\n':
                    result.Append(@"\n");
                    break;
                case '\t':
                    result.Append(@"\t");
                    break;
                case '$' or '&' when Embeddable:
                    result.Append('\\').Append(c); // Would start an expression.
                    break;
                default:
                    if (c == Quote)
                    {
                        result.Append('\\').Append(c);
                    }
                    else if (char.IsControl(c))
                    {
                        result.Append(@"\x").Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        result.Append(c);
                    }

                    break;
            }
        }
    }
}
