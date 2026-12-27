using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Storage;
using Vnt.Testing;

namespace Vnt.Core.Tests;

/// <summary>Export merging, import rules and the JSON format of translation files.</summary>
[TestClass]
public sealed class TranslationFileTests
{
    private static TextUnit Unit(int order, string source, string translation = "", TranslationStatus status = TranslationStatus.Untranslated) => new()
    {
        Id = $"ch01.ks#{order:D4}",
        Speaker = order == 1 ? "ハル" : null,
        Source = source,
        Translation = translation,
        Status = status,
        Context = new TextContext(order, "*start", order + 10),
    };

    private static StoreFile Store(params TextUnit[] units) => new() { Script = "ch01.ks", Format = "test", Units = units };

    private static TranslationFile Translation(params TextUnit[] units) => new() { Script = "ch01.ks", Units = units };

    [TestMethod]
    public void Export_WithoutAFile_UsesImportedTranslations()
    {
        (TranslationFile file, int removed) = Exporter.Merge(
            Store(Unit(1, "おはよう", "Morning", TranslationStatus.Reviewed), Unit(2, "またね")), null);

        Assert.AreEqual("Morning", file.Units[0].Translation);
        Assert.AreEqual("", file.Units[1].Translation);
        Assert.AreEqual(0, removed);
        Assert.IsNull(file.Removed);
    }

    [TestMethod]
    public void Export_KeepsTheFilesTranslationOverTheImportedOne()
    {
        (TranslationFile file, _) = Exporter.Merge(
            Store(Unit(1, "おはよう", "Morning", TranslationStatus.Reviewed)),
            Translation(Unit(1, "おはよう", "Good morning!", TranslationStatus.Reviewed)));

        Assert.AreEqual("Good morning!", file.Units[0].Translation);
    }

    [TestMethod]
    public void Export_MovesTranslationsOfChangedLinesToRemoved_Once()
    {
        TranslationFile before = Translation(Unit(1, "おはよう", "Good morning!"), Unit(2, "またね", "See you"));

        (TranslationFile first, int removedFirst) = Exporter.Merge(Store(Unit(1, "おはよう"), Unit(2, "じゃあね")), before);
        (TranslationFile second, int removedSecond) = Exporter.Merge(Store(Unit(1, "おはよう"), Unit(2, "じゃあね")), first);

        Assert.AreEqual(1, removedFirst);
        Assert.AreEqual(0, removedSecond);
        Assert.AreEqual("See you", second.Removed?.Single().Translation);
        Assert.AreEqual("", second.Units[1].Translation);
        Assert.AreEqual("Good morning!", second.Units[0].Translation);
    }

    [TestMethod]
    public void Import_SettlesTheStatus()
    {
        TextUnit blank = Unit(2, "またね");

        Assert.AreEqual(TranslationStatus.Untranslated,
            Importer.Accept(blank, blank with { Translation = "", Status = TranslationStatus.Reviewed }).Status);
        Assert.AreEqual(TranslationStatus.Reviewed,
            Importer.Accept(blank, blank with { Translation = "See you" }).Status, "A human typed it.");
        Assert.AreEqual(TranslationStatus.Machine,
            Importer.Accept(blank, blank with { Translation = "See you", Status = TranslationStatus.Machine }).Status);
        Assert.AreEqual(TranslationStatus.Reviewed,
            Importer.Accept(blank, blank with { Translation = "See you", Status = TranslationStatus.Refused }).Status);

        TextUnit machine = blank with { Translation = "Bye", Status = TranslationStatus.Machine };
        Assert.AreEqual(TranslationStatus.Machine,
            Importer.Accept(machine, machine).Status, "Unchanged AI text stays machine.");
        Assert.AreEqual(TranslationStatus.Reviewed,
            Importer.Accept(machine, machine with { Translation = "See you" }).Status, "A human changed the AI text.");
    }

