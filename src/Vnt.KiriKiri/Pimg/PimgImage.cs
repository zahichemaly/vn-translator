using Vnt.Core;
using Vnt.Core.Images;
using Vnt.KiriKiri.Psb;
using Vnt.KiriKiri.Tlg;

namespace Vnt.KiriKiri.Pimg;

/// <summary>
/// A <c>.pimg</c>: the layers of a Photoshop design, saved as a PSB file, which KAGEX builds a screen from as its
/// <c>.func</c> file says (dev-docs/games/tsukikage.md, "Menu pictures"). Its root object holds:
/// <list type="bullet">
/// <item><b><c>width</c>, <c>height</c>:</b> the screen's size.</item>
/// <item><b><c>layers</c>:</b> every layer, with its <c>name</c>, its group (<c>group_layer_id</c>, the
/// <c>layer_id</c> of a layer with <c>layer_type</c> 2), its place (<c>left</c>, <c>top</c>, <c>width</c>,
/// <c>height</c>), <c>opacity</c> and <c>visible</c>. Layers with no picture of their own (text, the areas buttons
/// react in) have <c>layer_id</c> -1, and one with <c>same_image</c> shows another layer's picture.</item>
/// <item><b><c>&lt;layer_id&gt;.tlg</c>:</b> for each layer with a picture, a resource holding it as a TLG5 picture
/// (<see cref="TlgCodec"/>).</item>
/// </list>
/// The <c>.func</c> files name layers by their groups and name, such as <c>title/buttons/main/off</c>, so each
/// picture is offered under that path (see <see cref="Pictures"/>). Writing pictures back keeps every other resource as
/// it was.
/// </summary>
internal sealed class PimgImage : IImageContainer
{
    private const string PictureSuffix = ".tlg";

    /// <summary>Layer names longer than this are cut, so paths stay short enough for Windows.</summary>
    private const int MaxNameLength = 64;

    private static readonly HashSet<string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private readonly byte[] _data;
    private readonly IReadOnlyList<byte[]> _resources;
    private readonly Dictionary<string, Picture> _pictures;

    private PimgImage(byte[] data, IReadOnlyList<byte[]> resources, List<(string Name, Picture Picture)> pictures)
    {
        _data = data;
        _resources = resources;
        _pictures = pictures.ToDictionary(p => p.Name, p => p.Picture, StringComparer.Ordinal);
        Pictures = [.. pictures.Select(p => p.Name)];
    }

    /// <summary>
    /// The layers with a picture, in the order of the file's list of layers: each the names of its groups and its own,
    /// joined by <c>/</c>, like the <c>.func</c> files name them, so <c>title/buttons/main/off</c> is the layer
    /// <c>off</c> in the group <c>main</c> in <c>buttons</c> in <c>title</c>.
    /// <list type="bullet">
    /// <item><b>Characters Windows doesn't allow</b> in a file name become <c>_</c>, and names over 64 characters are
    /// cut.</item>
    /// <item><b>Layers that would have the same path</b> (Windows ignores case) get their <c>layer_id</c> after the name:
    /// <c>下 (19752)</c>.</item>
    /// <item><b>A picture no layer uses</b> is named by its key, the number before <c>.tlg</c>.</item>
    /// </list>
    /// </summary>
    public IReadOnlyList<string> Pictures { get; }

    /// <exception cref="InvalidDataException">It isn't a <c>.pimg</c> vnt can read; the message says why.</exception>
    public static PimgImage Open(byte[] data)
    {
        PsbFile file;
        try
        {
            file = PsbDocument.Load(data).File;
        }
        catch (VntException ex)
        {
            throw new InvalidDataException($"it isn't a PSB file vnt can read ({ex.Message.TrimEnd('.')})", ex);
        }

        if (file.Root is not PsbObject root || root["layers"] is not PsbList list)
        {
            throw new InvalidDataException("it has no list of layers");
        }

        // The layers with a picture: the root's keys like "19757.tlg", each a resource.
        var keys = new Dictionary<string, Picture>(StringComparer.Ordinal);
        foreach ((string key, PsbValue value) in root.Entries)
        {
            if (!key.EndsWith(PictureSuffix, StringComparison.OrdinalIgnoreCase) || value is not PsbResource { IsExtra: false } resource)
            {
                continue;
            }

            if (resource.Index < 0 || resource.Index >= file.Resources.Count)
            {
                throw new InvalidDataException($"the picture {key} points outside the file");
            }

            keys[key[..^PictureSuffix.Length]] = new Picture(key, resource.Index);
        }

        List<PsbObject> layers = [.. list.Items.OfType<PsbObject>()];
        var groups = new Dictionary<long, PsbObject>();
        foreach (PsbObject layer in layers)
        {
            if (Number(layer, "layer_id") is { } id and >= 0)
            {
                groups.TryAdd(id, layer);
            }
        }

        var named = new List<(List<string> Path, string Id, Picture Picture)>();
        foreach (PsbObject layer in layers)
        {
            if (Number(layer, "layer_type") == 2 || Number(layer, "layer_id") is not { } id || id < 0)
            {
                continue;
            }

            string key = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (keys.Remove(key, out Picture? picture))
            {
                named.Add((GroupPath(layer, groups), key, picture));
            }
        }

        foreach ((string key, Picture picture) in keys.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            named.Add(([key], key, picture));
        }

        return new PimgImage(data, file.Resources, Name(named));
    }

