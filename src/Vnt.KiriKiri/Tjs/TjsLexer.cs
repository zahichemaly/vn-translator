namespace Vnt.KiriKiri.Tjs;

internal enum TjsTokenKind
{
    Identifier,
    Number,

    /// <summary>A string literal: <c>"…"</c>, <c>'…'</c>, or an embeddable <c>@"…"</c> / <c>@'…'</c>.</summary>
    String,

    /// <summary>A regular expression literal, <c>/…/flags</c>.</summary>
    Regex,

    /// <summary>An octet literal, <c>&lt;% … %&gt;</c>.</summary>
    Octet,
    Punctuation,
}

/// <summary>A token of a TJS script.</summary>
/// <param name="Start">The first character: for an embeddable string, its <c>@</c>.</param>
/// <param name="End">Just after the last character.</param>
/// <param name="Line">The line of the first character, from 1.</param>
internal sealed record TjsToken(TjsTokenKind Kind, string Text, int Start, int End, int Line)
{
    public bool IsPunctuation(string text) => Kind == TjsTokenKind.Punctuation && Text == text;
}

/// <summary>
/// Splits TJS2 (KiriKiri's script language, close to JavaScript) into tokens, leaving out whitespace and comments.
/// Only as much of the grammar as finding string literals reliably needs: comments (<c>/* */</c> nest in TJS),
/// strings with their escapes and <c>${…}</c> expressions, regular expressions and octet literals, which may hold
/// quote characters that don't start strings.
/// </summary>
internal static class TjsLexer
{
    /// <summary>Operators of more than one character, longest first.</summary>
    private static readonly string[] Operators =
    [
        ">>>=", "===", "!==", "<<=", ">>=", ">>>", "<->", "...", "&&=", "||=",
        "==", "!=", "<=", ">=", "=>", "&&", "||", "++", "--", "+=", "-=", "*=", "/=", "\\=", "%=", "&=", "|=", "^=",
        "<<", ">>", "->", "%[", "::",
    ];

    /// <summary>Keywords after which a <c>/</c> starts a regular expression rather than dividing.</summary>
    private static readonly HashSet<string> RegexKeywords = new(StringComparer.Ordinal)
    {
        "return", "case", "typeof", "in", "instanceof", "delete", "void", "else", "do", "throw", "new", "incontextof",
    };

