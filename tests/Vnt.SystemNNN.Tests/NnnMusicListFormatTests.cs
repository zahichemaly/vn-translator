using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Models;

namespace Vnt.SystemNNN.Tests;

/// <summary>The music room's track titles, in <c>nya\listenbgmlist.xtx</c>.</summary>
[TestClass]
public sealed class NnnMusicListFormatTests
{
    private const string Path = "nya/listenbgmlist.xtx";

    private static readonly NnnMusicListFormat Format = new();

    private static readonly GameProfile Profile = new(new JsonObject());

    private static byte[] List() => NnnText.ShiftJis.GetBytes(
        "櫻舞う,yu-ka_s,1,59,@,@,@,@\r\n" +
        "Vampire,00,1,59,@,@,@,@\r\n" +
        "Ｄｅａｍｏｎｓ　Ｎｉｇｈｔ,06,1,59,@,@,@,@\r\n" +
        "\r\n");

    [TestMethod]
    [DataRow("nya/listenbgmlist.xtx", true)]
    [DataRow("NYA/ListenBGMList.xtx", true)]
    [DataRow("nya/configse.xtx", false)]
    [DataRow("init/listenBGM.xtx", false)]
    [DataRow("init2/listenBGM.fxf", false)]
    public void CanHandle_TheMusicRoomsList(string path, bool expected) =>
        Assert.AreEqual(expected, Format.CanHandle(path));

    [TestMethod]
    public void Extract_GivesTheTitlesWithJapanese_ByTrackNumber()
    {
        IReadOnlyList<TextUnit> units = Format.Extract(Path, List(), Profile);

        CollectionAssert.AreEqual(new[] { "nya/listenbgmlist.xtx#1", "nya/listenbgmlist.xtx#3" }, units.Select(u => u.Id).ToArray());
        Assert.AreEqual("櫻舞う", units[0].Source);
        Assert.AreEqual("Ｄｅａｍｏｎｓ　Ｎｉｇｈｔ", units[1].Source, "A full-width space is part of the word.");
        Assert.IsTrue(units.All(u => u.Kind == TextKind.System));
        StringAssert.StartsWith(units[1].Context?.Note, "the title of track 3 in the music room");
    }

    [TestMethod]
    public void Words_AreSplitAsTheEngineReadsThem()
    {
        byte[] data = NnnText.ShiftJis.GetBytes("a,,b c\td\r\n,e\r\n\r\n");

        string[] words = [.. NnnMusicListFormat.Words(data).Select(w => NnnText.Decode(data.AsSpan(w.Start, w.Length)))];

        CollectionAssert.AreEqual(new[] { "a", "", "b", "c", "d", "e" }, words);
    }

    [TestMethod]
    public void ATrackWithAWordTooMany_ShiftsTheTracksAfterIt_AsInTheGame()
    {
        // MinDeaD BlooD's last track has nine words ("bgm34,25,1,59"); the engine reads eight per track all the same.
        byte[] data = NnnText.ShiftJis.GetBytes("曲一,a,25,1,59,@,@,@,@\r\n曲二,b,1,59,@,@,@,@\r\n");

        IReadOnlyList<TextUnit> units = Format.Extract(Path, data, Profile);

        CollectionAssert.AreEqual(new[] { "曲一" }, units.Select(u => u.Source).ToArray(), "The second track starts at the first one's ninth word, '@', so 曲二 isn't read as a title.");
    }

    [TestMethod]
    public void Inject_WritesEachTitleAsOneWord_AndKeepsEveryOtherByte()
    {
        byte[] patched = Format.Inject(Path, List(), new PatchContent(new Dictionary<string, string>
        {
            ["nya/listenbgmlist.xtx#1"] = "Cherry Blossoms Dance",
            ["nya/listenbgmlist.xtx#3"] = "Demons' Night, “live”",
        }, PatchContent.NoNames), Profile);

        Assert.AreEqual(
            "Cherry\u0080Blossoms\u0080Dance,yu-ka_s,1,59,@,@,@,@\r\n" +
            "Vampire,00,1,59,@,@,@,@\r\n" +
            "Demons'\u0080Night\u0080\"live\",06,1,59,@,@,@,@\r\n" +
            "\r\n",
            NnnText.Decode(patched));
    }

    [TestMethod]
    public void Inject_WithoutTranslations_GivesTheFileBack()
    {
        byte[] list = List();

        Assert.AreSame(list, Format.Inject(Path, list, new PatchContent(new Dictionary<string, string>
        {
            ["nya/listenbgmlist.xtx#1"] = "櫻舞う",
        }, PatchContent.NoNames), Profile));
    }

    [TestMethod]
    public void CheckTranslation_AsksForOneWord()
    {
        Assert.AreEqual(0, Format.CheckTranslation("Demons' Night").Count);
        StringAssert.Contains(Format.CheckTranslation("Demons,Night").Single(), "a music room title can't hold commas");
        StringAssert.Contains(Format.CheckTranslation(new string('a', 128)).Single(), "longer than 127");
    }
}