    public RgbaImage Decode(string name)
    {
        Picture picture = Find(name);
        try
        {
            return TlgCodec.Decode(_resources[picture.Resource]);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"the picture of layer {name}: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// The file with the new pictures written as TLG5 in place of the old ones, and the size of each layer that shows
    /// one (its own and those with <c>same_image</c>) set to the new picture's. The value tree is otherwise unchanged,
    /// and so are the other pictures. With no pictures, the file as it was.
    /// </summary>
    public byte[] Replace(IReadOnlyDictionary<string, RgbaImage> pictures)
    {
        if (pictures.Count == 0)
        {
            return (byte[])_data.Clone();
        }

        // A fresh copy of the value tree, so replacing doesn't change what this instance read.
        PsbDocument document = PsbDocument.Load(_data);
        PsbFile file = document.File;
        var root = (PsbObject)file.Root;
        List<byte[]> resources = [.. file.Resources];
        Dictionary<int, int> uses = _pictures.Values.GroupBy(p => p.Resource).ToDictionary(g => g.Key, g => g.Count());
        List<PsbObject> layers = [.. ((PsbList)root["layers"]!).Items.OfType<PsbObject>()];
        foreach ((string name, RgbaImage image) in pictures)
        {
            Picture picture = Find(name);
            byte[] encoded = TlgCodec.Encode(image, file.Resources[picture.Resource]);
            if (uses[picture.Resource] > 1)
            {
                // Another key shares this resource and keeps the old picture.
                root.Set(picture.Key, new PsbResource(resources.Count));
                resources.Add(encoded);
            }
            else
            {
                resources[picture.Resource] = encoded;
            }

            long? id = long.TryParse(picture.Key[..^PictureSuffix.Length], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long parsed)
                ? parsed
                : null;
            foreach (PsbObject layer in layers.Where(l => id is not null && (Number(l, "layer_id") == id || Number(l, "same_image") == id)))
            {
                SetNumber(layer, "width", image.Width);
                SetNumber(layer, "height", image.Height);
            }
        }

        byte[] psb = PsbWriter.Write(file.WithResources(resources));
        return document.IsCompressed ? PsbDocument.Compress(psb) : psb;
    }

    private Picture Find(string name) =>
        _pictures.TryGetValue(name, out Picture? picture) ? picture : throw new InvalidDataException($"it has no layer {name}");

    /// <summary>The names of the layer's groups, outermost first, then its own.</summary>
    private static List<string> GroupPath(PsbObject layer, Dictionary<long, PsbObject> groups)
    {
        var path = new List<string> { Text(layer, "name") };
        var seen = new HashSet<long>();
        PsbObject current = layer;
        while (Number(current, "group_layer_id") is { } group && seen.Add(group) && groups.TryGetValue(group, out PsbObject? parent))
        {
            path.Insert(0, Text(parent, "name"));
            current = parent;
        }

        return path;
    }

    /// <summary>
    /// Each picture's name: its path made safe for Windows, with the layer's id after the name where two would be the
    /// same (see <see cref="Pictures"/>).
    /// </summary>
    private static List<(string Name, Picture Picture)> Name(List<(List<string> Path, string Id, Picture Picture)> layers)
    {
        List<(List<string> Parts, string Id, Picture Picture)> safe = [.. layers.Select(l => (l.Path.Select(Safe).ToList(), l.Id, l.Picture))];
        var clashing = safe.GroupBy(l => string.Join('/', l.Parts), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var names = new List<(string, Picture)>(safe.Count);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((List<string> parts, string id, Picture picture) in safe)
        {
            string name = string.Join('/', parts);
            if (clashing.Contains(name))
            {
                name = $"{name} ({id})";
            }

            // Still the same as another, which takes a name made up of unusual characters: number it.
            string unique = name;
            for (int n = 2; !used.Add(unique); n++)
            {
                unique = $"{name} ~{n}";
            }

            names.Add((unique, picture));
        }

        return names;
    }

    /// <summary>A layer or group name as a file or folder name Windows accepts.</summary>
    private static string Safe(string name)
    {
        var builder = new System.Text.StringBuilder(name.Length);
        foreach (char c in name)
        {
            builder.Append(char.IsControl(c) || c is '<' or '>' or ':' or '"' or '|' or '?' or '*' or '/' or '\\' ? '_' : c);
        }

        string safe = builder.ToString().Trim();
        if (safe.Length > MaxNameLength)
        {
            safe = safe[..(char.IsHighSurrogate(safe[MaxNameLength - 1]) ? MaxNameLength - 1 : MaxNameLength)].TrimEnd();
        }

        if (safe.Length == 0 || safe is "." or "..")
        {
            return "_";
        }

        if (safe[^1] == '.')
        {
            safe = safe[..^1] + "_";
        }

        return DeviceNames.Contains(safe.Split('.')[0].TrimEnd()) ? "_" + safe : safe;
    }

    private static long? Number(PsbObject layer, string key) => layer[key] is PsbInt value ? value.Value : null;

    private static string Text(PsbObject layer, string key) => layer[key] is PsbString value ? value.Value : "";

    private static void SetNumber(PsbObject layer, string key, long value)
    {
        if (layer[key] is PsbInt)
        {
            layer.Set(key, new PsbInt(value));
        }
    }

    /// <param name="Key">The root's key for it, such as <c>19757.tlg</c>.</param>
    /// <param name="Resource">The resource holding the TLG picture.</param>
    private sealed record Picture(string Key, int Resource);
}
