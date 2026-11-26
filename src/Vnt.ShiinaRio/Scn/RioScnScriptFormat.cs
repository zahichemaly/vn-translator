using System.Globalization;
using System.Text;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.ShiinaRio.Txt;

namespace Vnt.ShiinaRio.Scn;

/// <summary>
/// The text of Shiina Rio's compiled system scripts (<c>.SCN</c>, such as <c>SRC_MAIN.SCN</c> and <c>START.SCN</c>):
/// <list type="bullet">
/// <item><b>Choices</b> (milestone 8.5): each option of a menu is a line to translate, and translated menus are written
/// back by appending them to the script (see <see cref="ScnMenus"/>). Checked in the fifth test game, whose menu box
/// fits a 44-character option (dev-docs/games/bloody-rondo.md).</item>
/// <item><b>Interface text:</b> the window's menu bar, message boxes and the label of choices in the text history (see
/// <see cref="ScnStrings"/>). Each distinct text is one line, put back wherever the script uses it, in place: a
/// translation may take as many bytes as the Japanese, so at most twice as many English letters as Japanese
/// characters.</item>
/// </list>
/// Scripts without either hold no text.
/// </summary>
internal sealed class RioScnScriptFormat : IScriptFormat
{
    /// <summary>The longest option that fit the menu box in the test game, in columns (full-width characters count 2).</summary>
    public const int MaxOptionColumns = 44;

    public string Id => "rio-scn";