    [TestMethod]
    public void Import_TakesTheReviewedText_AndKeepsTheTranslationsStatus()
    {
        TextUnit machine = Unit(2, "またね", "Bye", TranslationStatus.Machine);

        TextUnit reviewed = Importer.Accept(machine, machine with { Reviewed = "See you!" });

        Assert.AreEqual("Bye", reviewed.Translation, "The model's line is kept, to compare.");
        Assert.AreEqual("See you!", reviewed.Reviewed);
        Assert.AreEqual(TranslationStatus.Machine, reviewed.Status, "The status is the translation's.");
        Assert.AreEqual(TranslationStatus.Reviewed, reviewed.EffectiveStatus, "A line with reviewed text counts as reviewed.");
        Assert.AreEqual("See you!", reviewed.FinalText, "The game shows the reviewed text.");

        TextUnit cleared = Importer.Accept(reviewed, machine);
        Assert.AreEqual("", cleared.Reviewed, "Emptying it in the file clears it.");
        Assert.AreEqual(TranslationStatus.Machine, cleared.EffectiveStatus, "The model's line is shown again, still machine.");
        Assert.AreEqual("Bye", cleared.FinalText);

        TextUnit blank = Unit(2, "またね");
        TextUnit onlyReviewed = Importer.Accept(blank, blank with { Reviewed = "See you!" });
        Assert.IsTrue(onlyReviewed.IsTranslated, "Reviewed text alone is English for the game.");
        Assert.AreEqual(TranslationStatus.Untranslated, onlyReviewed.Status);
        Assert.AreEqual(TranslationStatus.Reviewed, onlyReviewed.EffectiveStatus);
    }

    [TestMethod]
    public void Import_ChecksThePlaceholdersOfTheEnglishTheGameShows()
    {
        StoreFile store = Store(Unit(1, "待って{%D500}行かないで"));

        (StoreFile broken, IReadOnlyList<string> warnings) = Importer.Apply(
            store, Translation(Unit(1, "待って{%D500}行かないで", "Wait{%D500} don't go") with { Reviewed = "Wait, don't go" }));
        (StoreFile fixedByReview, IReadOnlyList<string> none) = Importer.Apply(
            store, Translation(Unit(1, "待って{%D500}行かないで", "Wait, don't go") with { Reviewed = "Wait...{%D500} don't go!" }));

        Assert.AreSame(store, broken);
        StringAssertions.Mentions(warnings.Single(), "its reviewed text's placeholders don't match the Japanese (missing {%D500})");
        Assert.AreEqual(0, none.Count, "The translation's placeholders don't matter once reviewed text replaces it.");
        Assert.AreEqual("Wait...{%D500} don't go!", fixedByReview.Units[0].FinalText);
    }

    [TestMethod]
    public void ExportAndUnpack_KeepTheReviewedText()
    {
        TextUnit reviewed = Unit(1, "おはよう", "Morning", TranslationStatus.Machine) with { Reviewed = "Good morning!" };

        (TranslationFile exported, _) = Exporter.Merge(Store(Unit(1, "おはよう", "Morning", TranslationStatus.Machine)), Translation(reviewed));
        (TranslationFile moved, int removed) = Exporter.Merge(Store(Unit(1, "おはよう!!")), Translation(Unit(1, "おはよう") with { Reviewed = "Good morning!" }));
        (IReadOnlyList<TextUnit> unpacked, int kept) = Unpacker.CarryOverTranslations([Unit(1, "おはよう")], Store(reviewed));

        Assert.AreEqual(reviewed, exported.Units[0]);
        Assert.AreEqual(1, removed, "A line with only reviewed text is kept in the removed list too.");
        Assert.AreEqual("Good morning!", moved.Removed?.Single().Reviewed);
        Assert.AreEqual(1, kept);
        Assert.AreEqual(reviewed, unpacked[0]);
    }

