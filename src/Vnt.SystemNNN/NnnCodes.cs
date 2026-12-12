using System.Text;
using System.Text.RegularExpressions;
using Vnt.Core.Text;

namespace Vnt.SystemNNN;

/// <summary>
/// How English is written into SystemNNN text, the scripts' and the settings files' alike: codes and their
/// placeholders, the characters the game can show, and typography made ASCII.
/// <para>
/// A code is <c>#</c> and the character after it (<c>#心</c>, pink), or <c>%#</c> and one (<c>%#黄</c>, a colour
/// for a choice's question). In the game's own text mode the engine reads two bytes after <c>#</c>, so the codes are
/// kanji. In single-byte mode (<c>codeByte 1</c>), which patches use for English (see
/// <see cref="SystemNNNEngine.PatchSettings"/>), it reads one byte, and the same codes are letters: <c>#h</c>,
/// <c>#Y</c>. That mode draws every byte as one character, so Japanese can't be shown, and it has no way to show
/// <c>#</c> itself (dev-docs/games/mindead-blood.md).
/// </para>
/// </summary>
internal static partial class NnnCodes
{
    /// <summary>
    /// The single-byte form of the kanji codes MinDeaD BlooD uses: the engine's single-byte colours are B, U, R, P, G,
    /// C, Y, W and O (black, blue, red, purple, green, cyan, yellow, white, orange), and h is pink (seen in the
    /// game's backlog, where <c>#h</c> stands for <c>#心</c>).
    /// </summary>
    private static readonly Dictionary<char, char> SingleByteCodes = new()
    {
        ['赤'] = 'R',
        ['朱'] = 'O', // Vermilion has no single-byte colour; orange is the nearest.
        ['黄'] = 'Y',
        ['心'] = 'h',
    };

    /// <summary>
    /// Typography made ASCII before word wrap measures a line: curly quotes, the ellipsis, dashes and the no-break space.
    /// </summary>
    public static string Prepare(string translation) => translation
        .Replace('“', '"').Replace('”', '"')
        .Replace('‘', '\'').Replace('’', '\'')
        .Replace("…", "...", StringComparison.Ordinal)
        .Replace("—", "--", StringComparison.Ordinal)
        .Replace('–', '-')
        .Replace(' ', ' ');

    /// <summary>What keeps a translation from showing right: <c>#</c>, and characters other than printable ASCII.</summary>
    public static IReadOnlyList<string> Problems(string translation)
    {
        string text = Text(Prepare(translation));
        var problems = new List<string>();
        if (text.Contains('#'))
        {
            problems.Add("'#' starts a code in the game, which can't show it; write \"number\" or \"No.\" instead");
        }

        var other = text.Where(c => !IsShown(c) && c is not ('#' or '\n' or '\r')).Distinct().ToList();
        if (other.Count > 0)
        {
            problems.Add(
                $"{string.Join(" ", other.Select(c => $"'{c}'"))} can't be shown: the game draws English one byte per " +
                "character, so only plain ASCII letters, digits and punctuation show");
        }

        return problems;
    }

    /// <summary>Instructions for a translator, for what <see cref="Problems"/> checks.</summary>
    public static IReadOnlyList<string> Rules { get; } =
    [
        "Use plain ASCII only: English letters, digits and ordinary punctuation, with no accented letters, emoji or full-width characters.",
        "Don't use '#': write \"number\" or \"No.\" instead.",
    ];

    /// <summary>Whether the game shows the character as itself in single-byte mode: printable ASCII but <c>#</c>.</summary>
    public static bool IsShown(char c) => c is >= ' ' and <= '~' and not '#';

    /// <summary>
    /// A translation as the game stores it: codes from their placeholders (in single-byte mode, their letters; a code
    /// without one is left out), and the translation's own <c>#</c> made harmless: <c>＃</c> in the game's own mode,
    /// left out in single-byte mode, which can't show it.
    /// </summary>
    public static string ToGame(string translation, bool singleByte)
    {
        var game = new StringBuilder(translation.Length);
        foreach ((string piece, bool isPlaceholder) in Placeholders.Split(translation))
        {
            if (isPlaceholder && Code().Match(piece[1..^1]) is { Success: true } code && code.Length == piece.Length - 2)
            {
                game.Append(singleByte ? SingleByte(code.Value) : code.Value);
            }
            else
            {
                string text = Unescape(piece);
                game.Append(singleByte ? text.Replace("#", "", StringComparison.Ordinal) : text.Replace('#', '＃'));
            }
        }

        return game.ToString();
    }

    /// <summary>Text as stored in the game, as a line's source: braces doubled, and codes as placeholders.</summary>
    public static string ToSource(string game) =>
        Code().Replace(game.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal), m => "{" + m.Value + "}");

    /// <summary>A code in single-byte form: as it is when it already is one, else with its letter, or "" when it has none.</summary>
    private static string SingleByte(string code) =>
        code[^1] < 0x80 ? code
        : SingleByteCodes.TryGetValue(code[^1], out char letter) ? code[..^1] + letter
        : "";

    /// <summary>The translation's own text, without its codes, as the game would draw it.</summary>
    private static string Text(string translation) => string.Concat(Placeholders.Split(translation)
        .Where(p => !(p.IsPlaceholder && Code().Match(p.Text[1..^1]) is { Success: true } code && code.Length == p.Text.Length - 2))
        .Select(p => Unescape(p.Text)));

    private static string Unescape(string text) =>
        text.Replace("{{", "{", StringComparison.Ordinal).Replace("}}", "}", StringComparison.Ordinal);

    /// <summary>A code: <c>#</c> and the character after it, or <c>%#</c> and the character after that.</summary>
    [GeneratedRegex("%?#.", RegexOptions.CultureInvariant)]
    private static partial Regex Code();
}
