using System.Globalization;
using System.Text;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.KiriKiri.Text;

namespace Vnt.KiriKiri.Ks;

/// <summary>
/// KAG scenarios (<c>*.ks</c>): the story text of classic KiriKiri games, and the text of system and menu scripts.
/// See <see cref="KagParser"/> for how messages are found.
/// <para>
/// Line IDs follow the labels: <c>path#label002728.0</c> is the first message after <c>*label002728</c>, and
/// <c>path#0</c> the first one before any label. A label used twice gets <c>~2</c>.
/// </para>
/// <para>
/// Translations are spliced back by position, so everything else in the script stays as it was, and messages
/// left untranslated stay byte for byte. Speaker names are changed in the name tag's attribute (for example
/// <c>[name fn="双葉"]</c>), or, in line mode, become the shown name of the name line (<c>【徹】</c> becomes
/// <c>【徹/Toru】</c>, keeping the name the game finds the character and voice by). The patched script is written as
/// UTF-16 with a byte order mark, which KiriKiri reads.
/// </para>
/// </summary>
public sealed class KsScriptFormat : IScriptFormat
{
    public string Id => "ks";

    public bool CanHandle(string path) => path.EndsWith(".ks", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile)
    {
        int order = 0;
        return KagParser.Parse(KiriKiriText.Decode(data).Text)
            .Select(m => new TextUnit
            {
                Id = UnitId(path, m),
                Kind = TextKind.Dialogue,
                // A line-mode name line with a blank shown name names who speaks without showing it.
                Speaker = m.Speaker is { Hidden: false } speaker ? speaker.Name : null,
                Source = m.Source,
                Context = new TextContext(
                    ++order, m.Label is null ? null : "*" + m.Label,
                    Note: m.Speaker is { Hidden: true } hidden ? $"spoken by {hidden.Name}, whose name the game doesn't show" : null),
            })
            .ToList();
    }

    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile)
    {
        string text = KiriKiriText.Decode(data).Text;
        var edits = new List<(int Start, int End, string Replacement)>();
        var renamed = new HashSet<int>();
        foreach (KagMessage message in KagParser.Parse(text))
        {
            if (content.Translations.TryGetValue(UnitId(path, message), out string? translation) && translation != message.Source)
            {
                edits.Add((message.Start, message.End, FromTranslation(translation, message.StartsLine, message.LineMode)));
            }

            // A line-mode name line names every message of its page, so it's changed once.
            if (message.Speaker is { Hidden: false } speaker && content.Names.TryGetValue(speaker.Name, out string? english)
                && english != speaker.Name && renamed.Add(speaker.Start) && NameEdit(speaker, english) is { } edit)
            {
                edits.Add(edit);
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

    /// <summary>
    /// Nothing to flag: brackets and line-start characters are escaped when the text is written. Ruby shown as
    /// <c>[よみ]字</c> isn't written back; an English translation simply leaves it out.
    /// </summary>
    public IReadOnlyList<string> CheckTranslation(string translation) => [];

    /// <summary>
    /// <c>[font size=31]</c> draws the rest of the message at that size in pixels, and <c>[font size=default]</c>
    /// goes back to the normal size. Unlike <c>[resetfont]</c>, it leaves the face, colour and bold alone
    /// (KAG's <c>MessageLayer.setFont</c>). The size is rounded down, so the line is never wider than measured.
    /// </summary>
    public string? ScaleText(string translation, int percent, double fontSize)
    {
        int size = Math.Max(1, (int)Math.Floor(fontSize * percent / 100 + 1e-9));
        return $"{{[font size={size.ToString(CultureInfo.InvariantCulture)}]}}{translation}{{[font size=default]}}";
    }

    private static string UnitId(string path, KagMessage message) =>
        message.Label is null ? $"{path}#{message.Index}" : $"{path}#{message.Label}.{message.Index}";

    /// <summary>
    /// A translation in KAG form: line breaks become <c>[r]</c>, <c>{[tag]}</c> placeholders become the tag, a
    /// literal <c>[</c> becomes <c>[[</c>, and a <c>*</c>, <c>;</c> or <c>@</c> that would start the line (and turn it
    /// into a label, comment or command) is written with <c>[ch]</c>. In line mode, a <c>【</c> that would start the
    /// line (and a name) follows KAGEX's <c>[nul]</c>, a character that shows nothing.
    /// </summary>
    internal static string FromTranslation(string translation, bool startsLine, bool lineMode = false)
    {
        var result = new StringBuilder(translation.Length + 16);
        string text = translation.Replace("\r", "", StringComparison.Ordinal);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if ((c == '{' || c == '}') && i + 1 < text.Length && text[i + 1] == c)
            {
                result.Append(c);
                i++;
            }
            else if (c == '{' && text.IndexOf('}', i + 1) is int end and > 0)
            {
                result.Append(text, i + 1, end - i - 1);
                i = end;
            }
            else if (c == '\n')
            {
                result.Append("[r]");
            }
            else if (c == '[')
            {
                result.Append("[[");
            }
            else if (i == 0 && startsLine && c is '*' or ';' or '@')
            {
                result.Append("[ch text=\"").Append(c).Append("\"]");
            }
            else if (i == 0 && startsLine && lineMode && c == '【')
            {
                result.Append("[nul]【");
            }
            else
            {
                result.Append(c);
            }
        }

        return result.ToString();
    }

    /// <summary>
    /// Replaces a name attribute's value, quoting it when the new value needs quotes; or, on a line-mode name line,
    /// writes the shown name, without what would end the name or start a tag. Null when nothing is left to write.
    /// </summary>
    private static (int Start, int End, string Replacement)? NameEdit(KagSpeaker name, string english)
    {
        int end = name.Start + name.Length;
        if (name.InText)
        {
            string shown = new([.. english.Where(c => c is not ('】' or '[' or ']' or '\r' or '\n'))]);
            return shown.Trim().Length == 0 ? null : (name.Start, end, name.Prefix + shown);
        }

        if (name.Quote is { } quote)
        {
            return (name.Start, end, english.Replace(quote.ToString(), "", StringComparison.Ordinal));
        }

        bool needsQuotes = english.Any(c => char.IsWhiteSpace(c) || c is ']' or '"' or '\'');
        string value = needsQuotes ? $"\"{english.Replace("\"", "", StringComparison.Ordinal)}\"" : english;
        return (name.Start, end, value);
    }
}
