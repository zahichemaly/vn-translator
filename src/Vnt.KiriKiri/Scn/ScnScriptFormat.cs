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
/// <c>#s3.c0</c> for choices and <c>#s3.title</c>. Speaker names are shown as context; translating them comes later.
/// </summary>
public sealed class ScnScriptFormat : IScriptFormat
{
    public string Id => "scn";

    public bool CanHandle(string path) => path.EndsWith(".ks.scn", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile) =>
        Collect(path, PsbDocument.Load(data).File.Root).Select(slot => slot.Unit).ToList();

    public byte[] Inject(string path, byte[] data, IReadOnlyDictionary<string, string> translations, GameProfile profile)
    {
        PsbDocument document = PsbDocument.Load(data);
        foreach (Slot slot in Collect(path, document.File.Root))
        {
            if (translations.TryGetValue(slot.Unit.Id, out string? translation))
            {
                slot.Set(new PsbString(ScnText.FromTranslation(translation)));
            }
        }

        return document.Save();
    }

    /// <summary>A translatable string in the value tree and how to replace it.</summary>
    private sealed record Slot(TextUnit Unit, Action<PsbValue> Set);

    private static List<Slot> Collect(string path, PsbValue root)
    {
        var slots = new List<Slot>();
        if (root is not PsbObject { } rootObject || rootObject["scenes"] is not PsbList scenes)
        {
            return slots;
        }

        int order = 0;
        TextUnit NewUnit(string id, TextKind kind, string? speaker, string raw, string? label) => new()
        {
            Id = $"{path}#{id}",
            Kind = kind,
            Speaker = speaker,
            Source = ScnText.ToSource(raw),
            Context = new TextContext(++order, label),
        };

        for (int s = 0; s < scenes.Items.Count; s++)
        {
            if (scenes.Items[s] is not PsbObject scene)
            {
                continue;
            }

            string? label = (scene["label"] as PsbString)?.Value;

            if (scene["title"] is PsbString { Value.Length: > 0 } title)
            {
                slots.Add(new Slot(NewUnit($"s{s}.title", TextKind.Title, null, title.Value, label), v => scene.Set("title", v)));
            }

            if (scene["texts"] is PsbList texts)
            {
                for (int t = 0; t < texts.Items.Count; t++)
                {
                    if (texts.Items[t] is PsbList text)
                    {
                        CollectText(text, $"s{s}.t{t}", label, slots, NewUnit);
                    }
                }
            }

            if (scene["selects"] is PsbList selects)
            {
                for (int c = 0; c < selects.Items.Count; c++)
                {
                    if (selects.Items[c] is PsbObject select && select["text"] is PsbString choice)
                    {
                        slots.Add(new Slot(NewUnit($"s{s}.c{c}", TextKind.Choice, null, choice.Value, label), v => select.Set("text", v)));
                    }
                }
            }
        }

        return slots;
    }

    private static void CollectText(
        PsbList text, string id, string? label, List<Slot> slots, Func<string, TextKind, string?, string, string?, TextUnit> newUnit)
    {
        List<PsbValue> items = text.Items;
        string? name = OptionalString(items, 0);

        // v1: [name, display_name, text, ...]
        if (items.Count >= 3 && IsOptionalString(items[0]) && IsOptionalString(items[1]) && items[2] is PsbString message)
        {
            string? speaker = OptionalString(items, 1) ?? name;
            slots.Add(new Slot(newUnit(id, TextKind.Dialogue, speaker, message.Value, label), v => items[2] = v));
            return;
        }

        // v2: [name, [[display_name, text, ...], ...]] or [name, x, [[...]]]
        foreach (int index in new[] { 1, 2 })
        {
            if (index < items.Count && items[index] is PsbList dialogues && dialogues.Items.Count > 0
                && dialogues.Items.All(d => d is PsbList { Items.Count: >= 2 } entry && IsOptionalString(entry.Items[0]) && entry.Items[1] is PsbString))
            {
                for (int d = 0; d < dialogues.Items.Count; d++)
                {
                    List<PsbValue> entry = ((PsbList)dialogues.Items[d]).Items;
                    string? speaker = OptionalString(entry, 0) ?? name;
                    slots.Add(new Slot(
                        newUnit($"{id}.d{d}", TextKind.Dialogue, speaker, ((PsbString)entry[1]).Value, label),
                        v => entry[1] = v));
                }

                return;
            }
        }
    }

    private static bool IsOptionalString(PsbValue value) => value is PsbString or PsbNull;

    private static string? OptionalString(List<PsbValue> items, int index) =>
        index < items.Count && items[index] is PsbString { Value.Length: > 0 } s ? s.Value : null;
}
