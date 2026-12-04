using System.Globalization;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.KiriKiri.Text;
using Vnt.KiriKiri.Tjs;

namespace Vnt.KiriKiri.Stand;

/// <summary>
/// KAGEX's sprite information files (<c>*_info.txt</c>, one per character and pose, in the fourth test game's
/// <c>fgimage.xp3</c>): tab-separated lines that name each outfit (<c>dress	私服	diff	基本	私服</c>) and expression
/// (<c>face	ジト目	base	表情/08</c>) and the layers that draw it; <c>#</c> starts a comment.
/// <para>
/// The scripts pick sprites by these names (<c>face=ジト目</c> in the scenarios), so they're keys: this format offers
/// them, but they're never changed here (<see cref="HasShownKeys"/>). A sprite viewer that draws them as text on its
/// buttons, as the fourth test game's does (<see cref="TjsScriptFormat.ShowsKeys"/>), draws the translations instead.
/// Each file offers each name once; line IDs are <c>path#line</c>, the line the name is defined on, from 1.
/// </para>
/// </summary>
public sealed class StandInfoFormat : IScriptFormat
{
    /// <summary>The commands that name what the viewer shows, with what translators are told about them.</summary>
    private static readonly Dictionary<string, string> Notes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["dress"] = "sprite viewer: an outfit, on a small button",
        ["face"] = "sprite viewer: an expression, on a small button",
    };

    public string Id => "standinfo";

    public bool CanHandle(string path) => path.EndsWith("_info.txt", StringComparison.OrdinalIgnoreCase);

    public bool HasShownKeys => true;

    public IReadOnlyList<string> TranslationRules { get; } =
    [
        "Lines whose \"note\" starts with \"sprite viewer\" are the names of a character's outfits and expressions, on " +
        "small buttons: a word or two, as \"Casual\" or \"Smile\".",
    ];

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile)
    {
        var units = new List<TextUnit>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach ((int line, string name, string note) in Names(KiriKiriText.Decode(data).Text))
        {
            if (seen.Add(name))
            {
                units.Add(new TextUnit
                {
                    Id = $"{path}#{line.ToString(CultureInfo.InvariantCulture)}",
                    Kind = TextKind.System,
                    Source = name,
                    Context = new TextContext(units.Count + 1, Line: line, Note: note),
                });
            }
        }

        return units;
    }

    /// <summary>The file as it is: its names are keys, and the scripts that draw them take the translations.</summary>
    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile) => data;

    public IReadOnlyList<string> CheckTranslation(string translation) =>
        translation.Contains('\n', StringComparison.Ordinal) ? ["the sprite viewer's buttons show one line: remove the line break"] : [];

    /// <summary>
    /// The outfit and expression names with Japanese, in order, with their line and note. A name with a brace is left
    /// out: translators would see it as a placeholder.
    /// </summary>
    private static IEnumerable<(int Line, string Name, string Note)> Names(string text)
    {
        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string[] columns = lines[i].TrimEnd('\r').Split('\t');
            if (columns.Length >= 2
                && Notes.TryGetValue(columns[0], out string? note)
                && columns[1] is { Length: > 0 } name
                && TjsScriptFormat.HasJapanese(name)
                && name.IndexOfAny(['{', '}']) < 0)
            {
                yield return (i + 1, name, note);
            }
        }
    }
}
