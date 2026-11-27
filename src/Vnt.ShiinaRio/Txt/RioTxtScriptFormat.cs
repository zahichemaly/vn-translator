using System.Globalization;
using System.Text;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;

namespace Vnt.ShiinaRio.Txt;

/// <summary>
/// Shiina Rio story scripts (<c>*.TXT</c>): <c>【name】</c> speaker lines, message lines, <c>$COMMAND</c> lines and
/// <c>;</c> comments, in Shift-JIS. See <see cref="RioTxtParser"/> for how messages are found.
/// <para>
/// Line IDs number the script's messages: <c>OP001.TXT#0</c> is the first. The scripts have no labels to anchor
/// them.
/// </para>
/// <para>
/// A translated message is written as one line, its rows joined with the engine's line-break code <c>_r</c>, in
/// place of the original's lines; everything else stays byte for byte. The engine can't show some characters, and
/// crashes on braces, so <see cref="CheckTranslation"/> reports them and <see cref="Inject"/> refuses them
/// (dev-docs/games/bloody-rondo.md).
/// </para>
/// </summary>
public sealed class RioTxtScriptFormat : IScriptFormat
{
    /// <summary>
    /// The most the test game's name plate shows: 19 and 20 bytes came out garbled, longer names left it empty, and
    /// 34 bytes crashed the game. The game's own longest name is 18 bytes too.
    /// </summary>
    public const int MaxNameBytes = 18;

    private const string LineBreak = "_r";

    /// <summary>Characters the engine drops, misreads or crashes on, with why.</summary>
    private static readonly (char Character, string Reason)[] Forbidden =
    [
        ('{', "the game crashes on braces"),
        ('}', "the game crashes on braces"),
        ('$', "the game reads '$' as a code and loses the rest of the line"),
        ('_', "'_' starts the game's codes"),
        ('|', "the game doesn't draw '|' correctly"),
        ('\\', "the game draws '\\' as '¥'"),
        ('*', "the game drops '*'"),
        ('+', "the game drops '+'"),
        ('@', "the game drops '@'"),
        ('~', "the game drops '~'"),
        ('[', "the game drops '[' and ']'"), // seen in the sixth test game (v2.50)
        (']', "the game drops '[' and ']'"),
    ];

    public string Id => "rio-txt";

