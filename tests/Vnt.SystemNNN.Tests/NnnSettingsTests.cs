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
    public void ToBytes_Unchanged_IsTheFile()
    {
        byte[] file = NnnText.Scramble(Text);

        CollectionAssert.AreEqual(file, NnnSettings.Read(file, scrambled: true).ToBytes());
    }
}
