using System.Text;
using System.Text.RegularExpressions;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Text;

namespace Vnt.SystemNNN.Spt;

/// <summary>
/// The text of SystemNNN's compiled scripts (<c>*.spt</c>, see <see cref="SptFile"/>): every message, and the options
/// and questions of the choices.
/// <para>
/// Line IDs are the text's index for messages (<c>spt/a01.spt#12</c>) and the symbol's index for choices
/// (<c>spt/op.spt#s3</c>), as the code names them. A message's speaker is its first line when the next starts speech
/// (<c>名前\r\n「…」</c>). Its Japanese rows, broken and indented by hand, are joined into one line, and the English is
/// wrapped again by <c>repack</c>.
/// </para>
/// <para>
/// Codes start with <c>#</c> (<c>#心</c>, a heart) or <c>%#</c> (<c>%#黄</c>, a colour before a choice's question) and
/// become <c>{placeholders}</c>. A <c>#</c> of the translation's own becomes <c>＃</c>, since the engine would read
/// it as a code.
/// </para>
/// </summary>
internal sealed partial class SptScriptFormat : IScriptFormat
{
    /// <summary>The first characters of speech, after the line with the speaker's name.</summary>
    private const string SpeechStarts = "「『（(";

    /// <summary>The full-width space the scripts indent rows with.</summary>
    private const char Indent = '　';

    public string Id => "nnn-spt";

