using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.KiriKiri.Psb;

namespace Vnt.KiriKiri.Scn;

/// <summary>
/// Compiled KiriKiri scenarios (<c>*.ks.scn</c>, PSB). Text lives in <c>scenes[].texts</c>, choices in
/// <c>scenes[].selects[].text</c> and scene titles in <c>scenes[].title</c>. Two text layouts exist (the same ones
/// scn-tool handles):
/// <list type="bullet">
/// <item>v1: <c>[name, display_name, text, …]</c></item>
/// <item>v2: <c>[name, [[display_name, text, …], …]]</c>, sometimes with one extra value before the list</item>
/// </list>
/// Line IDs follow the position: <c>path#s3.t12</c> (scene 3, text 12), <c>#s3.t12.d0</c> for v2 dialogues,
/// <c>#s3.c0</c> for choices and <c>#s3.title</c>.
/// <para>
/// Speaker names are translated through the display name: the game shows <c>display_name</c> when it is set and
/// <c>name</c> otherwise, and it also uses <c>name</c> as an internal ID, so only <c>display_name</c> is changed.
/// </para>
/// </summary>
public sealed class ScnScriptFormat : IScriptFormat
{
    public string Id => "scn";

    public bool CanHandle(string path) => path.EndsWith(".ks.scn", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile) =>
        Collect(path, PsbDocument.Load(data).File.Root).Select(slot => slot.Unit).ToList();

    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile)
    {
        PsbDocument document = PsbDocument.Load(data);
        foreach (Slot slot in Collect(path, document.File.Root))
        {
            if (content.Translations.TryGetValue(slot.Unit.Id, out string? translation))
            {
                slot.Set(new PsbString(ScnText.FromTranslation(translation)));
            }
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

        return document.Save();
    }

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

    /// <summary>A translatable string in the value tree and how to replace it.</summary>
    private sealed record Slot(TextUnit Unit, Action<PsbValue> Set);

    /// <summary>
    /// A message: the list holding its text and display name, and the outer (internal) name.
    /// </summary>
    private sealed record TextSite(string Id, string? Label, List<PsbValue> Container, int TextIndex, int DisplayIndex, string? Name)
    {
        public string? Speaker => OptionalString(Container, DisplayIndex) ?? Name;

        public string Text => ((PsbString)Container[TextIndex]).Value;
    }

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
                slots.Add(new Slot(NewUnit($"s{index}.title", TextKind.Title, null, title.Value, label), v => scene.Set("title", v)));
            }

            foreach (TextSite site in SceneTexts(index, scene, label))
            {
                slots.Add(new Slot(
                    NewUnit(site.Id, TextKind.Dialogue, site.Speaker, site.Text, site.Label),
                    v => site.Container[site.TextIndex] = v));
            }

            if (scene["selects"] is PsbList selects)
            {
                for (int c = 0; c < selects.Items.Count; c++)
                {
                    if (selects.Items[c] is PsbObject select && select["text"] is PsbString choice)
                    {
                        slots.Add(new Slot(NewUnit($"s{index}.c{c}", TextKind.Choice, null, choice.Value, label), v => select.Set("text", v)));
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

            // v1: [name, display_name, text, ...]
            if (items.Count >= 3 && IsOptionalString(items[0]) && IsOptionalString(items[1]) && items[2] is PsbString)
            {
                yield return new TextSite(id, label, items, TextIndex: 2, DisplayIndex: 1, name);
                continue;
            }

            // v2: [name, [[display_name, text, ...], ...]] or [name, x, [[...]]]
            foreach (int index in new[] { 1, 2 })
            {
                if (index < items.Count && items[index] is PsbList dialogues && dialogues.Items.Count > 0
                    && dialogues.Items.All(d => d is PsbList { Items.Count: >= 2 } entry && IsOptionalString(entry.Items[0]) && entry.Items[1] is PsbString))
                {
                    for (int d = 0; d < dialogues.Items.Count; d++)
                    {
                        yield return new TextSite($"{id}.d{d}", label, ((PsbList)dialogues.Items[d]).Items, TextIndex: 1, DisplayIndex: 0, name);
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
