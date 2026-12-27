using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Models;

namespace Vnt.SystemNNN.Tests;

/// <summary>The text the engine draws from its settings files, such as the backlog's heading.</summary>
[TestClass]
public sealed class NnnSettingsTextFormatTests
{
    private const string Path = "init2/backlog.fxf";

    private static readonly NnnSettingsTextFormat Format = new();

    private static readonly GameProfile Profile = new(new JsonObject());

    private static byte[] Backlog() => NnnText.Scramble(NnnText.ShiftJis.GetBytes(
        "printLines 14\r\n" +
        "barMessage \t#赤―――\r\n" +
        "firstMessageNumber 1\r\n" +
        "firstMessage1 \t#朱　　・・・世界は、血と欲に満ちている・・・\r\n" +
        "upArrowMessage up\r\n" +
        "@コメント@ @\r\n"));

    private static string Text(byte[] file) => NnnText.Decode(NnnText.Scramble(file));

    [TestMethod]
    [DataRow("init2/backlog.fxf", true)]
    [DataRow("init/backlog.xtx", true)]
    [DataRow("spt/project.xtx", false)]
    [DataRow("nya/configse.xtx", false)]
    [DataRow("spt/a01.spt", false)]
    public void CanHandle_TheSettingsFiles(string path, bool expected) =>
        Assert.AreEqual(expected, Format.CanHandle(path));

    [TestMethod]
    public void Extract_GivesTheJapaneseOfTheKeysTheGameDraws()
    {
        IReadOnlyList<TextUnit> units = Format.Extract(Path, Backlog(), Profile);

        CollectionAssert.AreEqual(
            new[] { "init2/backlog.fxf#barMessage", "init2/backlog.fxf#firstMessage1" }, units.Select(u => u.Id).ToArray());
        Assert.AreEqual("{#赤}―――", units[0].Source);
        Assert.AreEqual("{#朱}　　・・・世界は、血と欲に満ちている・・・", units[1].Source, "Full-width spaces stay.");
        Assert.IsTrue(units.All(u => u.Kind == TextKind.System && u.Context?.Note is not null));
    }

    [TestMethod]
    public void Inject_WritesSingleByteText_AndKeepsTheOtherLines()
    {
        byte[] patched = Format.Inject(Path, Backlog(), new PatchContent(new Dictionary<string, string>
        {
            ["init2/backlog.fxf#barMessage"] = "{#赤}------",
            ["init2/backlog.fxf#firstMessage1"] = "{#朱}...A_world_of_blood_and_lust...",
        }, PatchContent.NoNames), Profile);

        Assert.AreEqual(
            "printLines 14\r\n" +
            "barMessage \t#R------\r\n" +
            "firstMessageNumber 1\r\n" +
            "firstMessage1 \t#O...A_world_of_blood_and_lust...\r\n" +
            "upArrowMessage up\r\n" +
            "@コメント@ @\r\n",
            Text(patched));
    }

    [TestMethod]
    public void Inject_InTheGamesOwnMode_KeepsTheKanjiCodes()
    {
        var fullWidth = new GameProfile(new JsonObject { ["codeByte"] = 2 });

        byte[] patched = Format.Inject(Path, Backlog(), new PatchContent(new Dictionary<string, string>
        {
            ["init2/backlog.fxf#barMessage"] = "{#赤}------",
        }, PatchContent.NoNames), fullWidth);

        StringAssert.Contains(Text(patched), "barMessage \t#赤------\r\n");
    }

    [TestMethod]
    public void Inject_WithoutTranslations_IsTheFile()
    {
        byte[] file = Backlog();

        CollectionAssert.AreEqual(file, Format.Inject(Path, file, new PatchContent(new Dictionary<string, string>(), PatchContent.NoNames), Profile));
    }

    [TestMethod]
    public void Inject_KeepsTheValueOneWord_WhatEverTheTranslation()
    {
        byte[] patched = Format.Inject(Path, Backlog(), new PatchContent(new Dictionary<string, string>
        {
            ["init2/backlog.fxf#firstMessage1"] = "A world, of blood\nand lust " + new string('!', 200),
        }, PatchContent.NoNames), Profile);

        string line = Text(patched).Split("\r\n").Single(l => l.StartsWith("firstMessage1", StringComparison.Ordinal));
        Assert.AreEqual("firstMessage1 \tA\u0080world\u0080of\u0080blood\u0080and\u0080lust\u0080" + new string('!', 101), line);
        Assert.AreEqual(NnnSettingsTextFormat.MaxBytes, line.Length - "firstMessage1 \t".Length);
    }

    [TestMethod]
    public void OneWord_NeverCutsAShiftJisCharacter()
    {
        byte[] value = NnnText.ShiftJis.GetBytes("a" + new string('あ', 70));

        byte[] word = NnnSettingsTextFormat.OneWord(value, singleByte: true);

        Assert.AreEqual(127, word.Length, "a and 63 two-byte characters.");
        Assert.AreEqual("a" + new string('あ', 63), NnnText.Decode(word));
    }

    [TestMethod]
    public void CheckTranslation_AllowsOneWordOfPlainAscii()
    {
        Assert.AreEqual(0, Format.CheckTranslation("{#赤}------").Count);
        Assert.AreEqual(0, Format.CheckTranslation("{#心}Choice").Count);
        Assert.AreEqual(1, Format.CheckTranslation("{#赤}―――").Count);
        Assert.AreEqual(0, Format.CheckTranslation("Two words").Count);
        Assert.AreEqual(1, Format.CheckTranslation("One,two").Count);
        Assert.AreEqual(1, Format.CheckTranslation(new string('x', 128)).Count);
        Assert.IsTrue(Format.TranslationRules.Any(r => r.Contains("without commas", StringComparison.Ordinal)));
    }
}
