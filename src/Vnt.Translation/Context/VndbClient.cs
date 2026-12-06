using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Vnt.Core;
using Vnt.Translation.Http;

namespace Vnt.Translation.Context;

/// <summary>A visual novel in VNDB's search results.</summary>
public sealed record VndbEntry(string Id, string Title, string? Original, string? Released, IReadOnlyList<string> Developers);

/// <summary>A visual novel's details.</summary>
public sealed record VndbGame(
    string Id, string Title, string? Original, IReadOnlyList<string> Aliases, string? Released, IReadOnlyList<string> Developers, string? Description);

/// <summary>A character of the visual novel.</summary>
/// <param name="Name">Romanized, in VNDB's order (usually family name first for Japanese names).</param>
/// <param name="Original">The name in Japanese, if VNDB has it.</param>
/// <param name="Gender">The non-spoiler gender: m, f, o (non-binary), a (ambiguous); or the sex when no gender is set.</param>
/// <param name="Role">main (the protagonist), primary, side or appears.</param>
/// <param name="Spoiler">0 when the character isn't a spoiler, 1 or 2 when knowing of them is.</param>
public sealed record VndbCharacter(
    string Id, string Name, string? Original, IReadOnlyList<string> Aliases, string? Description, int? Age, string? Gender, string Role, int Spoiler);

/// <summary>
/// VNDB's public API (<c>https://api.vndb.org/kana</c>), which needs no key for reading. Only a title or an ID is
/// ever sent. A fetch takes 2 or 3 requests, far below the limit of 200 per 5 minutes.
/// </summary>
public sealed partial class VndbClient
{
    public const string Endpoint = "https://api.vndb.org/kana";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http;
    private readonly string _endpoint;

    public VndbClient(HttpClient http, string endpoint = Endpoint)
    {
        _http = http;
        _endpoint = endpoint.TrimEnd('/');
    }

    /// <summary>"v17" for "v17", "17" or "https://vndb.org/v17"; null when it isn't a visual novel ID.</summary>
    public static string? NormalizeId(string text)
    {
        Match match = VnId().Match(text.Trim());
        return match.Success ? "v" + match.Groups[1].Value : null;
    }

    public async Task<IReadOnlyList<VndbEntry>> SearchAsync(string title, CancellationToken cancellationToken)
    {
        JsonObject answer = await QueryAsync("vn", new JsonObject
        {
            ["filters"] = new JsonArray("search", "=", title),
            ["fields"] = "title, alttitle, released, developers.name",
            ["sort"] = "searchrank",
            ["results"] = 10,
        }, cancellationToken);

        return Results(answer)
            .Select(vn => new VndbEntry(
                Text(vn, "id") ?? "", Text(vn, "title") ?? "", Text(vn, "alttitle"), Text(vn, "released"), Developers(vn)))
            .ToList();
    }

    /// <summary>The game and its characters, plus VNDB's answers as they came (for context/vndb.json).</summary>
    public async Task<(VndbGame Game, IReadOnlyList<VndbCharacter> Characters, JsonObject Raw)> FetchAsync(
        string id, CancellationToken cancellationToken)
    {
        JsonObject vnAnswer = await QueryAsync("vn", new JsonObject
        {
            ["filters"] = new JsonArray("id", "=", id),
            ["fields"] = "title, alttitle, aliases, released, description, developers.name",
        }, cancellationToken);
        JsonObject vn = Results(vnAnswer).FirstOrDefault()
            ?? throw new VntException($"VNDB has no visual novel {id}. Find the right ID with 'vnt context search'.");

        VndbGame game = GameFrom(vn, id);

        var rawCharacters = new JsonArray();
        var characters = new List<VndbCharacter>();
        for (int page = 1; page <= 5; page++)
        {
            JsonObject answer = await QueryAsync("character", new JsonObject
            {
                ["filters"] = new JsonArray("vn", "=", new JsonArray("id", "=", id)),
                ["fields"] = "name, original, aliases, description, age, sex, gender, vns.id, vns.role, vns.spoiler",
                ["sort"] = "id",
                ["results"] = 100,
                ["page"] = page,
            }, cancellationToken);

            foreach (JsonObject character in Results(answer))
            {
                rawCharacters.Add(character.DeepClone());
                characters.Add(Character(character, id));
            }

            if (answer["more"]?.GetValue<bool>() != true)
            {
                break;
            }
        }

        var raw = new JsonObject { ["vn"] = vn.DeepClone(), ["characters"] = rawCharacters };
        return (game, characters, raw);
    }

