using System.Globalization;
using System.Text;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.ShiinaRio.Txt;

namespace Vnt.ShiinaRio.Scn;

/// <summary>
/// The choice menus of Shiina Rio's compiled system scripts (<c>.SCN</c>, such as <c>SRC_MAIN.SCN</c>), milestone
/// 8.5: each option is a line to translate, and translated menus are written back by appending them to the script
/// (see <see cref="ScnMenus"/>). Scripts without menus hold no text. Checked in the fifth test game, whose menu box
/// fits a 44-character option (dev-docs/games/bloody-rondo.md).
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

        return units;
    }

    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile)
    {
        IReadOnlyList<ScnMenu> menus = ScnMenus.Find(data);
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

        return replacements.Count == 0 ? data : ScnMenus.Replace(data, replacements);
    }

    public IReadOnlyList<string> CheckTranslation(string translation)
    {
        List<string> problems = RioTxtScriptFormat.CheckCharacters(translation);
        if (translation.Contains('\n', StringComparison.Ordinal))
        {
            problems.Add("a choice is one line: remove the line break");
        }

        int columns = Columns(PrepareTranslation(translation));
        if (columns > MaxOptionColumns)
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
    ];

    /// <summary>Curly quotes, the ellipsis and the dash become ASCII, as in the story scripts.</summary>
    public string PrepareTranslation(string translation) => RioTxtScriptFormat.ReplaceTypography(translation);

    private static string UnitId(string path, int menu, int option) =>
        $"{path}#m{(menu + 1).ToString("D2", CultureInfo.InvariantCulture)}.{(option + 1).ToString(CultureInfo.InvariantCulture)}";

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
