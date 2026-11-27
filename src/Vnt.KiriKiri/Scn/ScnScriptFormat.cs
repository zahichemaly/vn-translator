using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.KiriKiri.Psb;

namespace Vnt.KiriKiri.Scn;

/// <summary>
/// Compiled KiriKiri scenarios (<c>*.scn</c>, PSB), such as <c>1_01.ks.scn</c> or <c>s101.txt.scn</c>. Text lives in
/// <c>scenes[].texts</c>, choices in <c>scenes[].selects[].text</c> and scene titles in <c>scenes[].title</c>; other
/// .scn files (character and scene tables) have no scenes and so no text. Two text layouts exist (the same ones
/// scn-tool handles):
/// <list type="bullet">
/// <item>v1: <c>[name, display_name, text, voice, flag, state, nowait, speech_text, search_text]</c>; the last three
/// are optional</item>
/// <item>v2: <c>[name, [[display_name, text, speech_text, search_text], …]]</c>, sometimes with one extra value before
/// the list</item>
/// </list>
/// Line IDs follow the position: <c>path#s3.t12</c> (scene 3, text 12), <c>#s3.t12.d0</c> for v2 dialogues,
/// <c>#s3.c0</c> for choices and <c>#s3.title</c>.
/// <para>
/// Speaker names are translated through the display name: the game shows <c>display_name</c> when it is set and
/// <c>name</c> otherwise, and it also uses <c>name</c> as an internal ID, so only <c>display_name</c> is changed.
/// </para>
/// <para>
/// The speech and search texts are copies of the message without codes, for text-to-speech and the scene search
/// (KAGEX's <c>system/StorageData.tjs</c>). When a message is translated they get the plain translation, so every
/// copy of the line changes together.
/// </para>
/// </summary>
public sealed class ScnScriptFormat : IScriptFormat
{
    public string Id => "scn";

