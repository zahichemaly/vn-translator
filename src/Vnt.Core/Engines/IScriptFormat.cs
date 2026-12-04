using Vnt.Core.Models;

namespace Vnt.Core.Engines;

/// <summary>Extracts translatable text from one script format and puts translations back.</summary>
public interface IScriptFormat
{
    /// <summary>Stored with each script in the project, e.g. <c>kag</c> or <c>scn</c>.</summary>
    string Id { get; }

    /// <summary>Whether a file at this path is a script in this format.</summary>
    bool CanHandle(string path);

    /// <summary>The script's translatable lines. IDs must be unique and the same every time the same file is read.</summary>
    IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile);

    /// <summary>
    /// The script with the translations and translated speaker names put in. Line breaks in translations are
    /// <c>\n</c> and must become the format's own line breaks. Everything else stays exactly as it was.
    /// </summary>
    byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile);

    /// <summary>Problems that would make the game show a translation wrong, such as characters it reads as formatting.</summary>
    IReadOnlyList<string> CheckTranslation(string translation);

    /// <summary>
    /// Problems with <paramref name="translation"/> as the translation of <paramref name="unit"/>: those of
    /// <see cref="CheckTranslation(string)"/>, and those that depend on the line, such as a translation longer than the
    /// room the line has in a compiled script. <c>validate</c> and <c>translate</c> check with this one.
    /// </summary>
    IReadOnlyList<string> CheckTranslation(TextUnit unit, string translation) => CheckTranslation(translation);

    /// <summary>
    /// What <see cref="CheckTranslation"/> enforces, as instructions for a translator, for example "Don't use '['".
    /// Sent to the AI model with every request. Empty when the format escapes everything itself.
    /// </summary>
    IReadOnlyList<string> TranslationRules => [];

    /// <summary>
    /// The translation with the format's codes for drawing it at <paramref name="percent"/> of the normal text size,
    /// as <c>{placeholders}</c>, or null when the format can't change the size. Used to fit lines too long for the
    /// message window (see <see cref="Text.WrapSettings.MinScale"/>).
    /// </summary>
    /// <param name="fontSize">The normal text size in pixels (<see cref="Text.WrapSettings.FontSize"/>), for formats
    /// that set sizes in pixels rather than in percent.</param>
    string? ScaleText(string translation, int percent, double fontSize) => null;

    /// <summary>
    /// The translation as the game will draw it, before word wrap measures it: for example typographic punctuation a
    /// format writes as ASCII, which changes the width. <see cref="Inject"/> gets the result.
    /// </summary>
    string PrepareTranslation(string translation) => translation;

    /// <summary>
    /// Whether a translation too long for the message window can be shown as several messages, one click each. If so,
    /// <c>repack</c> splits the wrapped rows into parts of <see cref="Text.WrapSettings.MaxLines"/> rows and joins them
    /// with <see cref="MessageBreak"/>, which <see cref="Inject"/> turns into the format's own message boundaries.
    /// </summary>
    bool CanSplitMessages => false;

    /// <summary>Separates the messages a long translation is split into (see <see cref="CanSplitMessages"/>).</summary>
    const char MessageBreak = '\f';

    /// <summary>Problems that would make the game show a translated speaker name wrong, or crash on it.</summary>
    IReadOnlyList<string> CheckName(string name) => [];

    /// <summary>
    /// Whether <see cref="Inject"/> can give single translated lines of this script another shown speaker, or none
    /// (<see cref="PatchContent.Speakers"/>). Test patches use it to show a test name, or no name, on a line.
    /// </summary>
    bool CanSetSpeakers(string path, byte[] data) => false;

    /// <summary>
    /// Whether the format's files are tables the game looks speakers up in by the name the scripts give them, such as
    /// one that finds each speaker's face picture. They hold no lines: <c>repack</c> puts the translated speaker names
    /// into them with <see cref="Inject"/>, without translations, so the game still finds the translated speakers.
    /// </summary>
    bool IsNameTable => false;

    /// <summary>
    /// For a name table (<see cref="IsNameTable"/>): why translated names can't go into it, such as a name longer than
    /// the room the table has for it, each with the name as the game writes it. <c>validate</c> reports them, and
    /// <see cref="Inject"/> refuses them.
    /// </summary>
    /// <param name="names">Speaker name as it appears in the game → English name.</param>
    IReadOnlyList<(string Name, string Problem)> CheckNames(string path, byte[] data, IReadOnlyDictionary<string, string> names) => [];

    /// <summary>
    /// Whether the format's lines are names the game both looks things up by and shows, such as the outfit and
    /// expression names its scripts pick sprites by, which a sprite viewer draws on its buttons. Translating them where
    /// they're defined would break the lookups, so <c>repack</c> leaves these files as they are and gives the
    /// translations to the scripts that draw the names instead (<see cref="ShowsKeys"/>). <c>unpack</c> offers these
    /// lines only when such a script exists.
    /// </summary>
    bool HasShownKeys => false;

    /// <summary>Whether the format's scripts can draw the names of a <see cref="HasShownKeys"/> format (see <see cref="ShowsKeys"/>).</summary>
    bool CanShowKeys => false;

    /// <summary>
    /// Whether this script draws names of a <see cref="HasShownKeys"/> format. If so, <see cref="Inject"/> makes it draw
    /// the translations in <see cref="PatchContent.ShownKeys"/> in their place, and <c>repack</c> puts it into the patch
    /// even when it has no translated lines of its own.
    /// </summary>
    bool ShowsKeys(string path, byte[] data) => false;

    /// <summary>
    /// Whether the format's scripts can use text as lookup keys (see <see cref="FindLookupKeys"/>), so <c>unpack</c>
    /// reads every script of the format for keys before extracting any lines.
    /// </summary>
    bool UsesLookupKeys => false;

    /// <summary>
    /// Text the script uses as a key to look something up, such as a table that maps each question to a picture of
    /// it, in the same form as <see cref="TextUnit.Source"/>. A line whose text is a key in any script of the game
    /// isn't offered for translation: translating where the text is shown but not where it's looked up would break
    /// the lookup.
    /// </summary>
    IReadOnlyCollection<string> FindLookupKeys(string path, byte[] data) => [];
}

/// <summary>What to put into a script.</summary>
/// <param name="Translations">Line ID → English text, already word-wrapped.</param>
/// <param name="Names">Speaker name as it appears in the game → English name.</param>
/// <param name="Speakers">
/// For test patches, and only for formats that <see cref="IScriptFormat.CanSetSpeakers"/>: line ID → the speaker
/// that translated line shows instead of its own, or an empty string for none. Other lines of the same speaker keep
/// their name, and <paramref name="Names"/> doesn't apply to these lines.
/// </param>
/// <param name="ShownKeys">
/// Names the game looks things up by and shows (<see cref="IScriptFormat.HasShownKeys"/>) → English, for the scripts
/// that draw them (<see cref="IScriptFormat.ShowsKeys"/>). Null or empty when none is translated.
/// </param>
public sealed record PatchContent(
    IReadOnlyDictionary<string, string> Translations,
    IReadOnlyDictionary<string, string> Names,
    IReadOnlyDictionary<string, string>? Speakers = null,
    IReadOnlyDictionary<string, string>? ShownKeys = null)
{
    public static IReadOnlyDictionary<string, string> NoNames { get; } = new Dictionary<string, string>();
}