    public bool CanHandle(string path) => path.EndsWith(".spt", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile)
    {
        SptFile script = Read(path, data);
        var units = new List<TextUnit>();
        var seenTexts = new HashSet<int>();
        var seenSymbols = new HashSet<int>();

        void AddMessage(int index)
        {
            if (seenTexts.Add(index) && ParseMessage(script.Texts[index]) is { Source.Length: > 0 } message)
            {
                units.Add(new TextUnit
                {
                    Id = MessageId(path, index),
                    Kind = TextKind.Dialogue,
                    Speaker = message.Speaker,
                    Source = message.Source,
                    Context = new TextContext(units.Count + 1),
                });
            }
        }

        void AddChoice(int symbol, string? note)
        {
            string text = NnnText.Decode(script.Symbols[symbol]);
            if (seenSymbols.Add(symbol) && text.Length > 0)
            {
                units.Add(new TextUnit
                {
                    Id = ChoiceId(path, symbol),
                    Kind = TextKind.Choice,
                    Source = ToSource(text),
                    Context = new TextContext(units.Count + 1, Note: note),
                });
            }
        }

        // Messages in the order of the code, then the choices: they are in the script's control part, which comes
        // before the messages and doesn't say which message each follows.
        foreach (SptMessage message in script.Commands.OfType<SptMessage>())
        {
            AddMessage(message.Text);
        }

        for (int i = 0; i < script.Texts.Count; i++)
        {
            AddMessage(i); // Texts no message command names, if any.
        }

        foreach (SptChoice choice in script.Commands.OfType<SptChoice>())
        {
            if (choice.Prompt is int prompt)
            {
                AddChoice(prompt, "question shown with the choices");
            }

            foreach (int option in choice.Options)
            {
                AddChoice(option, null);
            }
        }

        return units;
    }

    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile)
    {
        SptFile script = Read(path, data);
        var texts = script.Texts.ToList();
        var symbols = script.Symbols.ToList();
        bool changed = false;

        for (int i = 0; i < texts.Count; i++)
        {
            if (ParseMessage(texts[i]) is not { } message)
            {
                continue;
            }

            string id = MessageId(path, i);
            bool translated = content.Translations.TryGetValue(id, out string? translation)
                && message.Source.Length > 0 && translation != message.Source;
            string? shown = null; // The name to write in place of the speaker's own, or "" for none.
            if (translated && content.Speakers is { } speakers && speakers.TryGetValue(id, out string? set))
            {
                shown = set; // A test patch's name.
            }
            else if (message.Speaker is { } speaker && content.Names.TryGetValue(speaker, out string? name) && name != speaker)
            {
                shown = name;
            }

            if (!translated && shown is null)
            {
                continue;
            }

            byte[] original = texts[i];
            int bodyStart = message.Speaker is null ? 0 : IndexOfLineBreak(original) + 2;
            var bytes = new List<byte>(original.Length + 64);
            if (shown is { Length: > 0 })
            {
                bytes.AddRange(Encode(CheckedName(shown, message.Speaker ?? "a test line"), id));
                bytes.AddRange("\r\n"u8.ToArray());
            }
            else if (shown is null)
            {
                bytes.AddRange(original.AsSpan(0, bodyStart).ToArray()); // The speaker line as it was.
            }

            if (translated)
            {
                string game = ToGame(PrepareTranslation(translation!)).ReplaceLineEndings("\r\n");
                bytes.AddRange(Encode(game, id));
                if (message.EndsWithBreak)
                {
                    bytes.AddRange("\r\n"u8.ToArray());
                }
            }
            else
            {
                bytes.AddRange(original.AsSpan(bodyStart).ToArray());
            }

            texts[i] = [.. bytes];
            changed = true;
        }

        for (int i = 0; i < symbols.Count; i++)
        {
            if (content.Translations.TryGetValue(ChoiceId(path, i), out string? translation)
                && translation != ToSource(NnnText.Decode(symbols[i])))
            {
                string game = ToGame(PrepareTranslation(translation)).ReplaceLineEndings(" ");
                symbols[i] = Encode(game, ChoiceId(path, i));
                changed = true;
            }
        }

        return changed ? script.Build(texts, symbols) : data;
    }

    public IReadOnlyList<string> CheckTranslation(string translation)
    {
        string game = ToGame(PrepareTranslation(translation));
        var missing = game.Where(c => c is not ('\n' or '\r') && !NnnText.CanEncode(c)).Distinct().ToList();
        return missing.Count == 0
            ? []
            : [$"{string.Join(" ", missing.Select(c => $"'{c}'"))} can't be written in Shift-JIS, the only encoding the game reads"];
    }

    public IReadOnlyList<string> TranslationRules { get; } =
    [
        "Use plain English letters and punctuation only: no accented letters or emoji.",
    ];

    /// <summary>Curly quotes, the ellipsis and the dash become ASCII before word wrap measures the line.</summary>
    public string PrepareTranslation(string translation) => translation
        .Replace('“', '"').Replace('”', '"')
        .Replace('‘', '\'').Replace('’', '\'')
        .Replace("…", "...", StringComparison.Ordinal)
        .Replace("—", "--", StringComparison.Ordinal);

    public IReadOnlyList<string> CheckName(string name) => NameProblems(name);

    /// <summary>A message's name is its first row, so any translated message can show another, or none.</summary>
    public bool CanSetSpeakers(string path, byte[] data) => true;

    /// <summary>The English of a translation as the script stores it: codes from their placeholders, and <c>#</c> escaped.</summary>
    internal static string ToGame(string translation)
    {
        var game = new StringBuilder(translation.Length);
        foreach ((string piece, bool isPlaceholder) in Placeholders.Split(translation))
        {
            if (isPlaceholder && Code().Match(piece[1..^1]) is { Success: true } code && code.Length == piece.Length - 2)
            {
                game.Append(code.Value);
            }
            else
            {
                game.Append(piece.Replace("{{", "{", StringComparison.Ordinal).Replace("}}", "}", StringComparison.Ordinal).Replace('#', '＃'));
            }
        }

        return game.ToString();
    }

    /// <summary>Japanese as stored in a script, as a line's source: braces doubled, and codes as placeholders.</summary>
    internal static string ToSource(string game) =>
        Code().Replace(game.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal), m => "{" + m.Value + "}");

    /// <summary>The parts of a message: its speaker, and its rows joined.</summary>
    /// <param name="Speaker">The name on the message's first line, or null for narration.</param>
    /// <param name="Source">The rows after the name, joined without their indents, as a line's source.</param>
    /// <param name="EndsWithBreak">Whether the message ends with a line break, as nearly all do.</param>
    internal sealed record NnnMessage(string? Speaker, string Source, bool EndsWithBreak);

    internal static NnnMessage? ParseMessage(byte[] text)
    {
        List<string> rows = [.. NnnText.Decode(text).Split("\r\n")];
        bool endsWithBreak = rows.Count > 1 && rows[^1].Length == 0;
        if (endsWithBreak)
        {
            rows.RemoveAt(rows.Count - 1);
        }

        string? speaker = null;
        if (rows.Count >= 2 && IsSpeaker(rows[0], rows[1]))
        {
            speaker = rows[0];
            rows.RemoveAt(0);
        }

        var joined = new StringBuilder();
        foreach (string row in rows.Select(r => r.TrimStart(Indent)))
        {
            // Japanese rows join directly. Between ASCII, as in a patch's English, the break stays: the game's own
            // rows never have ASCII on both sides of one.
            if (joined.Length > 0 && row.Length > 0 && joined[^1] < 0x80 && row[0] < 0x80)
            {
                joined.Append('\n');
            }

            joined.Append(row);
        }

        return new NnnMessage(speaker, ToSource(joined.ToString()), endsWithBreak);
    }

    /// <summary>
    /// Whether a message's first row is its speaker's name. The game draws the name as the first row of the message, so
    /// this is a reading of the text: in the game's Japanese, a row followed by speech (<c>名前\r\n「…」</c>) that isn't
    /// a sentence itself (MinDeaD BlooD has one, ending in <c>、</c>). In a patch, where the speech is English, a row of
    /// at most <see cref="NameRowMax"/> characters followed by a row that starts with an ASCII character: the game's own
    /// second rows never do, and English rows wrapped at 48 columns are longer.
    /// </summary>
    internal static bool IsSpeaker(string first, string second)
    {
        if (first.Length == 0 || second.Length == 0 || SpeechStarts.Contains(first[0], StringComparison.Ordinal) || first[0] == Indent)
        {
            return false;
        }

        if (SpeechStarts.Contains(second[0], StringComparison.Ordinal))
        {
            return first.IndexOfAny(['、', '。']) < 0;
        }

        return second[0] < 0x80 && first.Length <= NameRowMax;
    }

    /// <summary>The longest first row taken for a name in front of English (<see cref="IsSpeaker"/>).</summary>
    private const int NameRowMax = 24;

    /// <summary>Why a translated speaker name can't be shown, if it can't.</summary>
    internal static IReadOnlyList<string> NameProblems(string name)
    {
        var problems = new List<string>();
        if (name.Any(c => !NnnText.CanEncode(c)))
        {
            problems.Add("it has characters Shift-JIS can't hold");
        }

        if (name.Contains('\n') || name.Contains('\r'))
        {
            problems.Add("it has a line break");
        }

        if (name.Length > 0 && SpeechStarts.Contains(name[0], StringComparison.Ordinal))
        {
            problems.Add($"it starts with '{name[0]}', which marks speech");
        }

        if (name.Length > NameRowMax)
        {
            problems.Add($"it's longer than {NameRowMax} characters, too long for the message window's first row");
        }

        return problems;
    }

    private static string MessageId(string path, int text) => $"{path}#{text}";

    private static string ChoiceId(string path, int symbol) => $"{path}#s{symbol}";

    private static SptFile Read(string path, byte[] data)
    {
        try
        {
            return SptFile.Read(data);
        }
        catch (InvalidDataException ex)
        {
            throw new VntException($"{path} isn't a SystemNNN script vnt can read: {ex.Message}.");
        }
    }

    private static string CheckedName(string english, string name) =>
        NameProblems(english) is { Count: > 0 } problems
            ? throw new VntException($"The speaker name '{english}' (for {name}) can't be used: {string.Join("; ", problems)}.")
            : english;

    private static byte[] Encode(string text, string id)
    {
        try
        {
            return NnnText.ShiftJis.GetBytes(text);
        }
        catch (EncoderFallbackException ex)
        {
            throw new VntException($"The translation of {id} has characters Shift-JIS can't hold: '{ex.CharUnknown}'.", ex);
        }
    }

    private static int IndexOfLineBreak(byte[] text) => text.AsSpan().IndexOf("\r\n"u8);

    /// <summary>A code: <c>#</c> and the character after it, or <c>%#</c> and the character after that.</summary>
    [GeneratedRegex("%?#.", RegexOptions.CultureInvariant)]
    private static partial Regex Code();
}