    public bool CanHandle(string path) => path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile)
    {
        (_, IReadOnlyList<RioMessage> messages) = RioTxtParser.Parse(data);
        return messages
            .Select(m => new TextUnit
            {
                Id = UnitId(path, m),
                Kind = TextKind.Dialogue,
                Speaker = m.Speaker?.Name,
                Source = m.Source,
                Context = new TextContext(m.Index + 1, Line: m.FirstLine + 1),
            })
            .ToList();
    }

    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile)
    {
        (IReadOnlyList<RioLine> lines, IReadOnlyList<RioMessage> messages) = RioTxtParser.Parse(data);
        var replacements = new Dictionary<int, (int LastLine, byte[] Bytes)>();
        var removed = new HashSet<int>();
        foreach (RioMessage message in messages)
        {
            string id = UnitId(path, message);
            bool translated = content.Translations.TryGetValue(id, out string? translation) && translation != message.Source;
            string? speakerLine = null;
            string? addedSpeakerLine = null;
            if (translated && content.Speakers?.TryGetValue(id, out string? shown) == true)
            {
                // A test line's own speaker: a 【name】 line names the next message only.
                if (shown.Length == 0)
                {
                    if (message.Speaker is { } own)
                    {
                        removed.Add(own.Line);
                    }
                }
                else
                {
                    if (NameProblems(shown) is { Count: > 0 } problems)
                    {
                        throw new VntException($"The speaker name '{shown}' can't be used: {string.Join("; ", problems)}.");
                    }

                    speakerLine = $"【{shown}】";
                    if (message.Speaker is { } own)
                    {
                        replacements[own.Line] = (own.Line, Encode(speakerLine, id));
                    }
                    else
                    {
                        addedSpeakerLine = speakerLine;
                    }
                }
            }
            else if (message.Speaker is { } speaker)
            {
                speakerLine = lines[speaker.Line].Text;
                if (content.Names.TryGetValue(speaker.Name, out string? english) && english != speaker.Name)
                {
                    speakerLine = RenameSpeaker(speakerLine, english, speaker.Name);
                    replacements[speaker.Line] = (speaker.Line, Encode(speakerLine, id));
                }
            }

            if (translated)
            {
                // A translation split into several messages (IScriptFormat.MessageBreak) gets a blank line and the
                // speaker line again before each further part, so the name plate stays.
                string newline = LineBreakAfter(data, lines[message.LastLine]);
                string between = newline + newline + (speakerLine is null ? "" : speakerLine + newline);
                string text = (addedSpeakerLine is null ? "" : addedSpeakerLine + newline) + string.Join(between, ToGameText(translation!, id));
                replacements[message.FirstLine] = (message.LastLine, Encode(text, id));
            }
        }

        if (replacements.Count == 0 && removed.Count == 0)
        {
            return data;
        }

        using var output = new MemoryStream(data.Length + 256);
        for (int i = 0; i < lines.Count; i++)
        {
            if (removed.Contains(i))
            {
                continue; // A speaker line taken away, with its line break.
            }

            RioLine line = lines[i];
            if (replacements.TryGetValue(i, out var replacement))
            {
                output.Write(replacement.Bytes);
                line = lines[replacement.LastLine];
                i = replacement.LastLine;
            }
            else
            {
                output.Write(data, line.Start, line.Length);
            }

            output.Write(data, line.Start + line.Length, line.End - line.Start - line.Length); // the line break
        }

        return output.ToArray();
    }

    public IReadOnlyList<string> CheckTranslation(string translation)
    {
        List<string> problems = CheckCharacters(translation);
        string start = translation.TrimStart(); // the game skipped a message starting with a space and ';'
        if (start.StartsWith(';') || start.StartsWith('【'))
        {
            problems.Add($"a line can't start with '{start[0]}': the game reads it as a {(start[0] == ';' ? "comment" : "speaker name")}");
        }

        return problems;
    }

    /// <summary>
    /// Characters the engine can't show, anywhere it draws text: the forbidden ones and anything outside Shift-JIS.
    /// Also used for choices (<see cref="Scn.RioScnScriptFormat"/>).
    /// </summary>
    internal static List<string> CheckCharacters(string translation)
    {
        var problems = new List<string>();
        foreach ((char character, string reason) in Forbidden)
        {
            if (translation.Contains(character, StringComparison.Ordinal) && !problems.Contains(reason))
            {
                problems.Add(reason);
            }
        }

        string game = ReplaceTypography(translation);
        var missing = game.Where(c => c is not ('\n' or '\r') && !CanEncode(c)).Distinct().ToList();
        if (missing.Count > 0)
        {
            problems.Add(
                $"{string.Join(" ", missing.Select(c => $"'{c}'"))} can't be written in Shift-JIS, the only encoding the " +
                "game reads");
        }

        return problems;
    }

    public IReadOnlyList<string> TranslationRules { get; } =
    [
        "Never use these characters, which the game drops, misreads or crashes on: { } $ _ | \\ * + @ ~ [ ]",
        "Use plain English letters and punctuation only: no accented letters or emoji.",
        "Don't start a line with ';' or '【'.",
    ];

    /// <summary>Curly quotes, the ellipsis and the dash become ASCII before word wrap measures the line.</summary>
    public string PrepareTranslation(string translation) => ReplaceTypography(translation);

    /// <summary>
    /// A translation longer than the window becomes several messages: the game has no size code to draw it smaller,
    /// and shows at most 3 rows (a fourth pushes the first out of the window).
    /// </summary>
    public bool CanSplitMessages => true;

    public IReadOnlyList<string> CheckName(string name) => NameProblems(name);

    /// <summary>
    /// A <c>【name】</c> line names the next message only, so any translated line can get one, lose its own, or have it
    /// replaced (dev-docs/games/bloody-rondo.md: a repeated <c>【name】</c> before each part of a split line kept the name
    /// plate). The added or replaced line is a plain <c>【name】</c>, without the arguments of the line it replaces, so
    /// the name shows (<c>,1</c> after it hides the name plate).
    /// </summary>
    public bool CanSetSpeakers(string path, byte[] data) => true;

    /// <summary>Checks a translated speaker name for the game: its length and its characters.</summary>
    public static IReadOnlyList<string> NameProblems(string name)
    {
        var problems = new List<string>();
        if (!name.All(CanEncode))
        {
            problems.Add("it has characters Shift-JIS can't hold");
        }
        else if (RioText.ShiftJis.GetByteCount(name) > MaxNameBytes)
        {
            problems.Add($"it's longer than {MaxNameBytes} bytes, the most the game's name plate shows");
        }

        if (name.IndexOfAny(['【', '】']) >= 0 || name.Any(c => Forbidden.Any(f => f.Character == c)))
        {
            problems.Add("it has characters the game can't show in a name");
        }

        return problems;
    }

    private static string UnitId(string path, RioMessage message) =>
        $"{path}#{message.Index.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// A translation as the game reads it, one line per message: typographic punctuation in ASCII, rows joined with
    /// <c>_r</c>. There is more than one message when <c>repack</c> split a long translation. Characters the game
    /// can't take make <c>repack</c> stop, naming the line.
    /// </summary>
    internal static IReadOnlyList<string> ToGameText(string translation, string id)
    {
        string text = ReplaceTypography(translation.Replace("\r", "", StringComparison.Ordinal)).Trim();
        foreach ((char character, string reason) in Forbidden)
        {
            if (text.Contains(character, StringComparison.Ordinal))
            {
                throw new VntException($"The translation of {id} has '{character}': {reason}. Run 'vnt validate' to list such lines.");
            }
        }

        var messages = new List<string>();
        foreach (string part in text.Split(IScriptFormat.MessageBreak))
        {
            string message = string.Join(LineBreak, part.Trim().Split('\n').Select(row => row.Trim()));
            if (message.StartsWith(';') || message.StartsWith('【'))
            {
                throw new VntException($"The translation of {id} starts a line with '{message[0]}', which the game would misread.");
            }

            if (message.Length > 0)
            {
                messages.Add(message);
            }
        }

        return messages;
    }

    /// <summary>The line break after a line, as the file writes it; CRLF for the last line of a file without one.</summary>
    private static string LineBreakAfter(byte[] data, RioLine line)
    {
        int end = line.Start + line.Length;
        return line.End > end ? RioText.LenientShiftJis.GetString(data, end, line.End - end) : "\r\n";
    }

    /// <summary>
    /// Shift-JIS has curly quotes, the ellipsis and the dash only in full width, which looks wrong between
    /// half-width letters, so they become ASCII.
    /// </summary>
    internal static string ReplaceTypography(string text) => text
        .Replace('“', '"').Replace('”', '"')
        .Replace('‘', '\'').Replace('’', '\'')
        .Replace("…", "...", StringComparison.Ordinal)
        .Replace("—", "--", StringComparison.Ordinal);

    private static byte[] Encode(string text, string id)
    {
        try
        {
            return RioText.ShiftJis.GetBytes(text);
        }
        catch (EncoderFallbackException ex)
        {
            throw new VntException($"The translation of {id} has characters Shift-JIS can't hold. Run 'vnt validate' to list them.", ex);
        }
    }

    /// <summary>The speaker line with the English name between the brackets; anything after them is kept.</summary>
    private static string RenameSpeaker(string line, string english, string name)
    {
        if (NameProblems(english) is { Count: > 0 } problems)
        {
            throw new VntException($"The speaker name '{english}' (for {name}) can't be used: {string.Join("; ", problems)}.");
        }

        int open = line.IndexOf('【', StringComparison.Ordinal);
        int close = line.IndexOf('】', open + 1);
        return string.Concat(line.AsSpan(0, open + 1), english, line.AsSpan(close));
    }

    private static bool CanEncode(char c)
    {
        try
        {
            RioText.ShiftJis.GetByteCount([c]);
            return !char.IsSurrogate(c);
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }
}
