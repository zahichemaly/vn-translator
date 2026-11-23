using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Storage;
using Vnt.Testing;
using Vnt.Translation.Context;
using Vnt.Translation.Http;

namespace Vnt.Translation.Tests;

/// <summary>VNDB, with answers in the shape VNDB's API documents (https://api.vndb.org/kana).</summary>
[TestClass]
public sealed class VndbTests
{
    [TestMethod]
    public void Ids_AreAcceptedInTheirUsualForms()
    {
        Assert.AreEqual("v17", VndbClient.NormalizeId("v17"));
        Assert.AreEqual("v17", VndbClient.NormalizeId("17"));
        Assert.AreEqual("v17", VndbClient.NormalizeId("https://vndb.org/v17"));
        Assert.IsNull(VndbClient.NormalizeId("summer"));
    }

    [TestMethod]
    public async Task Search_SendsOnlyTheTitle_AndListsTheEntries()
    {
        FakeHttpHandler handler = VndbFixtures.Handler();

        IReadOnlyList<VndbEntry> entries = await new VndbClient(JsonHttp.Create(handler)).SearchAsync("Summer", CancellationToken.None);

        RecordedRequest request = handler.Requests.Single();
        Assert.AreEqual("https://api.vndb.org/kana/vn", request.Url);
        Assert.AreEqual("""["search","=","Summer"]""", request.Json["filters"]!.ToJsonString());
        Assert.AreEqual(2, entries.Count);
        Assert.AreEqual("v17", entries[0].Id);
        Assert.AreEqual("Summer Days", entries[0].Title);
        Assert.AreEqual("夏の日", entries[0].Original);
        Assert.AreEqual("2002-08-29", entries[0].Released);
        CollectionAssert.AreEqual(new[] { "KID" }, entries[0].Developers.ToArray());
        Assert.IsNull(entries[1].Original);
    }

    [TestMethod]
    public async Task Fetch_ReadsTheGameAndEveryPageOfCharacters()
    {
        FakeHttpHandler handler = VndbFixtures.Handler();

        (VndbGame game, IReadOnlyList<VndbCharacter> characters, _) =
            await new VndbClient(JsonHttp.Create(handler)).FetchAsync("v17", CancellationToken.None);

        Assert.AreEqual(3, handler.Requests.Count, "The game, then two pages of characters.");
        Assert.AreEqual("Summer Days", game.Title);
        Assert.AreEqual(3, characters.Count);
        Assert.AreEqual("primary", characters[0].Role, "The most prominent role of a character listed twice.");
        Assert.AreEqual("f", characters[1].Gender, "The sex stands in when no gender is set.");
        Assert.AreEqual(2, characters[2].Spoiler);
    }

    [TestMethod]
    public async Task VndbErrors_AreExplained()
    {
        var handler = new FakeHttpHandler { Respond = _ => FakeHttpHandler.Json(429, "Throttled") };

        VntException error = await Assert.ThrowsExactlyAsync<VntException>(() =>
            new VndbClient(JsonHttp.Create(handler)).SearchAsync("x", CancellationToken.None));

        StringAssert.Contains(error.Message, "wait a few minutes");
    }

    [TestMethod]
    public void Descriptions_LoseVndbsMarkup_AndLabelSpoilers()
    {
        Assert.AreEqual(
            "A quiet summer.(spoiler: It's a dream.)\n\nRead more",
            GameContextWriter.Clean("A quiet summer.[spoiler]It's a dream.[/spoiler]\n\n[url=https://example.org]Read [b]more[/b][/url]\n\n[From [url=https://getchu.com]Getchu[/url]]"));
        Assert.AreEqual("", GameContextWriter.Clean(null));
    }

    [TestMethod]
    public async Task ContextFiles_DescribeTheStoryAndCharacters()
    {
        (VndbGame game, IReadOnlyList<VndbCharacter> characters, _) =
            await new VndbClient(JsonHttp.Create(VndbFixtures.Handler())).FetchAsync("v17", CancellationToken.None);

        string story = GameContextWriter.Story(game);
        string cast = GameContextWriter.Characters(game, characters);

        StringAssert.StartsWith(story, "# Summer Days\n\n- **Original title:** 夏の日\n");
        StringAssert.Contains(story, "## Synopsis\n\nA quiet summer.(spoiler: It's a dream.)");
        StringAssert.Contains(cast, "## Kudou Natsuki (工藤 夏樹)\n\n- **Role:** protagonist\n- **Gender:** female\n");
        Assert.IsTrue(cast.IndexOf("Kudou Natsuki", StringComparison.Ordinal) < cast.IndexOf("Satou Haruka", StringComparison.Ordinal), "The protagonist first.");
        StringAssert.Contains(cast, "- **Spoiler:** knowing about this character gives away the story");
        StringAssert.Contains(cast, "Cheerful.(spoiler: A ghost.)");
    }

    [TestMethod]
    public async Task Names_AreFilledFromMatchingCharacters_AndNothingIsOverwritten()
    {
        (_, IReadOnlyList<VndbCharacter> characters, _) =
            await new VndbClient(JsonHttp.Create(VndbFixtures.Handler())).FetchAsync("v17", CancellationToken.None);
        NameEntry[] names =
        [
            new("佐藤春香", "", 10), new("夏樹", "", 9), new("工藤", "", 8), new("ハル", "", 7),
            new("春香", "", 6), new("謎の男", "", 5), new("メイド", "Maid", 4),
        ];

        (IReadOnlyList<NameEntry> filled, IReadOnlyList<FilledName> how, IReadOnlyList<string> ambiguous) =
            GameContextWriter.FillNames(names, characters);

        CollectionAssert.AreEqual(
            new[] { "Satou Haruka", "Natsuki", "Kudou", "Haruka", "", "", "Maid" },
            filled.Select(n => n.Translation).ToArray());
        CollectionAssert.AreEqual(new[] { "full name", "given name", "family name", "alias ハル" }, how.Select(h => h.Match).ToArray());
        CollectionAssert.AreEqual(new[] { "春香" }, ambiguous.ToArray(), "Haruka or Shunka: left for the user.");
    }
}