    /// <summary>The game in VNDB's answer, as <see cref="FetchAsync"/> returns it and context/vndb.json keeps it.</summary>
    public static VndbGame GameFrom(JsonObject vn, string id) => new(
        id, Text(vn, "title") ?? id, Text(vn, "alttitle"), Strings(vn["aliases"]), Text(vn, "released"), Developers(vn), Text(vn, "description"));

    private async Task<JsonObject> QueryAsync(string kind, JsonObject query, CancellationToken cancellationToken)
    {
        HttpAnswer answer;
        try
        {
            answer = await JsonHttp.SendAsync(_http, JsonHttp.Post($"{_endpoint}/{kind}", query), Timeout, cancellationToken);
        }
        catch (HttpFailure ex)
        {
            throw new VntException($"VNDB couldn't be reached ({ex.Message}). Check the internet connection and try again.", ex);
        }

        if (!answer.Ok || answer.Json is not JsonObject json)
        {
            string hint = (int)answer.Status == 429 ? " VNDB limits how often it can be asked; wait a few minutes." : "";
            throw new VntException($"VNDB answered with an error ({answer.ErrorMessage}).{hint}");
        }

        return json;
    }

    private static VndbCharacter Character(JsonObject character, string vnId)
    {
        // A character can be listed per release; the most prominent role and the lowest spoiler level count.
        List<JsonObject> appearances = (character["vns"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Where(v => string.Equals(Text(v, "id"), vnId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        string role = appearances.Select(v => Text(v, "role") ?? "appears").MinBy(RoleRank) ?? "appears";
        int spoiler = appearances.Count == 0 ? 0 : appearances.Min(v => v["spoiler"]?.GetValue<int>() ?? 0);

        return new VndbCharacter(
            Text(character, "id") ?? "",
            Text(character, "name") ?? "",
            Text(character, "original"),
            Strings(character["aliases"]),
            Text(character, "description"),
            character["age"]?.GetValue<int>(),
            FirstOf(character["gender"]) ?? FirstOf(character["sex"]),
            role,
            spoiler);
    }

    /// <summary>main, primary, side, appears: lower is more prominent.</summary>
    public static int RoleRank(string role) => role switch
    {
        "main" => 0,
        "primary" => 1,
        "side" => 2,
        _ => 3,
    };

    private static IEnumerable<JsonObject> Results(JsonObject answer) => (answer["results"] as JsonArray ?? []).OfType<JsonObject>();

    private static string? Text(JsonObject item, string name) =>
        item[name] is JsonValue value && value.TryGetValue(out string? text) && text.Length > 0 ? text : null;

    private static List<string> Strings(JsonNode? node) =>
        (node as JsonArray ?? []).Select(n => n is JsonValue v && v.TryGetValue(out string? s) ? s : null).OfType<string>().ToList();

    private static string? FirstOf(JsonNode? node) => node is JsonArray { Count: > 0 } array && array[0] is JsonValue first
        && first.TryGetValue(out string? value) ? value : null;

    private static List<string> Developers(JsonObject vn) =>
        (vn["developers"] as JsonArray ?? []).OfType<JsonObject>().Select(d => Text(d, "name")).OfType<string>().ToList();

    [GeneratedRegex(@"^(?:https?://vndb\.org/)?v?(\d+)/?$", RegexOptions.IgnoreCase)]
    private static partial Regex VnId();
}