    [TestMethod]
    public async Task TranslationFiles_WithoutReviewed_ReadAsEmpty_AndNewOnesHaveIt()
    {
        using var temp = new TempDirectory();
        string old = temp.WriteFile("old.json", """
            { "formatVersion": 1, "script": "ch01.ks", "units": [
              { "id": "ch01.ks#0001", "kind": "dialogue", "source": "おはよう", "translation": "Morning", "status": "machine",
                "context": { "order": 1 } } ] }
            """);

        TranslationFile file = await JsonFiles.ReadAsync(old, VntJson.Context.TranslationFile, CancellationToken.None);
        TextUnit unit = file.Units[0];
        Assert.AreEqual("", unit.Reviewed);
        Assert.AreEqual("Morning", unit.FinalText);
        Assert.AreEqual(TranslationStatus.Machine, unit.EffectiveStatus);

        string path = temp.Combine("new.json");
        await JsonFiles.WriteAsync(path, file, VntJson.Context.TranslationFile, CancellationToken.None);
        string json = File.ReadAllText(path);
        StringAssertions.Mentions(json, "\"translation\": \"Morning\",\n      \"reviewed\": \"\",\n      \"status\": \"machine\"");
        Assert.IsFalse(json.Contains("finalText", StringComparison.Ordinal));
        Assert.IsFalse(json.Contains("effectiveStatus", StringComparison.Ordinal));
        Assert.IsFalse(json.Contains("hasReviewed", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task TheError_IsWrittenOnlyWhenThereIsOne_AndFilesWithoutItLoad()
    {
        using var temp = new TempDirectory();
        string old = temp.WriteFile("old.json", """
            { "formatVersion": 1, "script": "ch01.ks", "units": [
              { "id": "ch01.ks#0001", "kind": "dialogue", "source": "おはよう", "translation": "", "status": "refused",
                "context": { "order": 1 } },
              { "id": "ch01.ks#0002", "kind": "dialogue", "source": "またね", "translation": "", "status": "failed", "error": "",
                "context": { "order": 2 } } ] }
            """);

        TranslationFile file = await JsonFiles.ReadAsync(old, VntJson.Context.TranslationFile, CancellationToken.None);
        Assert.IsNull(file.Units[0].Error, "Files from before the field have none.");
        Assert.IsFalse(file.Units[0].HasError);
        Assert.IsNull(file.Units[1].Error, "An empty one is none.");

        TextUnit refused = Unit(1, "おはよう", status: TranslationStatus.Refused) with { Error = "The model refused (policy)." };
        string path = temp.Combine("new.json");
        await JsonFiles.WriteAsync(path, Translation(refused, Unit(2, "またね")), VntJson.Context.TranslationFile, CancellationToken.None);
        string json = File.ReadAllText(path);

        StringAssertions.Mentions(json, "\"status\": \"refused\",\n      \"error\": \"The model refused (policy).\",\n      \"context\"");
        Assert.AreEqual(1, json.Split("\"error\"").Length - 1, "A line without one has no field.");
        TranslationFile back = await JsonFiles.ReadAsync(path, VntJson.Context.TranslationFile, CancellationToken.None);
        Assert.AreEqual(refused, back.Units[0]);
        Assert.IsNull(back.Units[1].Error);
    }

    [TestMethod]
    public void Export_KeepsTheError()
    {
        TextUnit failed = Unit(2, "またね", status: TranslationStatus.Failed) with { Error = "Failed the checks after retries: it was empty." };

        (TranslationFile file, _) = Exporter.Merge(Store(Unit(1, "おはよう"), Unit(2, "またね")), Translation(Unit(1, "おはよう"), failed));

        Assert.AreEqual(failed, file.Units[1]);
    }

    [TestMethod]
    public void Import_ClearsTheErrorOfLinesAPersonWroteOrReviewed_Only()
    {
        const string Refused = "The model refused (policy).";
        StoreFile store = Store(Unit(1, "おはよう"), Unit(2, "またね"), Unit(3, "行こう", "Let's go.", TranslationStatus.Machine), Unit(4, "うん"));
        TranslationFile file = Translation(
            Unit(1, "おはよう", "Good morning!", TranslationStatus.Refused) with { Error = Refused },
            Unit(2, "またね", "", TranslationStatus.Failed) with { Error = "Failed the checks after retries: it was empty." },
            Unit(3, "行こう", "Let's go.", TranslationStatus.Machine) with { Error = "The request failed: Anthropic: Overloaded." },
            Unit(4, "うん", "", TranslationStatus.Refused) with { Reviewed = "Yeah.", Error = Refused });

        (StoreFile updated, _) = Importer.Apply(store, file);
        TranslationFile? cleared = Importer.ClearErrors(file, updated);

        Assert.IsNotNull(cleared);
        Assert.IsNull(cleared.Units[0].Error, "A person wrote the English.");
        Assert.IsNotNull(cleared.Units[1].Error, "Still without English.");
        Assert.IsNotNull(cleared.Units[2].Error, "Still the model's English, which a later run may redo.");
        Assert.IsNull(cleared.Units[3].Error, "A person reviewed it.");
        Assert.IsTrue(updated.Units.All(u => u.Error is null), "The store has no errors.");
        Assert.IsNull(Importer.ClearErrors(cleared, updated), "Nothing more to clear: the file isn't written again.");
    }

    [TestMethod]
    public void Import_SkipsLinesWhoseJapaneseChangedAndWarnsAboutOddLines()
    {
        StoreFile store = Store(Unit(1, "おはよう"), Unit(2, "またね"));
        TranslationFile file = Translation(
            Unit(1, "おはよう!!", "Good morning!"),
            Unit(2, "またね", "See you"),
            Unit(2, "またね", "Duplicate"),
            Unit(9, "知らない", "Unknown"));

        (StoreFile updated, IReadOnlyList<string> warnings) = Importer.Apply(store, file);

        Assert.AreEqual("", updated.Units[0].Translation);
        Assert.AreEqual("See you", updated.Units[1].Translation);
        Assert.AreEqual(3, warnings.Count, string.Join("\n", warnings));
    }

    [TestMethod]
    public void Import_RefusesTranslationsWithBrokenPlaceholders()
    {
        StoreFile store = Store(Unit(1, "待って{%D500}行かないで"));

        (StoreFile updated, IReadOnlyList<string> warnings) = Importer.Apply(store, Translation(Unit(1, "待って{%D500}行かないで", "Wait, don't go")));

        Assert.AreSame(store, updated);
        StringAssertions.Mentions(warnings.Single(), "placeholders don't match the Japanese (missing {%D500})");
    }

    [TestMethod]
    public void Import_WithNothingNew_ReturnsTheSameStore()
    {
        StoreFile store = Store(Unit(1, "おはよう", "Good morning!", TranslationStatus.Reviewed));

        (StoreFile updated, IReadOnlyList<string> warnings) = Importer.Apply(store, Translation(store.Units[0]));

        Assert.AreSame(store, updated);
        Assert.AreEqual(0, warnings.Count);
    }

    [TestMethod]
    public void Unpack_CarriesOverTranslationsOfUnchangedLinesOnly()
    {
        StoreFile previous = Store(Unit(1, "おはよう", "Good morning!", TranslationStatus.Reviewed), Unit(2, "またね", "See you"));

        (IReadOnlyList<TextUnit> units, int kept) = Unpacker.CarryOverTranslations([Unit(1, "おはよう"), Unit(2, "じゃあね")], previous);

        Assert.AreEqual(1, kept);
        Assert.AreEqual("Good morning!", units[0].Translation);
        Assert.AreEqual(TranslationStatus.Reviewed, units[0].Status);
        Assert.AreEqual("", units[1].Translation);
    }

    [TestMethod]
    public async Task TranslationFiles_AreReadableJson()
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("ch01.ks.json");
        TextUnit machine = Unit(1, "おはよう", "Good morning!", TranslationStatus.Machine) with
        {
            Origin = new TranslationOrigin("anthropic", "claude-opus-5-5", new DateTimeOffset(2026, 11, 22, 0, 0, 0, TimeSpan.Zero)),
        };

        await JsonFiles.WriteAsync(path, Translation(machine, Unit(2, "またね")), VntJson.Context.TranslationFile, CancellationToken.None);
        string json = File.ReadAllText(path);

        StringAssertions.Mentions(json, "\"source\": \"おはよう\"");
        StringAssertions.Mentions(json, "\"speaker\": \"ハル\"");
        StringAssertions.Mentions(json, "\"status\": \"machine\"");
        StringAssertions.Mentions(json, "\"kind\": \"dialogue\"");
        StringAssertions.Mentions(json, "\"formatVersion\": 1");
        Assert.IsFalse(json.Contains("isTranslated", StringComparison.Ordinal));
        Assert.IsFalse(json.Contains("\"removed\"", StringComparison.Ordinal), "Empty lists are left out.");
        Assert.IsFalse(json.Contains('\r', StringComparison.Ordinal));

        TranslationFile back = await JsonFiles.ReadAsync(path, VntJson.Context.TranslationFile, CancellationToken.None);
        Assert.AreEqual(machine, back.Units[0]);
        Assert.IsNull(back.Units[1].Speaker);
    }

    [TestMethod]
    public async Task FilesFromANewerVersion_AreRefused()
    {
        using var temp = new TempDirectory();
        string path = temp.WriteFile("future.json", "{ \"formatVersion\": 99, \"script\": \"a.ks\", \"units\": [] }");

        VntException error = await Assert.ThrowsExactlyAsync<VntException>(
            () => JsonFiles.ReadAsync(path, VntJson.Context.TranslationFile, CancellationToken.None));

        StringAssertions.Mentions(error.Message, "newer version of vnt");
    }

    [TestMethod]
    public async Task BrokenJson_NamesTheFile()
    {
        using var temp = new TempDirectory();
        string path = temp.WriteFile("broken.json", "{ \"script\": \"a.ks\", \"units\": [ { \"id\": 1 } ] }");

        VntException error = await Assert.ThrowsExactlyAsync<VntException>(
            () => JsonFiles.ReadAsync(path, VntJson.Context.TranslationFile, CancellationToken.None));

        StringAssertions.Mentions(error.Message, path);
        Assert.IsInstanceOfType<JsonException>(error.InnerException);
    }
}
