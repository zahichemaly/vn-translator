namespace Vnt.Testing;

/// <summary>
/// VNDB answers in the shape VNDB's API documents (https://api.vndb.org/kana), and a fake handler that gives them.
/// Also compiled into Vnt.Cli.Tests.
/// </summary>
internal static class VndbFixtures
{
    public const string SearchAnswer = """
        {"results": [
          {"id": "v17", "title": "Summer Days", "alttitle": "夏の日", "released": "2002-08-29", "developers": [{"name": "KID"}]},
          {"id": "v2", "title": "Summer Nights", "alttitle": null, "released": "2010", "developers": []}
        ], "more": false}
        """;

    public const string GameAnswer = """
        {"results": [{"id": "v17", "title": "Summer Days", "alttitle": "夏の日", "aliases": ["SD"], "released": "2002-08-29",
          "description": "A quiet summer.[spoiler]It's a dream.[/spoiler]\n\n[url=https://example.org]Read [b]more[/b][/url]\n\n[From [url=https://getchu.com]Getchu[/url]]",
          "developers": [{"name": "KID"}]}], "more": false}
        """;

    public const string CharactersPage1 = """
        {"results": [
          {"id": "c1", "name": "Satou Haruka", "original": "佐藤 春香", "aliases": ["ハル"], "description": "Cheerful.[spoiler]A ghost.[/spoiler]",
           "age": 17, "sex": ["f", "f"], "gender": ["f", "f"], "vns": [{"id": "v17", "role": "side", "spoiler": 0}, {"id": "v17", "role": "primary", "spoiler": 0}]},
          {"id": "c2", "name": "Kudou Natsuki", "original": "工藤 夏樹", "aliases": [], "description": null,
           "age": null, "sex": ["f", "f"], "gender": null, "vns": [{"id": "v17", "role": "main", "spoiler": 0}]}
        ], "more": true}
        """;

    public const string CharactersPage2 = """
        {"results": [
          {"id": "c3", "name": "Suzuki Shunka", "original": "鈴木 春香", "aliases": [], "description": "Haruka's rival.",
           "age": null, "sex": null, "gender": null, "vns": [{"id": "v17", "role": "side", "spoiler": 2}]}
        ], "more": false}
        """;

    /// <summary>Answers VNDB's endpoints with the answers above.</summary>
    public static FakeHttpHandler Handler()
    {
        var handler = new FakeHttpHandler();
        handler.Respond = request =>
        {
            if (request.Url.EndsWith("/character", StringComparison.Ordinal))
            {
                return FakeHttpHandler.Json(200, request.Json["page"]!.GetValue<int>() == 1 ? CharactersPage1 : CharactersPage2);
            }

            bool search = request.Json["filters"]![0]!.GetValue<string>() == "search";
            return FakeHttpHandler.Json(200, search ? SearchAnswer : GameAnswer);
        };
        return handler;
    }
}
