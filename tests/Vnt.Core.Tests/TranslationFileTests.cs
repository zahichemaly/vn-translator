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