    public static List<TjsToken> Tokenize(string text)
    {
        var tokens = new List<TjsToken>();
        int line = 1;
        int i = 0;

        void Add(TjsTokenKind kind, int start, int end)
        {
            tokens.Add(new TjsToken(kind, text[start..end], start, end, line));
            line += CountLines(text, start, end);
        }

        while (i < text.Length)
        {
            char c = text[i];
            char next = i + 1 < text.Length ? text[i + 1] : '\0';
            if (c == '\n')
            {
                line++;
                i++;
            }
            else if (char.IsWhiteSpace(c) || c == '﻿')
            {
                i++;
            }
            else if (c == '/' && next == '/')
            {
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }
            }
            else if (c == '/' && next == '*')
            {
                int end = SkipBlockComment(text, i);
                line += CountLines(text, i, end);
                i = end;
            }
            else if (c is '"' or '\'')
            {
                int end = ScanString(text, i, embeddable: false);
                Add(TjsTokenKind.String, i, end);
                i = end;
            }
            else if (c == '@' && next is '"' or '\'')
            {
                int end = ScanString(text, i + 1, embeddable: true);
                Add(TjsTokenKind.String, i, end);
                i = end;
            }
            else if (c == '<' && next == '%')
            {
                int close = text.IndexOf("%>", i + 2, StringComparison.Ordinal);
                int end = close < 0 ? text.Length : close + 2;
                Add(TjsTokenKind.Octet, i, end);
                i = end;
            }
            else if (c == '/' && RegexMayFollow(tokens.Count > 0 ? tokens[^1] : null))
            {
                int end = ScanRegex(text, i);
                Add(TjsTokenKind.Regex, i, end);
                i = end;
            }
            else if (char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(next)))
            {
                int end = i + 1;
                while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] is '.' or '_'))
                {
                    end++;
                }

                Add(TjsTokenKind.Number, i, end);
                i = end;
            }
            else if (IsIdentifierChar(c))
            {
                int end = i + 1;
                while (end < text.Length && (IsIdentifierChar(text[end]) || char.IsAsciiDigit(text[end])))
                {
                    end++;
                }

                Add(TjsTokenKind.Identifier, i, end);
                i = end;
            }
            else
            {
                string? op = Operators.FirstOrDefault(o => string.CompareOrdinal(text, i, o, 0, o.Length) == 0);
                int end = i + (op?.Length ?? 1);
                Add(TjsTokenKind.Punctuation, i, end);
                i = end;
            }
        }

        return tokens;
    }

    /// <summary>Letters, <c>_</c> and any other non-ASCII character: TJS names may be Japanese.</summary>
    private static bool IsIdentifierChar(char c) =>
        char.IsAsciiLetter(c) || c == '_' || (c >= 0x80 && !char.IsWhiteSpace(c) && c != '﻿');

    private static int CountLines(string text, int start, int end) => text.AsSpan(start, end - start).Count('\n');

    /// <summary>Just after the comment that starts at <paramref name="start"/>, counting nested comments.</summary>
    private static int SkipBlockComment(string text, int start)
    {
        int depth = 0;
        int i = start;
        while (i + 1 < text.Length)
        {
            if (text[i] == '/' && text[i + 1] == '*')
            {
                depth++;
                i += 2;
            }
            else if (text[i] == '*' && text[i + 1] == '/')
            {
                i += 2;
                if (--depth == 0)
                {
                    return i;
                }
            }
            else
            {
                i++;
            }
        }

        return text.Length;
    }

    /// <summary>
    /// Just after the string whose opening quote is at <paramref name="quoteAt"/>. A string ends at its line's end
    /// if it isn't closed there. In an embeddable string, <c>${…}</c> holds an expression that may contain quotes.
    /// </summary>
    internal static int ScanString(string text, int quoteAt, bool embeddable)
    {
        char quote = text[quoteAt];
        int i = quoteAt + 1;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '\\')
            {
                i += 2;
            }
            else if (c == quote)
            {
                return i + 1;
            }
            else if (c == '\n')
            {
                return i;
            }
            else if (embeddable && c == '$' && i + 1 < text.Length && text[i + 1] == '{')
            {
                i = SkipExpression(text, i + 2);
            }
            else
            {
                i++;
            }
        }

        return text.Length;
    }

    /// <summary>Just after the <c>}</c> that closes an embedded expression starting at <paramref name="start"/>.</summary>
    private static int SkipExpression(string text, int start)
    {
        int depth = 1;
        int i = start;
        while (i < text.Length && text[i] != '\n')
        {
            char c = text[i];
            if (c is '"' or '\'')
            {
                i = ScanString(text, i, embeddable: false);
                continue;
            }

            if (c == '{')
            {
                depth++;
            }
            else if (c == '}' && --depth == 0)
            {
                return i + 1;
            }

            i++;
        }

        return i;
    }

    /// <summary>A <c>/</c> starts a regular expression where a value is expected, not after one.</summary>
    private static bool RegexMayFollow(TjsToken? previous) => previous switch
    {
        null => true,
        { Kind: TjsTokenKind.Punctuation } => previous.Text is not (")" or "]" or "++" or "--"),
        { Kind: TjsTokenKind.Identifier } => RegexKeywords.Contains(previous.Text),
        _ => false,
    };

    /// <summary>Just after the regular expression starting at <paramref name="start"/> and its flags.</summary>
    private static int ScanRegex(string text, int start)
    {
        bool inClass = false;
        int i = start + 1;
        while (i < text.Length && text[i] != '\n')
        {
            char c = text[i];
            if (c == '\\')
            {
                i += 2;
                continue;
            }

            if (c == '[')
            {
                inClass = true;
            }
            else if (c == ']')
            {
                inClass = false;
            }
            else if (c == '/' && !inClass)
            {
                i++;
                while (i < text.Length && char.IsAsciiLetter(text[i]))
                {
                    i++;
                }

                return i;
            }

            i++;
        }

        return i;
    }
}