    public bool CanHandle(string path) => path.EndsWith(".scn", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile)
    {
        var units = new List<TextUnit>();
        IReadOnlyList<ScnMenu> menus = ScnMenus.Find(data);
        for (int m = 0; m < menus.Count; m++)
        {
            for (int o = 0; o < menus[m].Options.Count; o++)
            {
                units.Add(new TextUnit
                {
                    Id = UnitId(path, m, o),
                    Kind = TextKind.Choice,
                    Source = menus[m].Options[o].Text,
                    Context = new TextContext(
                        units.Count + 1,
                        Label: $"menu {m + 1}",
                        Note: $"Option {o + 1} of {menus[m].Options.Count}: {string.Join(" / ", menus[m].Options.Select(x => x.Text))}"),
                });
            }
        }

        IReadOnlyList<(string Text, ScnString First)> texts = InterfaceTexts(data);
        for (int t = 0; t < texts.Count; t++)
        {
            (string text, ScnString first) = texts[t];
            units.Add(new TextUnit
            {
                Id = TextId(path, t),
                Kind = TextKind.System,
                Source = text,
                Context = new TextContext(
                    units.Count + 1,
                    Note: $"{Describe(first.Use)}; at most {first.Length.ToString(CultureInfo.InvariantCulture)} characters"),
            });
        }

        return units;
    }

    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile)
    {
        byte[] result = data;
        IReadOnlyList<(string Text, ScnString First)> texts = InterfaceTexts(data);
        IReadOnlyList<ScnString> places = ScnStrings.Find(data);
        for (int t = 0; t < texts.Count; t++)
        {
            string id = TextId(path, t);
            string japanese = texts[t].Text;
            if (!content.Translations.TryGetValue(id, out string? english) || english.Length == 0 || english == japanese)
            {
                continue;
            }

            byte[] bytes = Encode(PrepareTranslation(english), id);
            int room = texts[t].First.Length;
            if (bytes.Length > room || english.Contains('\n', StringComparison.Ordinal))
            {
                throw new VntException(
                    $"The translation of {id} is longer than the {room} characters the script has room for, or has a line break. " +
                    "Run 'vnt validate' to list such lines.");
            }

            if (ReferenceEquals(result, data))
            {
                result = (byte[])data.Clone();
            }

            foreach (ScnString place in places.Where(p => p.Text == japanese))
            {
                // Spaces fill the rest: the string is read up to its zero, and the next operand must stay where it is.
                result.AsSpan(place.Offset, place.Length).Fill((byte)' ');
                bytes.CopyTo(result, place.Offset);
            }
        }

        IReadOnlyList<ScnMenu> menus = ScnMenus.Find(result);
        var replacements = new List<(ScnMenu, IReadOnlyList<byte[]>)>();
        for (int m = 0; m < menus.Count; m++)
        {
            ScnMenu menu = menus[m];
            var options = new List<byte[]>(menu.Options.Count);
            bool translated = false;
            for (int o = 0; o < menu.Options.Count; o++)
            {
                string id = UnitId(path, m, o);
                // A translation that keeps the Japanese leaves the menu as it is.
                if (content.Translations.TryGetValue(id, out string? english) && english.Length > 0 && english != menu.Options[o].Text)
                {
                    options.Add(Encode(PrepareTranslation(english), id));
                    translated = true;
                }
                else
                {
                    options.Add(RioText.ShiftJis.GetBytes(menu.Options[o].Text));
                }
            }

            if (translated)
            {
                replacements.Add((menu, options));
            }
        }

        return replacements.Count == 0 ? result : ScnMenus.Replace(result, replacements);
    }

    public IReadOnlyList<string> CheckTranslation(string translation)
    {
        List<string> problems = RioTxtScriptFormat.CheckCharacters(translation);
        if (translation.Contains('\n', StringComparison.Ordinal))
        {
            problems.Add("a choice or interface text is one line: remove the line break");
        }

        return problems;
    }

    /// <summary>
    /// The characters, and the length: a choice must fit the menu box, and interface text the room the Japanese had in
    /// the script.
    /// </summary>
    public IReadOnlyList<string> CheckTranslation(TextUnit unit, string translation)
    {
        var problems = new List<string>(CheckTranslation(translation));
        int columns = Columns(PrepareTranslation(translation));
        if (unit.Kind == TextKind.System)
        {
            int room = Columns(unit.Source);
            if (columns > room)
            {
                problems.Add(
                    $"it takes {columns.ToString(CultureInfo.InvariantCulture)} characters, but the script has room for " +
                    $"{room.ToString(CultureInfo.InvariantCulture)} here (full-width characters count 2)");
            }
        }
        else if (columns > MaxOptionColumns)
        {
            problems.Add(
                $"a choice of {columns.ToString(CultureInfo.InvariantCulture)} characters is too long for the menu box, " +
                $"which fits {MaxOptionColumns.ToString(CultureInfo.InvariantCulture)}");
        }

        return problems;
    }

    public IReadOnlyList<string> TranslationRules { get; } =
    [
        "Never use these characters, which the game drops, misreads or crashes on: { } $ _ | \\ * + @ ~ [ ]",
        "Use plain English letters and punctuation only: no accented letters or emoji.",
        $"Choices are one line of at most {MaxOptionColumns} characters.",
        "Interface text is one line, no longer than its note says: the game has no more room for it.",
    ];

    /// <summary>Curly quotes, the ellipsis and the dash become ASCII, as in the story scripts.</summary>
    public string PrepareTranslation(string translation) => RioTxtScriptFormat.ReplaceTypography(translation);

    /// <summary>Each distinct interface text, in the order of its first use, with that first use.</summary>
    private static IReadOnlyList<(string Text, ScnString First)> InterfaceTexts(byte[] data) =>
        [.. ScnStrings.Find(data).GroupBy(s => s.Text, StringComparer.Ordinal).Select(g => (g.Key, g.First()))];

    private static string Describe(ScnTextUse use) => use switch
    {
        ScnTextUse.MessageBox => "message box",
        ScnTextUse.MessageBoxTitle => "message box title",
        ScnTextUse.MenuItem => "menu item in the window's menu bar",
        ScnTextUse.ChoiceLabel => "label of the choices the player made, in the text history",
        _ => "text of a menu item or message",
    };

    private static string UnitId(string path, int menu, int option) =>
        $"{path}#m{(menu + 1).ToString("D2", CultureInfo.InvariantCulture)}.{(option + 1).ToString(CultureInfo.InvariantCulture)}";

    private static string TextId(string path, int text) =>
        $"{path}#t{(text + 1).ToString("D3", CultureInfo.InvariantCulture)}";

    /// <summary>Columns in the game's font: half-width characters take one, full-width ones two.</summary>
    private static int Columns(string text)
    {
        try
        {
            return RioText.ShiftJis.GetByteCount(text);
        }
        catch (EncoderFallbackException)
        {
            return text.Length; // CheckCharacters reports what can't be written.
        }
    }

    private static byte[] Encode(string text, string id)
    {
        try
        {
            return RioText.ShiftJis.GetBytes(text);
        }
        catch (EncoderFallbackException)
        {
            throw new VntException($"The translation of {id} has characters the game can't show. Run 'vnt validate' to see which.");
        }
    }
}
