using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.KiriKiri.Stand;
using Vnt.KiriKiri.Text;

namespace Vnt.KiriKiri.Tjs;

/// <summary>
/// The interface text in TJS scripts (<c>*.tjs</c>): the window's menu bar, captions, tooltips and message boxes.
/// <para>
/// Most Japanese in a TJS script is never shown: layer names, debug messages, file names and keys. So only string
/// literals in places that are shown become lines, and only when they hold Japanese:
/// <list type="bullet">
/// <item>arguments of <c>KAGMenuItem</c>, <c>MenuItem</c>, <c>askYesNo</c>, <c>inform</c>, <c>confirm</c> and
/// <c>messageBox</c>; the shown arguments of <see cref="DisplayArguments"/>: the caption (second argument) of KAGEX's
/// <c>getSysArgRadioMenu</c> and <c>getSysArgCheckMenuItem</c>, the first argument of <c>createButton</c>, as in KAG's
/// yes/no dialog, the title and prompt of <c>System.inputString</c> and of the font dialog, and the labels and buttons of
/// KAGEX's dialogs; and the caption of each <c>"value:caption"</c> option in the radio menu's list or in a list of
/// <see cref="OptionLists"/> (<see cref="OptionNote"/>);</item>
/// <item>values of <see cref="DisplayProperties"/> (<c>caption</c>, <c>hint</c>, <c>title</c>, <c>message</c>, and a few of
/// KAGEX's), assigned (<c>.caption = "…"</c>) or in a dictionary (<c>caption:"…"</c>, <c>"caption" =&gt; "…"</c>);</item>
/// <item>in the same forms, the messages of question dialogs, keyed <c>Ask…</c> or <c>Done…</c>
/// (<c>AskExit: "終了します"</c>), and values of names ending in <c>HelpText</c>, <c>UnseenText</c>, <c>MessageMap</c> or
/// <c>SpeedSample</c>, or of the dictionary assigned to one (<c>var _editHelpText = %[ "edit" =&gt; "…" ]</c>), and what a
/// function in such a dictionary returns (KAGEX's <c>_errorInformMessageMap</c>);</item>
/// <item>a literal assigned to a variable (<c>var mes = "…";</c>) that the same block then passes whole to one of the
/// calls above, unless it starts with a key and a colon (<c>"InfoApplyOnRestart:…"</c>, which a game looks up);</item>
/// <item>in a scenario chart's data file (<see cref="IsChartData"/>), the flowchart's dates, headings, scene summaries,
/// chapter names, box labels and choices.</item>
/// </list>
/// A literal counts when it's the whole value, a format string included (<c>"ボタン%2d".sprintf(i+1)</c>), or a piece of a
/// shown argument that joins it to code with <c>+</c> (<c>System.title + "はすでに起動しています"</c>), whose note shows
/// the argument (<see cref="PieceNote"/>). A value made only of literals joined with <c>+</c> is one line, with the ID of
/// its first literal: its translation goes in the first, and the others are emptied, so the code around them stays as it
/// was.
/// Text that a script also uses as a key (<see cref="FindLookupKeys"/>) is left out by <c>unpack</c>: the first test
/// game finds the picture for each question by its Japanese.
/// </para>
/// <para>
/// Line IDs are <c>path#line.n</c>: the n-th string literal (from 0) that starts on that line, counting every literal,
/// so IDs don't move when the rules above change. A flowchart scene summary, split over several literals, is one line
/// with the ID of its first. In the text translators see, <c>\n</c> is a line break, and tabs, <c>${…}</c> expressions
/// in <c>@"…"</c> strings and <c>%s</c>-style codes are placeholders. Translations are written back with TJS escapes, in
/// a script saved as UTF-16 with a byte order mark.
/// </para>
/// <para>
/// A script whose sprite viewer draws outfit and expression names as text (<see cref="ShowsKeys"/>) is given the
/// translations of those names (<see cref="StandInfoFormat"/>): a table of them at its end, which its drawing functions
/// look each name up in.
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
        ["messageBox"] = "message box",
    };

    /// <summary>
    /// Calls of which only some arguments are shown: their positions (from 0) and what translators are told. KAGEX's
    /// <c>getSysArgRadioMenu(name, caption, tag, visible, list)</c> and <c>getSysArgCheckMenuItem(name, caption, tag, …)</c>
    /// build the Screen and Troubleshooting menus of SINCLIENT and Beyond Clouds; KAG's yes/no dialog makes its buttons
    /// with <c>createButton("はい", x, y)</c>. KiriKiri asks for text with <c>System.inputString(title, prompt, value)</c>
    /// and a font with <c>Font.doUserSelect(flags, title, prompt, sample)</c>, which KAGEX wraps as
    /// <c>selectFontDoUserSelect</c>. KAGEX's dialogs (<c>sysscn/exmenuintf.tjs</c>: zoom, gamepad buttons, fonts) are
    /// built from <c>PushButton</c>, <c>DefPushButton</c>, <c>AutoCheckBox</c>, <c>RText</c>,
    /// <c>addGroupBox(label, …)</c> and <c>addTrackBar(label, id, x, y, w1, w2, min, max)</c>, and its font dialog
    /// takes its buttons' text from <c>getConfigText(key, default)</c>.
    /// </summary>
    private static readonly Dictionary<string, (int Argument, string Note)[]> DisplayArguments = new(StringComparer.Ordinal)
    {
        ["getSysArgRadioMenu"] = [(1, "menu item")],
        ["getSysArgCheckMenuItem"] = [(1, "menu item")],
        ["createButton"] = [(0, "button")],
        ["inputString"] = [(0, "title of a box that asks for text"), (1, "prompt of a box that asks for text")],
        ["doUserSelect"] = [(1, "title of the font dialog"), (2, "prompt of the font dialog")],
        ["selectFontDoUserSelect"] = [(1, "title of the font dialog"), (2, "prompt of the font dialog")],
        ["getConfigText"] = [(1, "text of the font dialog")],
        ["PushButton"] = [(0, "button")],
        ["DefPushButton"] = [(0, "button")],
        ["AutoCheckBox"] = [(0, "check box")],
        ["RText"] = [(0, "label")],
        ["addGroupBox"] = [(0, "heading of a group of settings")],
        ["addTrackBar"] = [(0, "label of a slider"), (6, "label at a slider's left end"), (7, "label at a slider's right end")],
    };

    /// <summary>
    /// Lists of <c>"value:caption"</c> options held in a variable (<see cref="OptionNote"/>): KAGEX's gamepad dialog
    /// offers the keys a button can stand for from <c>bindList</c> (<c>"escape:ESCキー"</c>).
    /// </summary>
    private static readonly HashSet<string> OptionLists = new(StringComparer.Ordinal) { "bindList" };

    /// <summary>
    /// The note of an option of <c>getSysArgRadioMenu</c>'s list (its fifth argument): a string <c>"value:caption"</c>,
    /// optionally <c>":name:group"</c> after it, which the game splits at its colons. Only the caption is offered, and the
    /// rest of the string is kept; a colon in the translation would split it wrong (<see cref="CheckTranslation(TextUnit, string)"/>).
    /// </summary>
    internal const string OptionNote = "menu item, an option of a list; no \":\", which the game splits options at";

    /// <summary>
    /// Properties whose string value the player sees, with what translators are told about them. The rest are KAGEX's:
    /// the About box's <c>versionstring</c>; the notice a setting shows once changed (<c>SystemArgumentInfo</c>'s
    /// <c>changed:</c>); the font dialog's hint for a font built into the game (<c>comment:</c>), the status line of its
    /// license window (<c>status:</c>) and the tag before those fonts' names (<c>preRendTag</c>); and the movie-quality
    /// menu's caption and options (<c>sysscn/movieqsel.tjs</c>'s <c>menu:</c>, which it makes into <c>"value:caption"</c>
    /// options).
    /// </summary>
    private static readonly Dictionary<string, string> DisplayProperties = new(StringComparer.Ordinal)
    {
        ["caption"] = "caption",
        ["hint"] = "tooltip",
        ["title"] = "title",
        ["message"] = "message",
        ["versionstring"] = "the About box's version line",
        ["changed"] = "message box",
        ["comment"] = "hint",
        ["status"] = "status line",
        ["preRendTag"] = "tag before the names of the fonts built into the game",
        ["menu"] = OptionNote,
    };

    /// <summary>
    /// Properties whose value is looked up instead when it starts with a key and a colon: Nikuniku's
    /// <c>changed:"InfoApplyOnAfter:…"</c>. Such a value is left out.
    /// </summary>
    private static readonly HashSet<string> KeyedProperties = new(StringComparer.Ordinal) { "changed" };

    /// <summary>
    /// Keys of <see cref="DisplayProperties"/> that, written as strings (<c>"comment" =&gt; "…"</c>), are a scenario
    /// chart's: a flowchart box's label, read only in a chart's data file (<see cref="IsChartData"/>). KAGEX's font hint
    /// is written <c>comment:"…"</c>.
    /// </summary>
    private static readonly HashSet<string> ChartOnlyKeys = new(StringComparer.Ordinal) { "comment" };

    /// <summary>
    /// Endings of names whose string value the player sees, or the values of the dictionary assigned to them: help
    /// lines, what the flowchart shows for a scene not read yet (the fourth test game's <c>scnChartUnseenText</c>),
    /// KAGEX's error messages for saves and system data (<c>_errorInformMessageMap</c>, in <c>system/MainWindow.tjs</c>),
    /// and the sample text the settings screen shows at the chosen speeds (<c>textSpeedSample1</c>,
    /// <c>autoSpeedSample2</c>: digits at the end don't count).
    /// </summary>
    private static readonly Dictionary<string, string> DisplayNameEndings = new(StringComparer.Ordinal)
    {
        ["HelpText"] = "help text",
        ["UnseenText"] = "message",
        ["MessageMap"] = "message box",
        ["SpeedSample"] = "sample text the settings screen shows at the chosen speed",
    };

    /// <summary>KAGEX's sprite viewer, which games extend to draw its buttons (see <see cref="FindKeyDrawers"/>).</summary>
    private const string ViewerClass = "ExtraCharaViewBase";

    /// <summary>The table of translated sprite names a script is given, and the function that looks a name up in it.</summary>
    private const string ShownKeysTable = "vntShownKeys", ShownKeyFunction = "vntShownKey";

    public string Id => "tjs";

    public bool CanHandle(string path) => path.EndsWith(".tjs", StringComparison.OrdinalIgnoreCase);

    public bool UsesLookupKeys => true;

    public bool CanShowKeys => true;

    /// <summary>Whether the script's sprite viewer draws outfit and expression names as text (see <see cref="FindKeyDrawers"/>).</summary>
    public bool ShowsKeys(string path, byte[] data)
    {
        try
        {
            return !IsCompiled(data) && FindKeyDrawers(TjsLexer.Tokenize(KiriKiriText.Decode(data).Text)).Count > 0;
        }
        catch (VntException)
        {
            return false; // Not text vnt can read.
        }
    }

    public IReadOnlyList<string> TranslationRules { get; } =
    [
        "Lines with \"kind\": \"system\" are the game's interface, and their \"note\" says where they appear: a menu " +
        "item, a caption, a tooltip or a message box. Keep them short, like the Japanese.",
        "In interface lines, \"&\" before a letter, as in \"(&S)\", marks a menu's shortcut key. Keep one: put \"&\" " +
        "before a letter of your English, as in \"&Save\", or keep the form \"Save(&S)\".",
        "An interface line whose note says it's an option of a list can't contain \":\".",
    ];

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile)
    {
        int order = 0;
        return Lines(Read(path, data))
            .Where(l => l.Note is not null && HasJapanese(l.Source))
            .Select(l => new TextUnit
            {
                Id = l.Id,
                Kind = TextKind.System,
                Source = l.Source,
                Context = new TextContext(++order, Line: l.LineNumber, Note: l.Note),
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
        foreach (Line line in Lines(Read(path, text)))
        {
            if (!content.Translations.TryGetValue(line.Id, out string? translation) || translation == line.Source)
            {
                continue;
            }

            if (line.Literals[0].Joined)
            {
                // "a" + "b": the translation goes in the first literal and the others are emptied, so the code stays.
                edits.Add((line.Literals[0].Start, line.Literals[0].End, line.Literals[0].Write(translation)));
                edits.AddRange(line.Literals.Skip(1).Select(piece => (piece.Start, piece.End, piece.Write(""))));
            }
            else
            {
                // A summary's literals become one holding the whole translation, line breaks and all: the game joins
                // them with "\n", so a single one shows as it is.
                edits.Add((line.Literals[0].Start, line.Literals[^1].End, line.Literals[0].Write(translation)));
            }
        }

        // The sprite viewer draws each name through its table of translations.
        if (content.ShownKeys is { Count: > 0 } shown && FindKeyDrawers(TjsLexer.Tokenize(text)) is { Count: > 0 } bodies)
        {
            foreach (int body in bodies)
            {
                edits.Add((body, body, $" text = global.{ShownKeyFunction}(text);"));
            }

            edits.Add((text.Length, text.Length, ShownKeysScript(shown, text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n")));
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

    /// <summary>An option of a list menu can't hold a colon: the game splits the option at its colons (<see cref="OptionNote"/>).</summary>
    public IReadOnlyList<string> CheckTranslation(TextUnit unit, string translation) =>
        unit.Context?.Note == OptionNote && translation.Contains(':', StringComparison.Ordinal)
            ? ["an option of a list menu can't contain \":\", which the game splits it at: reword it, or use \"：\""]
            : [];

    /// <summary>Japanese characters: kana, kanji, and full-width forms and punctuation.</summary>
    internal static bool HasJapanese(string text) =>
        text.Any(c => c is (>= '　' and <= 'ヿ') or (>= '㐀' and <= '鿿') or (>= '豈' and <= '﫿') or (>= '＀' and <= '￯'));

    /// <summary>Compiled TJS (bytecode starting with <c>TJS2</c>), which has no text to read.</summary>
    private static bool IsCompiled(byte[] data) => data.AsSpan().StartsWith("TJS2"u8);

    /// <summary>
    /// Where a sprite viewer draws its buttons' outfit and expression names (<see cref="StandInfoFormat"/>): the
    /// functions named <c>draw…Text</c> with a parameter <c>text</c>, in a class that extends KAGEX's viewer
    /// (<see cref="ViewerClass"/>). The fourth test game's draws every button's name with <c>drawFaceText(lay, text)</c>,
    /// and its outfits through <c>drawDressText(lay, text)</c>. Each is given by where its body starts, just after its
    /// <c>{</c>.
    /// </summary>
    private static List<int> FindKeyDrawers(List<TjsToken> tokens)
    {
        var bodies = new List<int>();
        for (int i = 0; i + 3 < tokens.Count; i++)
        {
            if (tokens[i] is not { Kind: TjsTokenKind.Identifier, Text: "class" }
                || tokens[i + 2] is not { Kind: TjsTokenKind.Identifier, Text: "extends" }
                || tokens[i + 3] is not { Kind: TjsTokenKind.Identifier, Text: ViewerClass })
            {
                continue;
            }

            int open = tokens.FindIndex(i + 4, t => t.IsPunctuation("{"));
            int close = open < 0 ? -1 : MatchingBrace(tokens, open);
            if (close < 0)
            {
                break;
            }

            for (int j = open + 1; j + 2 < close; j++)
            {
                if (tokens[j] is { Kind: TjsTokenKind.Identifier, Text: "function" }
                    && tokens[j + 1] is { Kind: TjsTokenKind.Identifier } name
                    && name.Text.Length > "drawText".Length
                    && name.Text.StartsWith("draw", StringComparison.Ordinal)
                    && name.Text.EndsWith("Text", StringComparison.Ordinal)
                    && tokens[j + 2].IsPunctuation("(")
                    && Parameters(tokens, j + 2) is ({ } parameters, int end)
                    && parameters.Contains("text")
                    && end + 1 < close
                    && tokens[end + 1].IsPunctuation("{"))
                {
                    bodies.Add(tokens[end + 1].End);
                }
            }

            i = close;
        }

        return bodies;
    }

    /// <summary>The names of a function's parameters, from its <c>(</c>, and where its <c>)</c> is; null when it isn't closed.</summary>
    private static (List<string> Names, int End)? Parameters(List<TjsToken> tokens, int open)
    {
        var names = new List<string>();
        int depth = 0;
        bool first = true;
        for (int k = open + 1; k < tokens.Count; k++)
        {
            TjsToken token = tokens[k];
            if (token.Kind == TjsTokenKind.Punctuation)
            {
                switch (token.Text)
                {
                    case "(" or "[" or "%[" or "{":
                        depth++;
                        break;
                    case ")" when depth == 0:
                        return (names, k);
                    case ")" or "]" or "}":
                        depth--;
                        break;
                    case "," when depth == 0:
                        first = true;
                        continue;
                }
            }
            else if (first && depth == 0 && token.Kind == TjsTokenKind.Identifier)
            {
                names.Add(token.Text);
            }

            first = false;
        }

        return null;
    }

    /// <summary>The <c>}</c> that closes the <c>{</c> at <paramref name="open"/>, or -1.</summary>
    private static int MatchingBrace(List<TjsToken> tokens, int open)
    {
        int depth = 0;
        for (int k = open; k < tokens.Count; k++)
        {
            if (tokens[k].IsPunctuation("{"))
            {
                depth++;
            }
            else if (tokens[k].IsPunctuation("}") && --depth == 0)
            {
                return k;
            }
        }

        return -1;
    }

    /// <summary>
    /// The table of translated sprite names and the function the drawing functions look a name up with, added at the
    /// script's end. A name the viewer shows with "１" after it, as the fourth test game shows 笑顔 when there's also a
    /// 笑顔２, gets its translation with " 1" after it.
    /// </summary>
    private static string ShownKeysScript(IReadOnlyDictionary<string, string> shown, string newline)
    {
        var table = new Dictionary<string, string>(shown, StringComparer.Ordinal);
        foreach ((string name, string english) in shown)
        {
            if (name[^1] is not (>= '０' and <= '９'))
            {
                table.TryAdd(name + "１", english + " 1");
            }
        }

        var script = new StringBuilder();
        script.Append(newline).Append(newline)
            .Append("// vnt: the sprite viewer draws these English names on its buttons, in place of the names the scripts pick sprites by.")
            .Append(newline).Append("var ").Append(ShownKeysTable).Append(" = %[").Append(newline);
        foreach ((string name, string english) in table.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            script.Append('\t').Append(PlainString.Write(name)).Append(" => ").Append(PlainString.Write(english)).Append(',').Append(newline);
        }

        return script.Append("];").Append(newline)
            .Append("function ").Append(ShownKeyFunction).Append("(text) { var shown = global.").Append(ShownKeysTable)
            .Append("[text]; return shown !== void ? shown : text; }").Append(newline)
            .ToString();
    }

    /// <summary>Writes text as a plain <c>"…"</c> literal.</summary>
    private static readonly Literal PlainString = new("", "", 0, 0, 0, false, '"', null, false, null);

    private static List<Literal> Read(string path, byte[] data) =>
        IsCompiled(data) ? [] : Read(path, KiriKiriText.Decode(data).Text);

    /// <summary>
    /// The script's lines for translators, in order: each literal on its own, except a flowchart scene summary, whose
    /// literals make one line. Their texts are joined without a break: the Japanese is split wherever a line filled up.
    /// </summary>
    private static IEnumerable<Line> Lines(List<Literal> literals) =>
        literals
            .GroupBy(l => l.Group ?? l.Id, StringComparer.Ordinal)
            .Select(g => new Line(g.First().Id, string.Concat(g.Select(l => l.Source)), g.First().Line, g.First().Note, [.. g]));

    /// <summary>Every string literal in the script, with its ID, its text for translators and where it's shown.</summary>
    private static List<Literal> Read(string path, string text)
    {
        List<TjsToken> tokens = TjsLexer.Tokenize(text);
        bool chart = IsChartData(tokens);
        var literals = new List<Literal>();
        int line = 0, onLine = 0;
        (int End, string? Note, string? Group) joined = (-1, null, null);
        for (int i = 0; i < tokens.Count; i++)
        {
            TjsToken token = tokens[i];
            if (token.Kind != TjsTokenKind.String)
            {
                continue;
            }

            onLine = token.Line == line ? onLine + 1 : 0;
            line = token.Line;
            string id = $"{path}#{line.ToString(CultureInfo.InvariantCulture)}.{onLine.ToString(CultureInfo.InvariantCulture)}";
            if (Literal.Parse(token) is not (string body, bool embeddable, char quote) || ToSource(body, embeddable) is not { } source)
            {
                continue; // Not closed on its line, or an expression vnt can't show as a placeholder.
            }

            if (i > joined.End && JoinedEnd(tokens, i) is int end and > 0)
            {
                // "a" + "b" as a whole value: one line, when the literals after the first hold no placeholder.
                bool plain = Enumerable.Range(1, (end - i) / 2).All(k => Literal.Parse(tokens[i + 2 * k]) is (string piece, bool pieceEmbeddable, _)
                    && ToSource(piece, pieceEmbeddable) is { } pieceSource && !pieceSource.Contains('{', StringComparison.Ordinal));
                joined = (end, plain && !chart ? NoteFor(tokens, i, end) : null, id);
            }

            string? note, group = null, before = "", after = "";
            bool isJoined = i <= joined.End && joined.Note is not null;
            if (chart && ChartPlace(tokens, i) is { } place)
            {
                (note, group) = place;
            }
            else if (isJoined)
            {
                (note, group) = (joined.Note, joined.Group);
            }
            else if (i <= joined.End)
            {
                note = null; // A piece of an expression.
            }
            else if (IsOption(tokens, i))
            {
                // "value:caption:name:group": only the caption, without the spaces the game trims, is offered. The game
                // splits the string's text at its colons, so none may come from an escape (\x3A).
                if (OptionCaption(body) is not (int start, int stop)
                    || ToSource(body[start..stop], embeddable) is not { } caption
                    || source.Count(c => c == ':') != body.Count(c => c == ':'))
                {
                    continue;
                }

                (source, note, before, after) = (caption, OptionNote, body[..start], body[stop..]);
            }
            else
            {
                note = NoteFor(tokens, i, i);
            }

            literals.Add(new Literal(id, source, token.Start, token.End, token.Line, embeddable, quote, note, IsKey(tokens, i), group,
                before, after, isJoined));
        }

        return literals;
    }

    /// <summary>
    /// The last token of literals joined with <c>+</c> from token <paramref name="i"/> (<c>"a" + "b" + "c"</c>), or -1
    /// when the literal isn't followed by <c>+</c> and another literal.
    /// </summary>
    private static int JoinedEnd(List<TjsToken> tokens, int i)
    {
        int end = i;
        while (end + 2 < tokens.Count && tokens[end + 1].IsPunctuation("+") && tokens[end + 2].Kind == TjsTokenKind.String)
        {
            end += 2;
        }

        return end > i && !(i > 0 && tokens[i - 1].IsPunctuation("+")) ? end : -1;
    }

    /// <summary>
    /// Whether a literal is an option in the list that is <c>getSysArgRadioMenu</c>'s fifth argument, or in a list held
    /// in one of <see cref="OptionLists"/> (<see cref="OptionNote"/>).
    /// </summary>
    private static bool IsOption(List<TjsToken> tokens, int i) =>
        BeforeDirectives(tokens, i) is int previous and >= 0
        && tokens[previous] is { Kind: TjsTokenKind.Punctuation, Text: "[" or "," }
        && i + 1 < tokens.Count && tokens[i + 1] is { Kind: TjsTokenKind.Punctuation, Text: "," or "]" or "@" }
        && FindOpener(tokens, i) is int list and > 0
        && tokens[list].IsPunctuation("[")
        && (IsRadioMenuList(tokens, list) || IsOptionList(tokens, list));

    private static bool IsRadioMenuList(List<TjsToken> tokens, int list) =>
        FindOpener(tokens, list) is int call and > 0
        && tokens[call].IsPunctuation("(")
        && tokens[call - 1] is { Kind: TjsTokenKind.Identifier, Text: "getSysArgRadioMenu" }
        && ArgumentIndex(tokens, call, list) == 4;

    /// <summary>A list assigned to one of <see cref="OptionLists"/>: <c>var bindList = [ … ];</c>.</summary>
    private static bool IsOptionList(List<TjsToken> tokens, int list) =>
        list >= 2
        && tokens[list - 1].IsPunctuation("=")
        && tokens[list - 2] is { Kind: TjsTokenKind.Identifier } name
        && OptionLists.Contains(name.Text);

    /// <summary>
    /// The token before token <paramref name="i"/>, past conditional compilation (<c>@if (kirikiriz)</c>,
    /// <c>@elsif (…)</c>, <c>@else</c>, <c>@endif</c>), which Nikuniku puts inside its list of options; -1 at the start.
    /// </summary>
    private static int BeforeDirectives(List<TjsToken> tokens, int i)
    {
        int j = i - 1;
        while (j >= 1)
        {
            if (tokens[j] is { Kind: TjsTokenKind.Identifier, Text: "else" or "endif" } && tokens[j - 1].IsPunctuation("@"))
            {
                j -= 2;
            }
            else if (tokens[j].IsPunctuation(")") && FindOpener(tokens, j) is int open and >= 2 && tokens[open].IsPunctuation("(")
                && tokens[open - 1] is { Kind: TjsTokenKind.Identifier, Text: "if" or "elsif" } && tokens[open - 2].IsPunctuation("@"))
            {
                j = open - 3;
            }
            else
            {
                break;
            }
        }

        return j;
    }

    /// <summary>
    /// Where the caption of an option <c>"value:caption[:name[:group]]"</c> is in its raw text: after the first colon, up
    /// to the second or the end, without the spaces around it (the game trims them); null without a colon and a value.
    /// </summary>
    private static (int Start, int End)? OptionCaption(string body)
    {
        int colon = body.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || body[..colon].Trim().TrimStart('*').Trim().Length == 0)
        {
            return null;
        }

        int start = colon + 1;
        int end = body.IndexOf(':', start) is int second and >= 0 ? second : body.Length;
        while (start < end && body[start] is ' ' or '\t')
        {
            start++;
        }

        while (end > start && body[end - 1] is ' ' or '\t')
        {
            end--;
        }

        return (start, end);
    }

    /// <summary>The position (from 0) of the argument at token <paramref name="i"/> in the call whose <c>(</c> is at <paramref name="open"/>.</summary>
    private static int ArgumentIndex(List<TjsToken> tokens, int open, int i)
    {
        int depth = 0, index = 0;
        for (int k = open + 1; k < i; k++)
        {
            if (tokens[k].Kind != TjsTokenKind.Punctuation)
            {
                continue;
            }

            switch (tokens[k].Text)
            {
                case "(" or "[" or "%[" or "{":
                    depth++;
                    break;
                case ")" or "]" or "}":
                    depth--;
                    break;
                case "," when depth == 0:
                    index++;
                    break;
            }
        }

        return index;
    }

    /// <summary>
    /// What translators are told about the value from token <paramref name="first"/> to <paramref name="last"/> (one
    /// literal, or literals joined with <c>+</c>) when the player sees it (see the class summary), or null.
    /// </summary>
    private static string? NoteFor(List<TjsToken> tokens, int first, int last)
    {
        int i = first;
        TjsToken? previous = i > 0 ? tokens[i - 1] : null;

        // A format string is the value it makes: "ボタン%2d".sprintf(i+1).
        int after = last + 1;
        if (after + 2 < tokens.Count && tokens[after].IsPunctuation(".")
            && tokens[after + 1] is { Kind: TjsTokenKind.Identifier, Text: "sprintf" } && tokens[after + 2].IsPunctuation("(")
            && MatchingParenthesis(tokens, after + 2) is int close and > 0)
        {
            after = close + 1;
        }

        TjsToken? next = after < tokens.Count ? tokens[after] : null;

        // What a function in a dictionary of messages returns: %[ exp:function(mes) { return @"…(${mes})"; } ].
        if (previous is { Kind: TjsTokenKind.Identifier, Text: "return" } && next is { Kind: TjsTokenKind.Punctuation, Text: ";" })
        {
            return TableNote(tokens, i);
        }

        // A piece of a message joined with code: System.inform(System.title + "はすでに起動しています").
        if ((previous?.IsPunctuation("+") == true || next?.IsPunctuation("+") == true) && PieceNote(tokens, first, last) is { } piece)
        {
            return piece;
        }

        // The literal must be the whole value: not joined to another literal, added to or called a method on. A
        // condition may follow it: preRendTag = "[組み込み] " if (preRendTag === void);
        bool wholeValue = (next is null || next is { Kind: TjsTokenKind.Punctuation, Text: "," or ")" or ";" or "]" or "}" or ":" }
            || next is { Kind: TjsTokenKind.Identifier, Text: "if" })
            && previous is not { Kind: TjsTokenKind.String };
        if (!wholeValue || previous is not { Kind: TjsTokenKind.Punctuation })
        {
            return null;
        }

        TjsToken? name = i >= 2 ? tokens[i - 2] : null;
        if (previous.Text == "=" && name is { Kind: TjsTokenKind.Identifier } && NoteForName(name.Text) is { } assigned)
        {
            return assigned;
        }

        bool entry = previous.Text == ":" && i >= 3 && tokens[i - 3] is { Kind: TjsTokenKind.Punctuation, Text: "%[" or "," };
        if (entry && name is { Kind: TjsTokenKind.Identifier } && NoteForName(name.Text) is { } named)
        {
            // changed:"InfoApplyOnAfter:…" is looked up by its key.
            return KeyedProperties.Contains(name.Text) && Literal.Parse(tokens[i]) is (string value, _, _) && KeyPrefix().IsMatch(value)
                ? null
                : named;
        }

        if (previous.Text == "=>" && name is { Kind: TjsTokenKind.String } && Literal.Parse(name) is (string key, _, _)
            && !ChartOnlyKeys.Contains(key) && NoteForName(key) is { } keyed)
        {
            return keyed;
        }

        // A value in a dictionary of help lines: var _editHelpText = %[ "edit" => "…" ].
        if ((entry || previous.Text == "=>")
            && FindOpener(tokens, i) is int table and >= 2
            && tokens[table].IsPunctuation("%[")
            && tokens[table - 1] is { Kind: TjsTokenKind.Punctuation, Text: "=" or ":" }
            && tokens[table - 2] is { Kind: TjsTokenKind.Identifier } tableName
            && NoteForEnding(tableName.Text) is { } tabled)
        {
            return tabled;
        }

        if (previous.Text is "(" or "," or "?" or ":" && CallNote(tokens, i) is { } called)
        {
            return called;
        }

        // var mes = "…"; … System.inform(mes);
        if (previous.Text == "=" && name is { Kind: TjsTokenKind.Identifier } variable
            && i >= 3 && tokens[i - 3] is { Kind: TjsTokenKind.Identifier, Text: "var" }
            && next is { Kind: TjsTokenKind.Punctuation, Text: ";" }
            && !(Literal.Parse(tokens[i]) is (string body, _, _) && KeyPrefix().IsMatch(body)))
        {
            return ShownLater(tokens, after, variable.Text);
        }

        return null;
    }

    /// <summary>
    /// The note of a piece of a shown argument that joins literals and code with <c>+</c>, from token
    /// <paramref name="first"/> to <paramref name="last"/> (one literal, or literals joined with <c>+</c>): the call's note
    /// and the argument, with the piece as "(this)", so translators see what comes before and after it. Null when the
    /// argument isn't shown, or holds anything but names, calls and literals joined with <c>+</c>.
    /// </summary>
    private static string? PieceNote(List<TjsToken> tokens, int first, int last)
    {
        if (FindOpener(tokens, first) is not (int open and > 0) || !tokens[open].IsPunctuation("(")
            || CallNote(tokens, first) is not { } note)
        {
            return null;
        }

        // The argument: from the comma or ( before it to the comma or ) after it, at its depth.
        int start = first, end = last;
        while (start - 1 > open && !(tokens[start - 1].IsPunctuation(",") && FindOpener(tokens, start - 1) == open))
        {
            start--;
        }

        while (end + 1 < tokens.Count && !((tokens[end + 1].IsPunctuation(",") || tokens[end + 1].IsPunctuation(")"))
            && FindOpener(tokens, end + 1) == open))
        {
            end++;
        }

        var shown = new StringBuilder();
        for (int k = start; k <= end; k++)
        {
            TjsToken token = tokens[k];
            bool atTop = FindOpener(tokens, k) == open;
            if (atTop && token.Kind == TjsTokenKind.Punctuation && token.Text is not ("+" or "." or "(" or "[" or ")" or "]"))
            {
                return null; // Something other than names, calls and literals joined with +.
            }

            if (atTop && token.Kind == TjsTokenKind.String && k > start && tokens[k - 1].Kind == TjsTokenKind.String)
            {
                return null; // "a" "b": literals TJS joins without +, of which vnt offers none.
            }

            if (k == first)
            {
                shown.Append(shown.Length > 0 ? " (this)" : "(this)");
                k = last;
                continue;
            }

            bool tight = k > start && Tight(tokens[k - 1], token);
            shown.Append(shown.Length > 0 && !tight ? " " : "").Append(token.Kind == TjsTokenKind.String ? "\"…\"" : token.Text);
        }

        string argument = shown.ToString();
        return $"{note}, a piece of: {(argument.Length > 60 ? argument[..59] + "…" : argument)}";

        // No space in a.b, f(x) and a[i], but one after an operator: "…" + .getLocalName(name).
        static bool Tight(TjsToken before, TjsToken token) =>
            (token.Kind == TjsTokenKind.Punctuation && token.Text is ")" or "]")
            || (before.Kind == TjsTokenKind.Punctuation && before.Text is "(" or "[" or ".")
            || (token.Kind == TjsTokenKind.Punctuation && token.Text is "." or "(" or "["
                && (before.Kind != TjsTokenKind.Punctuation || before.Text is ")" or "]"));
    }

    /// <summary>The <c>)</c> that closes the <c>(</c> at <paramref name="open"/>, or -1.</summary>
    private static int MatchingParenthesis(List<TjsToken> tokens, int open)
    {
        int depth = 0;
        for (int k = open; k < tokens.Count; k++)
        {
            if (tokens[k].IsPunctuation("("))
            {
                depth++;
            }
            else if (tokens[k].IsPunctuation(")") && --depth == 0)
            {
                return k;
            }
        }

        return -1;
    }

    /// <summary>
    /// The note of a value at token <paramref name="i"/> passed to a call the player sees (<see cref="DisplayCalls"/>, or
    /// a shown argument of one of <see cref="DisplayArguments"/>), or null.
    /// </summary>
    private static string? CallNote(List<TjsToken> tokens, int i)
    {
        if (FindOpener(tokens, i) is not (int open and > 0) || !tokens[open].IsPunctuation("(")
            || tokens[open - 1] is not { Kind: TjsTokenKind.Identifier } function)
        {
            return null;
        }

        if (DisplayCalls.TryGetValue(function.Text, out string? note))
        {
            return note;
        }

        if (!DisplayArguments.TryGetValue(function.Text, out (int Argument, string Note)[]? shown))
        {
            return null;
        }

        int index = ArgumentIndex(tokens, open, i);
        return shown.FirstOrDefault(a => a.Argument == index).Note;
    }

    /// <summary>
    /// The note of a dictionary of shown text (<see cref="DisplayNameEndings"/>) that token <paramref name="i"/> is
    /// anywhere inside, as in a function of KAGEX's <c>_errorInformMessageMap</c>; or null.
    /// </summary>
    private static string? TableNote(List<TjsToken> tokens, int i)
    {
        for (int open = FindOpener(tokens, i); open >= 2; open = FindOpener(tokens, open))
        {
            if (tokens[open].IsPunctuation("%[")
                && tokens[open - 1] is { Kind: TjsTokenKind.Punctuation, Text: "=" or ":" }
                && tokens[open - 2] is { Kind: TjsTokenKind.Identifier } table
                && NoteForEnding(table.Text) is { } note)
            {
                return note;
            }
        }

        return null;
    }

    /// <summary>
    /// What a variable shows: the note of a call the rest of its block passes it to whole (<see cref="CallNote"/>), or
    /// null when none does, or when the block also compares it or looks something up by it.
    /// </summary>
    private static string? ShownLater(List<TjsToken> tokens, int from, string variable)
    {
        string? note = null;
        int depth = 0;
        for (int k = from; k + 1 < tokens.Count; k++)
        {
            TjsToken token = tokens[k];
            if (token.IsPunctuation("{"))
            {
                depth++;
            }
            else if (token.IsPunctuation("}") && depth-- == 0)
            {
                break; // The end of the variable's block.
            }
            else if (token is { Kind: TjsTokenKind.Identifier } && token.Text == variable && !tokens[k - 1].IsPunctuation("."))
            {
                TjsToken before = tokens[k - 1], after = tokens[k + 1];
                if (Compares(before) || Compares(after) || (before.IsPunctuation("[") && after.IsPunctuation("]")))
                {
                    return null;
                }

                if (before is { Kind: TjsTokenKind.Punctuation, Text: "(" or "," } && after is { Kind: TjsTokenKind.Punctuation, Text: ")" or "," })
                {
                    note ??= CallNote(tokens, k);
                }
            }
        }

        return note;
    }

    private static bool Compares(TjsToken? token) =>
        token is { Kind: TjsTokenKind.Punctuation, Text: "==" or "!=" or "===" or "!==" };

    /// <summary>A key and a colon at the start of a message (<c>InfoApplyOnRestart:…</c>), which a game splits off and looks up.</summary>
    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*:")]
    private static partial Regex KeyPrefix();

    /// <summary>
    /// What translators are told about the value of a property or dictionary entry called <paramref name="name"/>, or
    /// null when vnt doesn't know it's shown. <c>Ask…</c> and <c>Done…</c> are the keys of question dialogs' messages,
    /// as <c>AskExit</c> and <c>DoneQSave</c> (the second and fourth test games).
    /// </summary>
    private static string? NoteForName(string name)
    {
        if (DisplayProperties.TryGetValue(name, out string? note))
        {
            return note;
        }

        if (IsMessageKey(name, "Ask"))
        {
            return "yes/no question";
        }

        return IsMessageKey(name, "Done") ? "message box" : NoteForEnding(name);

        static bool IsMessageKey(string name, string start) =>
            name.Length > start.Length && name.StartsWith(start, StringComparison.Ordinal) && char.IsAsciiLetterUpper(name[start.Length]);
    }

    /// <summary>
    /// The note for a name ending as one of <see cref="DisplayNameEndings"/>, whatever the case of its first letter and
    /// the digits after it (<c>textSpeedSample1</c>).
    /// </summary>
    private static string? NoteForEnding(string name)
    {
        string stem = name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        return DisplayNameEndings.FirstOrDefault(e => stem.EndsWith(e.Key, StringComparison.OrdinalIgnoreCase)).Value;
    }

    /// <summary>
    /// A scenario chart's data file, generated by the chart's editor (the fourth test game's main/scnchartdata.tjs): one
    /// dictionary, whose <c>"captions"</c> give each scene its date and heading (<c>"00_01" =&gt; ["８月３日", "８月３日　昼"]</c>)
    /// and its summary, split into lines (<c>"00_01*start" =&gt; ["…", "…"]</c>); whose <c>"items"</c> are the flowchart's
    /// chapters (<c>"name"</c>), scene boxes (<c>"comment"</c>, the label) and choices (<c>"selects"</c>: text, number, …);
    /// and whose <c>"chain"</c> links them. The rest, as <c>"routes"</c>, is looked up by its text.
    /// </summary>
    private static bool IsChartData(List<TjsToken> tokens)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i + 1 < tokens.Count; i++)
        {
            if (tokens[i].Kind == TjsTokenKind.String && tokens[i + 1].IsPunctuation("=>"))
            {
                keys.Add(tokens[i].Text);
            }
        }

        return keys.Contains("\"captions\"") && keys.Contains("\"items\"") && keys.Contains("\"chain\"");
    }

    /// <summary>
    /// Where the player sees a literal of a scenario chart's data file (<see cref="IsChartData"/>), with the group of
    /// literals it's part of, or null when it isn't shown.
    /// </summary>
    private static (string Note, string? Group)? ChartPlace(List<TjsToken> tokens, int i)
    {
        if (i == 0 || i + 1 >= tokens.Count || tokens[i + 1] is not { Kind: TjsTokenKind.Punctuation, Text: "," or "]" })
        {
            return null;
        }

        List<(int Open, string? Key)> containers = Containers(tokens, i);
        if (containers.Count < 3 || containers[^1].Key is not null || !tokens[containers[^1].Open].IsPunctuation("%["))
        {
            return null;
        }

        (int open, string? key) = containers[0];
        bool element = tokens[i - 1] is { Kind: TjsTokenKind.Punctuation, Text: "[" or "," } && tokens[open].IsPunctuation("[");
        switch (containers[^2].Key)
        {
            case "captions" when containers.Count == 3 && element && key is not null:
                if (key.Contains('*', StringComparison.Ordinal))
                {
                    return ("flowchart scene summary, in a small box: break it into short lines", "captions/" + key);
                }

                int index = tokens.Skip(open + 1).Take(i - open - 1).Count(t => t.Kind == TjsTokenKind.String);
                return (index == 0 ? "flowchart date" : "flowchart heading (date and time of day), also a box label", null);

            case "items" when KeyBefore(tokens, i) is { } own && tokens[open].IsPunctuation("%["):
                return own switch
                {
                    "name" => ("flowchart chapter", null),
                    "comment" => ("flowchart box label: a word or two", null),
                    _ => null,
                };

            case "items" when element && key == "selects":
                return ("flowchart choice", null);

            default:
                return null;
        }
    }

    /// <summary>
    /// The brackets a token is inside, innermost first, each with the dictionary key it's the value of
    /// (<c>"key" =&gt; [ … ]</c>, with or without <c>(const)</c>), or null.
    /// </summary>
    private static List<(int Open, string? Key)> Containers(List<TjsToken> tokens, int i)
    {
        var containers = new List<(int, string?)>();
        for (int open = FindOpener(tokens, i); open >= 0; open = FindOpener(tokens, open))
        {
            int value = open;
            if (value >= 3 && tokens[value - 1].IsPunctuation(")") && tokens[value - 2] is { Kind: TjsTokenKind.Identifier, Text: "const" }
                && tokens[value - 3].IsPunctuation("("))
            {
                value -= 3;
            }

            containers.Add((open, KeyBefore(tokens, value)));
        }

        return containers;
    }

    /// <summary>The dictionary key of the value starting at token <paramref name="i"/> (<c>"key" =&gt;</c>), or null.</summary>
    private static string? KeyBefore(List<TjsToken> tokens, int i) =>
        i >= 2 && tokens[i - 1].IsPunctuation("=>") && tokens[i - 2] is { Kind: TjsTokenKind.String } key
            && Literal.Parse(key) is (string text, _, _)
            ? text
            : null;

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
    /// Whether the literal is used as a key: a dictionary key (<c>"…" =&gt;</c>), an index (<c>["…"]</c>, but not
    /// <c>(const) ["…"]</c>), a <c>case</c>, or compared with <c>==</c>, <c>!=</c>, <c>===</c> or <c>!==</c>.
    /// </summary>
    private static bool IsKey(List<TjsToken> tokens, int i)
    {
        TjsToken? previous = i > 0 ? tokens[i - 1] : null;
        TjsToken? next = i + 1 < tokens.Count ? tokens[i + 1] : null;

        // (const) [ "…" ] is an array of one, not an index.
        bool array = i >= 4 && tokens[i - 2].IsPunctuation(")") && tokens[i - 3] is { Kind: TjsTokenKind.Identifier, Text: "const" };
        return next is { Kind: TjsTokenKind.Punctuation, Text: "=>" }
            || (previous is { Kind: TjsTokenKind.Punctuation, Text: "[" } && next is { Kind: TjsTokenKind.Punctuation, Text: "]" } && !array)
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

    /// <summary>A line for translators: one literal, or the literals of a flowchart scene summary.</summary>
    private sealed record Line(string Id, string Source, int LineNumber, string? Note, List<Literal> Literals);

    /// <summary>A string literal in a script.</summary>
    /// <param name="Start">Its first character (the <c>@</c> of an embeddable string).</param>
    /// <param name="End">Just after its closing quote.</param>
    /// <param name="Note">Where the player sees it, or null when vnt doesn't know it's shown.</param>
    /// <param name="IsKey">Whether it's used to look something up (see <see cref="IsKey(List{TjsToken}, int)"/>).</param>
    /// <param name="Group">
    /// For the lines of a flowchart scene summary, the summary they belong to; for literals joined with <c>+</c>, the ID
    /// of the first; otherwise null.
    /// </param>
    /// <param name="Before">Raw text kept before the translation, as an option's <c>value:</c> (<see cref="OptionNote"/>).</param>
    /// <param name="After">Raw text kept after the translation, as an option's <c>:name:group</c>.</param>
    /// <param name="Joined">One of literals joined with <c>+</c> into one line (see the class summary).</param>
    private sealed record Literal(
        string Id, string Source, int Start, int End, int Line, bool Embeddable, char Quote, string? Note, bool IsKey,
        string? Group, string Before = "", string After = "", bool Joined = false)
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

            result.Append(Quote).Append(Before);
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

            return result.Append(After).Append(Quote).ToString();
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
