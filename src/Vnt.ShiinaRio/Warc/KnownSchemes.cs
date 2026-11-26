using System.Text.Json;

namespace Vnt.ShiinaRio.Warc;

/// <summary>
/// What vnt knows about one Shiina Rio game beyond its executable: the extra steps of engine 2.49 and later, and the
/// decode table for entries flagged with <see cref="WarcFormat.DecodeTableFlags"/>.
/// </summary>
/// <param name="Helper">The helper numbers, which identify the game: vnt finds the same ones in its executable.</param>
/// <param name="Executables">The executable names GARbro gives for the game.</param>
internal sealed record KnownScheme(
    string Title, int Version, uint[] Helper, string[] Executables, byte[]? DecodeTable, WarcExtraStep? Extra);

/// <summary>
/// vnt's list of known Shiina Rio games (<c>KnownSchemes.json</c>, embedded). It is imported from GARbro's game
/// database (MIT; see THIRD-PARTY-NOTICES.md) by .claude/skills/new-game-bringup/scripts/garbro_schemes.py, with
/// what vnt's test games taught added. Only what a game's executable doesn't hold is kept.
/// </summary>
internal static class KnownSchemes
{
    private const string ResourceName = "Vnt.ShiinaRio.KnownSchemes.json";

    /// <summary>Engines before 2.36 don't use the helper numbers, so for them only the executable's name tells.</summary>
    private const int FirstVersionWithHelper = 2351;

    private static readonly Lazy<IReadOnlyList<KnownScheme>> Loaded = new(Load);

    public static IReadOnlyList<KnownScheme> All => Loaded.Value;

    /// <summary>
    /// The known game whose helper numbers equal <paramref name="helper"/>, or failing that the one GARbro names for
    /// <paramref name="executable"/>; the one with <paramref name="version"/> when several match. Null when vnt
    /// doesn't know the game, or can't tell which it is.
    /// </summary>
    public static KnownScheme? Find(uint[] helper, string executable, int version)
    {
        if (version >= FirstVersionWithHelper && helper.Any(w => w != 0))
        {
            List<KnownScheme> byHelper = [.. All.Where(s => s.Helper.AsSpan().SequenceEqual(helper))];
            if (byHelper.Count > 0)
            {
                return byHelper.FirstOrDefault(s => s.Version == version) ?? byHelper[0];
            }
        }

        List<KnownScheme> byName = [.. All.Where(s => s.Executables.Contains(executable, StringComparer.OrdinalIgnoreCase))];
        return byName.FirstOrDefault(s => s.Version == version) ?? (byName.Count == 1 ? byName[0] : null);
    }

    private static IReadOnlyList<KnownScheme> Load()
    {
        using Stream stream = typeof(KnownSchemes).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The resource {ResourceName} is missing from the build.");
        using JsonDocument document = JsonDocument.Parse(stream);
        JsonElement root = document.RootElement;
        Dictionary<string, byte[]> tables = root.GetProperty("tables").EnumerateObject()
            .ToDictionary(p => p.Name, p => Convert.FromBase64String(p.Value.GetString()!));

        byte[]? Table(JsonElement element, string name) =>
            element.TryGetProperty(name, out JsonElement id) && id.ValueKind == JsonValueKind.String ? tables[id.GetString()!] : null;

        var schemes = new List<KnownScheme>();
        foreach (JsonElement s in root.GetProperty("schemes").EnumerateArray())
        {
            WarcExtraStep? extra = null;
            if (s.TryGetProperty("extra", out JsonElement e))
            {
                // GARbro calls the seed m_key in UshimitsuCrypt.
                extra = new WarcExtraStep(
                    e.GetProperty("variant").GetString()!,
                    Number(e, "seed", Number(e, "m_key", 0)),
                    Table(e, "table"),
                    (int)Number(e, "encryptedSize", WarcExtraStep.DefaultEncryptedSize),
                    (int)Number(e, "minLength", WarcExtraStep.DefaultMinLength),
                    (int)Number(e, "postDataOffset", WarcExtraStep.DefaultPostOffset));
            }

            schemes.Add(new KnownScheme(
                s.GetProperty("title").GetString()!,
                s.GetProperty("version").GetInt32(),
                [.. s.GetProperty("helper").EnumerateArray().Select(w => w.GetUInt32())],
                [.. s.GetProperty("exe").EnumerateArray().Select(n => n.GetString()!)],
                Table(s, "decodeTable"),
                extra));
        }

        return schemes;
    }

    private static uint Number(JsonElement element, string name, uint fallback) =>
        element.TryGetProperty(name, out JsonElement value) ? value.GetUInt32() : fallback;
}
