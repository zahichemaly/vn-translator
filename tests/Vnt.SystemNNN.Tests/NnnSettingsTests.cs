using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Vnt.SystemNNN.Tests;

[TestClass]
public sealed class NnnSettingsTests
{
    private static readonly byte[] Text = Encoding.ASCII.GetBytes("fontSize 22\r\nspace 1\r\n//comment\r\nnextY 30");

    [TestMethod]
    public void Get_ReadsValuesByKey_CaseIgnored()
    {
        NnnSettings settings = NnnSettings.Read(NnnText.Scramble(Text), scrambled: true);

        Assert.AreEqual(22, settings.GetNumber("fontsize"));
        Assert.AreEqual(1, settings.GetNumber("space"));
        Assert.IsNull(settings.Get("spaceX"));
        Assert.IsNull(settings.Get("font"), "A key is a whole word.");
    }

    [TestMethod]
    public void Set_ChangesOneLine_AndKeepsEveryOtherByte()
    {
        NnnSettings settings = NnnSettings.Read(NnnText.Scramble(Text), scrambled: true);

        settings.Set("space", "-10");

        Assert.AreEqual("fontSize 22\r\nspace -10\r\n//comment\r\nnextY 30", Encoding.ASCII.GetString(NnnText.Scramble(settings.ToBytes())));
    }

    [TestMethod]
    public void Set_AKeyItDoesntHave_AddsALine()
    {
        NnnSettings settings = NnnSettings.Read(Text, scrambled: false);

        settings.Set("codeByte", "1");

        Assert.AreEqual("fontSize 22\r\nspace 1\r\n//comment\r\nnextY 30\r\ncodeByte 1\r\n", Encoding.ASCII.GetString(settings.ToBytes()));
    }

    [TestMethod]
    public void Entries_KeepTheValuesFullWidthSpaces_AndSkipIndents()
    {
        byte[] file = NnnText.ShiftJis.GetBytes(
            "printLines 14\r\nbarMessage \t#赤―\r\n//comment\r\n\twindowMessage1 透明度\r\ncannotMusicName 　　？？？\r\nlast");

        var entries = NnnSettings.Read(file, scrambled: false).Entries().ToList();

        CollectionAssert.AreEqual(
            new[] { ("printLines", "14"), ("barMessage", "#赤―"), ("windowMessage1", "透明度"), ("cannotMusicName", "　　？？？") },
            entries.ToArray());
    }

    [TestMethod]
    public void IndentedLines_AreReadAndSet_KeepingTheIndent()
    {
        NnnSettings settings = NnnSettings.Read(Encoding.ASCII.GetBytes("\tfontSize 22\r\n  space 1\r\n"), scrambled: false);

        settings.Set("space", "-10");

        Assert.AreEqual(22, settings.GetNumber("fontSize"));
        Assert.AreEqual("\tfontSize 22\r\n  space -10\r\n", Encoding.ASCII.GetString(settings.ToBytes()));
    }

    [TestMethod]
    public void SetText_ReplacesEveryLinesValue_AndKeepsTheKeyItsSpacesAndTheLineEnd()
    {
        byte[] file = NnnText.ShiftJis.GetBytes("printLines 14\r\nbarMessage \t#赤―\r\n\tnameWindowMessage 名前\r\n\tnameWindowMessage 名前\r\nnextY 30");
        NnnSettings settings = NnnSettings.Read(file, scrambled: false);

        settings.SetText("barMessage", Encoding.ASCII.GetBytes("#R--"));
        settings.SetText("nameWindowMessage", Encoding.ASCII.GetBytes("Names"));

        Assert.AreEqual(
            "printLines 14\r\nbarMessage \t#R--\r\n\tnameWindowMessage Names\r\n\tnameWindowMessage Names\r\nnextY 30",
            Encoding.ASCII.GetString(settings.ToBytes()));
    }

    [TestMethod]
    public void ToBytes_Unchanged_IsTheFile()
    {
        byte[] file = NnnText.Scramble(Text);

        CollectionAssert.AreEqual(file, NnnSettings.Read(file, scrambled: true).ToBytes());
    }
}
