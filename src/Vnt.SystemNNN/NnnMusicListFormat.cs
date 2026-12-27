using Vnt.Core.Engines;
using Vnt.Core.Models;

namespace Vnt.SystemNNN;

/// <summary>
/// The music room's track titles, in <c>nya\listenbgmlist.xtx</c>. The engine draws a title as text, so in
/// single-byte mode, which patches use (<see cref="NnnCodes"/>), a Japanese title draws as garbage: the titles are
/// interface lines to translate. Line IDs are the file and the track's number (<c>nya/listenbgmlist.xtx#1</c>). Only
/// titles with Japanese are offered.
/// <para>
/// The file is plain Shift-JIS, read as words like the settings (<see cref="NnnSettingsTextFormat"/>): split at spaces,
/// tabs, commas and line breaks, two commas in a row giving an empty word. Each track is <see cref="WordsPerTrack"/>
/// words, the title first, then the music file, its length and the conditions for listing it
/// (<c>櫻舞う,yu-ka_s,1,59,@,@,@,@</c>). So a title can't hold a comma, which <see cref="CheckTranslation"/>
/// reports, and <see cref="Inject"/> writes a space as for the settings
/// (<see cref="NnnSettingsTextFormat.Blank"/>).
/// </para>
/// <para>
/// MinDeaD BlooD centres each title on a point left of its list's middle, so a long title grows past the list's left
/// edge: about 23 characters fit (dev-docs/games/mindead-blood.md). The note asks translators to keep titles short.
/// </para>
/// </summary>
internal sealed class NnnMusicListFormat : IScriptFormat
{
    /// <summary>The list's path in the game folder.</summary>
    public const string ListPath = "nya/listenbgmlist.xtx";

    /// <summary>The words of one track; the title is the first.</summary>
    public const int WordsPerTrack = 8;

    public string Id => "nnn-music-list";

    public bool CanHandle(string path) => path.Equals(ListPath, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile) =>
        [.. Titles(data).Select(title => new TextUnit
        {
            Id = $"{path}#{title.Track}",
            Kind = TextKind.System,
            Source = NnnCodes.ToSource(NnnText.Decode(data.AsSpan(title.Start, title.Length))),
            Context = new TextContext(title.Track, Note: $"the title of track {title.Track} in the music room, which centres it in a narrow list: keep it short"),
        })];

    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile)
    {
        bool singleByte = SystemNNNEngine.IsSingleByte(profile);
        var patched = new List<byte>(data.Length);
        int copied = 0;
        foreach (Title title in Titles(data))
        {
            string id = $"{path}#{title.Track}";
            string source = NnnCodes.ToSource(NnnText.Decode(data.AsSpan(title.Start, title.Length)));
            if (content.Translations.TryGetValue(id, out string? translation) && translation != source)
            {
                string game = NnnCodes.ToGame(PrepareTranslation(translation), singleByte);
                patched.AddRange(data.AsSpan(copied, title.Start - copied));
                patched.AddRange(NnnSettingsTextFormat.OneWord(NnnText.Encode(game, id), singleByte));
                copied = title.Start + title.Length;
            }
        }

        if (copied == 0)
        {
            return data;
        }

        patched.AddRange(data.AsSpan(copied));
        return [.. patched];
    }

    public IReadOnlyList<string> CheckTranslation(string translation) =>
        NnnSettingsTextFormat.CheckWord(translation, "a music room title");

    public IReadOnlyList<string> TranslationRules { get; } =
    [
        .. NnnCodes.Rules,
        "Write the music room's titles without commas, tabs or line breaks, as the game reads one only up to the first. Spaces are fine. At most 127 characters.",
    ];

    public string PrepareTranslation(string translation) => NnnCodes.Prepare(translation);

    /// <summary>A track's title with Japanese in it: the track's number from 1, and where its bytes are.</summary>
    private readonly record struct Title(int Track, int Start, int Length);

    /// <summary>The titles with Japanese, in track order: the first word of each whole track.</summary>
    private static IEnumerable<Title> Titles(byte[] data)
    {
        List<(int Start, int Length)> words = Words(data);
        for (int track = 0; track < words.Count / WordsPerTrack; track++)
        {
            (int start, int length) = words[track * WordsPerTrack];
            if (data.AsSpan(start, length).ContainsAnyInRange((byte)(NnnSettingsTextFormat.Blank + 1), (byte)0xFF))
            {
                yield return new Title(track + 1, start, length);
            }
        }
    }

    /// <summary>
    /// The words as the engine reads them: before each, spaces, tabs and line breaks are skipped, and then one comma
    /// and the spaces after it; a word ends at a space, tab, comma or line break. No Shift-JIS character has one of
    /// those bytes in it, so the bytes can be read one at a time.
    /// </summary>
    internal static List<(int Start, int Length)> Words(byte[] data)
    {
        static bool IsSpace(byte b) => b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n';

        var words = new List<(int, int)>();
        int i = 0;
        while (true)
        {
            while (i < data.Length && IsSpace(data[i]))
            {
                i++;
            }

            if (i < data.Length && data[i] == (byte)',')
            {
                i++;
                while (i < data.Length && IsSpace(data[i]))
                {
                    i++;
                }
            }

            if (i >= data.Length || data[i] == 0)
            {
                return words;
            }

            int start = i;
            while (i < data.Length && data[i] is not (0 or (byte)',') && !IsSpace(data[i]))
            {
                i++;
            }

            words.Add((start, i - start));
        }
    }
}
