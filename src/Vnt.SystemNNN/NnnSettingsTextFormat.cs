using System.Text.RegularExpressions;
using Vnt.Core.Engines;
using Vnt.Core.Models;

namespace Vnt.SystemNNN;

/// <summary>
/// The text the engine draws from its settings files (<c>init2\*.fxf</c>, or <c>init\*.xtx</c> in older games): the
/// backlog's heading and its entry for a choice, help in the settings screen, the music room's name for a track not yet
/// heard. In single-byte mode, which patches use (<see cref="NnnCodes"/>), Japanese left there draws as garbage, so these
/// are interface lines to translate like the scripts'. Line IDs are the file and the key
/// (<c>init2/backlog.fxf#barMessage</c>). Only values with Japanese are offered.
/// <para>
/// The engine reads a settings file as words, not lines: a key, then its value, each ending at a space, tab, comma or
/// line break, and at most <see cref="MaxBytes"/> bytes. A space in a value would cut it, and shift every key after it
/// (dev-docs/games/mindead-blood.md). So in single-byte mode <see cref="Inject"/> writes a space as
/// <see cref="Blank"/>, which doesn't end a word and draws as one. A translation has no commas, tabs or line breaks:
/// <see cref="CheckTranslation"/> reports them. <see cref="Inject"/> also cuts a value too long.
/// </para>
/// </summary>
internal sealed partial class NnnSettingsTextFormat : IScriptFormat
{
    /// <summary>The longest word the engine reads in a settings file; a longer one stops it reading the file.</summary>
    public const int MaxBytes = 127;

    /// <summary>The byte single-byte mode draws as an empty cell without ending a word.</summary>
    public const byte Blank = 0x80;

    public string Id => "nnn-settings";

    public bool CanHandle(string path) =>
        (path.StartsWith("init2/", StringComparison.OrdinalIgnoreCase) && path.EndsWith(".fxf", StringComparison.OrdinalIgnoreCase))
        || (path.StartsWith("init/", StringComparison.OrdinalIgnoreCase) && path.EndsWith(".xtx", StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile)
    {
        var units = new List<TextUnit>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, string value) in NnnSettings.Read(data, NnnSettings.IsScrambled(path)).Entries())
        {
            // The engine reads the first line of a key; the value is shown only if it holds Japanese.
            if (Note(key) is { } note && seen.Add(key) && value.Any(c => c > Blank))
            {
                units.Add(new TextUnit
                {
                    Id = $"{path}#{key}",
                    Kind = TextKind.System,
                    Source = NnnCodes.ToSource(value),
                    Context = new TextContext(units.Count + 1, Note: note),
                });
            }
        }

        return units;
    }

    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile)
    {
        NnnSettings settings = NnnSettings.Read(data, NnnSettings.IsScrambled(path));
        bool singleByte = SystemNNNEngine.IsSingleByte(profile);
        bool changed = false;
        foreach (TextUnit unit in Extract(path, data, profile))
        {
            if (content.Translations.TryGetValue(unit.Id, out string? translation) && translation != unit.Source)
            {
                string game = NnnCodes.ToGame(PrepareTranslation(translation), singleByte);
                settings.SetText(unit.Id[(path.Length + 1)..], OneWord(NnnText.Encode(game, unit.Id), singleByte));
                changed = true;
            }
        }

        return changed ? settings.ToBytes() : data;
    }

    public IReadOnlyList<string> CheckTranslation(string translation) => CheckWord(translation, "a settings text");

    /// <summary>
    /// The problems of a translation the engine reads as one word (<see cref="OneWord"/>): those of
    /// <see cref="NnnCodes.Problems"/>, a comma, tab or line break, and more than <see cref="MaxBytes"/> bytes.
    /// <paramref name="what"/> names the text, as in "a settings text".
    /// </summary>
    internal static IReadOnlyList<string> CheckWord(string translation, string what)
    {
        List<string> problems = [.. NnnCodes.Problems(translation)];
        string game = NnnCodes.ToGame(NnnCodes.Prepare(translation), singleByte: true);
        if (game.IndexOfAny(['\t', ',', '\r', '\n']) >= 0)
        {
            problems.Add($"{what} can't hold commas, tabs or line breaks, since the game reads it only up to the first");
        }

        if (NnnText.LenientShiftJis.GetByteCount(game) > MaxBytes)
        {
            problems.Add($"{what} can't be longer than {MaxBytes} characters");
        }

        return problems;
    }

    public IReadOnlyList<string> TranslationRules { get; } =
    [
        .. NnnCodes.Rules,
        "Write these settings texts without commas, tabs or line breaks, as the game reads one only up to the first. Spaces are fine. At most 127 characters.",
    ];

    /// <summary>
    /// A value the engine reads as one word: spaces, tabs and line breaks as <see cref="Blank"/> in single-byte mode
    /// and <c>_</c> otherwise, commas left out, and cut to <see cref="MaxBytes"/> bytes, never inside a Shift-JIS
    /// character.
    /// </summary>
    internal static byte[] OneWord(byte[] value, bool singleByte)
    {
        var word = new List<byte>(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            byte b = value[i];
            int size = IsLeadByte(b) && i + 1 < value.Length ? 2 : 1;
            if (word.Count + size > MaxBytes)
            {
                break;
            }

            if (size == 2)
            {
                word.Add(b);
                word.Add(value[++i]);
            }
            else if (b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            {
                word.Add(singleByte ? Blank : (byte)'_');
            }
            else if (b != (byte)',')
            {
                word.Add(b);
            }
        }

        return [.. word];
    }

    private static bool IsLeadByte(byte b) => b is >= 0x81 and <= 0x9F or >= 0xE0 and <= 0xFC;

    public string PrepareTranslation(string translation) => NnnCodes.Prepare(translation);

    /// <summary>What a key the engine draws shows, as a note for the translator; null for the other keys.</summary>
    internal static string? Note(string key)
    {
        if (FirstMessage().IsMatch(key))
        {
            return "a heading at the top of the backlog";
        }

        if (WindowMessage().IsMatch(key))
        {
            return "a row of help text in the settings screen, read with the other rows in their number order";
        }

        return key.ToLowerInvariant() switch
        {
            "titlemessage" => "the backlog's title",
            "barmessage" => "a rule drawn with characters across the backlog, under its heading",
            "uparrowmessage" => "the label of the backlog's scroll-up arrow",
            "downarrowmessage" => "the label of the backlog's scroll-down arrow",
            "voicemessage" => "the label of the backlog's button that plays a line's voice again",
            "backlogmessage" => "what the backlog shows for a choice the player made",
            "namewindowmessage" => "a label in the settings screen",
            "cannotmusicname" => "the music room's name for a track not yet heard",
            _ => null,
        };
    }

    [GeneratedRegex(@"^firstMessage\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FirstMessage();

    [GeneratedRegex(@"^windowMessage\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WindowMessage();
}
