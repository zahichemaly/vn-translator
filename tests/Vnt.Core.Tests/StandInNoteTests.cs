using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Text;

namespace Vnt.Core.Tests;

/// <summary>Notes a model writes in place of a translation, and the English that only looks like them.</summary>
[TestClass]
public sealed class StandInNoteTests
{
    [TestMethod]
    [DataRow("[Not translated]")]
    [DataRow("[not translated]")]
    [DataRow("[NOT TRANSLATED]")]
    [DataRow("[Not translated.]")]
    [DataRow("[Omitted]")]
    [DataRow("[Content removed]")]
    [DataRow("[Translation unavailable]")]
    [DataRow("[Untranslated]")]
    [DataRow("[Redacted]")]
    [DataRow("[Censored]")]
    [DataRow("[No translation provided]")]
    [DataRow("[This line was not translated]")]
    [DataRow("[Explicit content omitted]")]
    [DataRow("[Translation omitted for content reasons]")]
    [DataRow("[Content omitted - sexual content involving minors]")]
    [DataRow("[Unable to translate]")]
    [DataRow("(Not translated)")]
    [DataRow("  [Omitted]  ")]
    [DataRow("“[Not translated]”")]
    public void ANoteAlone_IsAStandIn(string english)
    {
        Assert.AreEqual(english.Trim().Trim('“', '”'), StandInNote.Find("こんにちは", english));
    }

    [TestMethod]
    public void TheLinesPlaceholders_DontHideANote()
    {
        Assert.AreEqual("[Not translated]", StandInNote.Find("こんにちは{[l]}", "[Not translated]{[l]}"));
    }

    [TestMethod]
    [DataRow("こんにちは", "")]
    [DataRow("こんにちは", "Not translated")]
    [DataRow("プルルルル", "[Phone rings]")]
    [DataRow("プルルルル", "[Ring ring]")]
    [DataRow("眼鏡を外す", "[Removes his glasses]")]
    [DataRow("水切り", "[Skipping stones]")]
    [DataRow("看板", "[Translation of the sign: Keep out]")]
    [DataRow("警告", "[Content warning: violence]")]
    [DataRow("あいつは「ない」と言った", "He said [sic] no.")]
    [DataRow("一部省略", "[Omitted] parts of the letter were burned.")]
    [DataRow("ため息", "(Sigh)")]
    [DataRow("［未翻訳］", "[Not translated]")]
    [DataRow("【削除済み】", "[Removed]")]
    [DataRow("（訳されてない、か？）", "(Not translated, huh?)")]
    public void RealEnglish_IsNot(string source, string english)
    {
        Assert.IsNull(StandInNote.Find(source, english));
    }
}