    public bool CanHandle(string path) => path.EndsWith(".scn", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile) =>
        Collect(path, PsbDocument.Load(data).File.Root).Select(slot => slot.Unit).ToList();

    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile)
    {
        PsbDocument document = PsbDocument.Load(data);
        List<Slot> slots = Collect(path, document.File.Root);
        bool escapeNewlines = UsesNewlineEscapes(slots);
        foreach (Slot slot in slots)
        {
            if (!content.Translations.TryGetValue(slot.Unit.Id, out string? translation))
            {
                continue;
            }

            // Only messages go through the game's text renderer; choices and titles may be drawn as they are.
            string raw = ScnText.FromTranslation(translation, escapeNewlines, escapeSymbols: slot.Unit.Kind == TextKind.Dialogue);
            if (raw == slot.Raw)
            {
                continue;
            }

            slot.Set(new PsbString(raw));
            string plain = ScnText.ToPlainText(translation);
            slot.SetCopies?.Invoke(ScnText.ToSpeechText(plain), plain);
        }

        if (content.Names.Count > 0)
        {
            foreach (TextSite site in TextSites(document.File.Root))
            {
                if (site.Speaker is { } speaker && content.Names.TryGetValue(speaker, out string? name))
                {
                    site.Container[site.DisplayIndex] = new PsbString(name);
                }
            }
        }

        if (content.Speakers is { Count: > 0 } speakers)
        {
            SetSpeakers(path, document.File.Root, speakers);
        }

        return document.Save();
    }

    /// <summary>
    /// Each text has its own name and display name, so any line can show another speaker, or none.
    /// </summary>
    public bool CanSetSpeakers(string path, byte[] data) => true;

    /// <summary>
    /// Gives single texts another shown speaker, or none (<see cref="PatchContent.Speakers"/>). The display name shows
    /// the speaker; a text without a name also gets the first character name the script uses, since the game looks
    /// characters up by name. For none, both are cleared; in the v2 layout the name is shared by the text's dialogues,
    /// so only the display name is.
    /// </summary>
    private static void SetSpeakers(string path, PsbValue root, IReadOnlyDictionary<string, string> speakers)
    {
        List<TextSite> sites = [.. TextSites(root)];
        string? lookup = sites.Select(s => s.Name).FirstOrDefault(n => n is not null);
        foreach (TextSite site in sites)
        {
            if (!speakers.TryGetValue($"{path}#{site.Id}", out string? shown))
            {
                continue;
            }

            if (shown.Length == 0)
            {
                site.Container[site.DisplayIndex] = PsbNull.Instance;
                if (site.NameIndex is { } index)
                {
                    site.Container[index] = PsbNull.Instance;
                }

                continue;
            }

            site.Container[site.DisplayIndex] = new PsbString(shown);
            if (site.NameIndex is { } nameIndex && OptionalString(site.Container, nameIndex) is null)
            {
                site.Container[nameIndex] = new PsbString(lookup ?? shown);
            }
        }
    }

    public IReadOnlyList<string> TranslationRules { get; } =
    [
        "Don't use '[' outside placeholders: the game reads it as the start of a ruby reading. Use ( ) instead.",
        "Don't write the game's formatting codes (such as %f…; or #…;) outside placeholders.",
    ];

    public IReadOnlyList<string> CheckTranslation(string translation)
    {
        var problems = new List<string>();
        string outside = ScnText.WithoutPlaceholders(translation);
        if (outside.Contains('[', StringComparison.Ordinal))
        {
            problems.Add("contains '[', which the game reads as the start of a ruby reading; use another bracket such as （ ） or ( )");
        }

        foreach (string code in ScnText.FindCodes(outside).Distinct(StringComparer.Ordinal))
        {
            problems.Add($"contains '{code}', which the game reads as a formatting code; keep codes inside {{placeholders}}");
        }

        return problems;
    }

    /// <summary>
    /// <c>%90;</c> draws the rest of the message at 90% of the normal size, and <c>%;</c> goes back to the normal
    /// size so the next message isn't affected (KAGEX's <c>TextTagConverter.tjs</c>).
    /// </summary>
    public string? ScaleText(string translation, int percent, double fontSize) => $"{{%{percent};}}{translation}{{%;}}";

    /// <summary>
    /// A translatable string in the value tree (<paramref name="Raw"/> as stored), how to replace it, and how to
    /// update the copies kept for speech and search, if it has any.
    /// </summary>
    private sealed record Slot(TextUnit Unit, string Raw, Action<PsbValue> Set, Action<string, string>? SetCopies = null);

    /// <summary>
    /// A message: the list holding its text and display name, the outer (internal) name, and where the list keeps
    /// its speech and search copies.
    /// </summary>
    /// <param name="NameIndex">Where the name is in <see cref="Container"/> (v1); null when the text's dialogues share it (v2).</param>
    private sealed record TextSite(
        string Id, string? Label, List<PsbValue> Container, int TextIndex, int DisplayIndex, string? Name, int[] CopyIndexes, int? NameIndex = null)
    {
        public string? Speaker => OptionalString(Container, DisplayIndex) ?? Name;

        public string Text => ((PsbString)Container[TextIndex]).Value;

        /// <summary>
        /// Replaces the speech and search copies (<see cref="CopyIndexes"/>, speech first) that exist as strings. A text
        /// without them gets them when its speech copy differs from the plain text: the game would otherwise speak, and so
        /// evaluate, the text itself (<see cref="ScnText.ToSpeechText"/>). In the v1 layout the nowait value before them
        /// stays null.
        /// </summary>
        public void SetCopies(string speech, string search)
        {
            bool add = speech != search && Container.Count >= CopyIndexes[0] - 1;
            foreach ((int index, string value) in new[] { (CopyIndexes[0], speech), (CopyIndexes[1], search) })
            {
                if (index < Container.Count && Container[index] is PsbString)
                {
                    Container[index] = new PsbString(value);
                }
                else if (add)
                {
                    while (Container.Count <= index)
                    {
                        Container.Add(PsbNull.Instance);
                    }

                    Container[index] = new PsbString(value);
                }
            }
        }
    }

    /// <summary>
    /// Whether the file writes line breaks as the escape <c>\n</c> rather than a newline character. Files that use
    /// neither get newline characters, which KAGEX also reads as line breaks.
    /// </summary>
    private static bool UsesNewlineEscapes(List<Slot> slots) =>
        slots.Any(s => s.Raw.Contains(@"\n", StringComparison.Ordinal)) && !slots.Any(s => s.Raw.Contains('\n'));

    private static List<Slot> Collect(string path, PsbValue root)
    {
        var slots = new List<Slot>();
        int order = 0;
        TextUnit NewUnit(string id, TextKind kind, string? speaker, string raw, string? label) => new()
        {
            Id = $"{path}#{id}",
            Kind = kind,
            Speaker = speaker,
            Source = ScnText.ToSource(raw),
            Context = new TextContext(++order, label),
        };

        foreach ((int index, PsbObject scene) in Scenes(root))
        {
            string? label = (scene["label"] as PsbString)?.Value;

            if (scene["title"] is PsbString { Value.Length: > 0 } title)
            {
                slots.Add(new Slot(NewUnit($"s{index}.title", TextKind.Title, null, title.Value, label), title.Value, v => scene.Set("title", v)));
            }

            foreach (TextSite site in SceneTexts(index, scene, label))
            {
                slots.Add(new Slot(
                    NewUnit(site.Id, TextKind.Dialogue, site.Speaker, site.Text, site.Label),
                    site.Text,
                    v => site.Container[site.TextIndex] = v,
                    site.SetCopies));
            }

            if (scene["selects"] is PsbList selects)
            {
                for (int c = 0; c < selects.Items.Count; c++)
                {
                    if (selects.Items[c] is PsbObject select && select["text"] is PsbString choice)
                    {
                        slots.Add(new Slot(NewUnit($"s{index}.c{c}", TextKind.Choice, null, choice.Value, label), choice.Value, v => select.Set("text", v)));
                    }
                }
            }
        }

        return slots;
    }

    private static IEnumerable<TextSite> TextSites(PsbValue root) =>
        Scenes(root).SelectMany(s => SceneTexts(s.Index, s.Scene, (s.Scene["label"] as PsbString)?.Value));

    private static IEnumerable<(int Index, PsbObject Scene)> Scenes(PsbValue root)
    {
        if (root is PsbObject rootObject && rootObject["scenes"] is PsbList scenes)
        {
            for (int s = 0; s < scenes.Items.Count; s++)
            {
                if (scenes.Items[s] is PsbObject scene)
                {
                    yield return (s, scene);
                }
            }
        }
    }

    private static IEnumerable<TextSite> SceneTexts(int sceneIndex, PsbObject scene, string? label)
    {
        if (scene["texts"] is not PsbList texts)
        {
            yield break;
        }

        for (int t = 0; t < texts.Items.Count; t++)
        {
            if (texts.Items[t] is not PsbList text)
            {
                continue;
            }

            List<PsbValue> items = text.Items;
            string id = $"s{sceneIndex}.t{t}";
            string? name = OptionalString(items, 0);

            // v1: [name, display_name, text, voice, flag, state, nowait, speech_text, search_text]
            if (items.Count >= 3 && IsOptionalString(items[0]) && IsOptionalString(items[1]) && items[2] is PsbString)
            {
                yield return new TextSite(id, label, items, TextIndex: 2, DisplayIndex: 1, name, CopyIndexes: [7, 8], NameIndex: 0);
                continue;
            }

            // v2: [name, [[display_name, text, speech_text, search_text], ...]] or [name, x, [[...]]]
            foreach (int index in new[] { 1, 2 })
            {
                if (index < items.Count && items[index] is PsbList dialogues && dialogues.Items.Count > 0
                    && dialogues.Items.All(d => d is PsbList { Items.Count: >= 2 } entry && IsOptionalString(entry.Items[0]) && entry.Items[1] is PsbString))
                {
                    for (int d = 0; d < dialogues.Items.Count; d++)
                    {
                        yield return new TextSite(
                            $"{id}.d{d}", label, ((PsbList)dialogues.Items[d]).Items, TextIndex: 1, DisplayIndex: 0, name, CopyIndexes: [2, 3]);
                    }

                    break;
                }
            }
        }
    }

    private static bool IsOptionalString(PsbValue value) => value is PsbString or PsbNull;

    private static string? OptionalString(List<PsbValue> items, int index) =>
        index < items.Count && items[index] is PsbString { Value.Length: > 0 } s ? s.Value : null;
}
