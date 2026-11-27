using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Storage;

namespace Vnt.Core.Pipeline;

/// <summary>A script of <c>vnt repack --flag-scripts</c>, and the line that shows its name.</summary>
/// <param name="Script">The script's path, as in the translation folder without <c>.json</c>.</param>
/// <param name="Unit">The line that shows the name: the script's first dialogue line; null when it has none.</param>
/// <param name="Text">
/// What the line shows: the script's path, with full-width forms of the characters the game can't show (such as
/// <c>_</c> in Shiina Rio); null when the script isn't flagged.
/// </param>
/// <param name="Problem">Why the script isn't flagged; null when it is.</param>
public sealed record ScriptFlag(string Script, TextUnit? Unit, string? Text, string? Problem)
{
    public bool IsFlagged => Text is not null;
}

/// <summary>
/// <c>vnt repack --flag-scripts</c>: the first dialogue line of every script shows the script's path instead of its
/// own text, so a player sees in the game where each script starts, such as the one a new game opens with. The line
/// keeps its speaker. Scripts without dialogue (choices, interface text) aren't flagged.
/// </summary>
internal static class ScriptFlags
{
    /// <summary>The flag of each script, in the order given.</summary>
    public static IReadOnlyList<ScriptFlag> Build(IReadOnlyList<(StoreFile Store, string Script)> stores, IReadOnlyList<IScriptFormat> formats)
    {
        var flags = new List<ScriptFlag>(stores.Count);
        foreach ((StoreFile store, string script) in stores)
        {
            if (store.Units.FirstOrDefault(u => u.Kind == TextKind.Dialogue) is not { } unit)
            {
                flags.Add(new ScriptFlag(script, null, null, "no dialogue line"));
                continue;
            }

            IScriptFormat? format = formats.FirstOrDefault(f => f.Id == store.Format);
            flags.Add(ShowableName(format, unit, script, out IReadOnlyList<string> problems) is { } text
                ? new ScriptFlag(script, unit, text, null)
                : new ScriptFlag(script, unit, null, $"the game can't show the name: {string.Join("; ", problems)}"));
        }

        return flags;
    }

    /// <summary>
    /// <paramref name="name"/> as <paramref name="unit"/> can show it: as it is when the format takes it, else with
    /// full-width forms of the ASCII symbols the format refuses on their own, then of every symbol, then of every
    /// character. Null when the format refuses all of them; <paramref name="problems"/> then says why it refuses the
    /// name as it is.
    /// </summary>
    internal static string? ShowableName(IScriptFormat? format, TextUnit unit, string name, out IReadOnlyList<string> problems)
    {
        problems = format?.CheckTranslation(unit, name) ?? [];
        if (format is null || problems.Count == 0)
        {
            return name;
        }

        string refusedOnly = string.Concat(name.Select(c =>
            IsAsciiSymbol(c) && format.CheckTranslation(unit, c.ToString()).Count > 0 ? FullWidth(c) : c));
        string symbols = string.Concat(name.Select(c => IsAsciiSymbol(c) ? FullWidth(c) : c));
        string all = string.Concat(name.Select(FullWidth));
        return new[] { refusedOnly, symbols, all }.FirstOrDefault(candidate => format.CheckTranslation(unit, candidate).Count == 0);
    }

    private static bool IsAsciiSymbol(char c) => c is > ' ' and <= '~' && !char.IsAsciiLetterOrDigit(c);

    /// <summary>The full-width form of a printable ASCII character (U+FF01 to U+FF5E); other characters as they are.</summary>
    private static char FullWidth(char c) => c is > ' ' and <= '~' ? (char)(c - '!' + '！') : c;
}
