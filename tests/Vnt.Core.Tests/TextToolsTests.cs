using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Text;
using Vnt.Testing;

namespace Vnt.Core.Tests;

[TestClass]
public sealed class TextToolsTests
{
    private static readonly FixedWidthMeasurer Columns = new();

    [TestMethod]
    public void Placeholders_AreFoundAndCompared()
    {
        CollectionAssert.AreEqual(new[] { "{%D500}", "{%r}" }, Placeholders.Find("a{%D500}b{{c}}d{%r}e{"));
        Assert.IsTrue(Placeholders.Match("待って{%D500}{%r}", "{%r}Wait{%D500}"));
        Assert.IsFalse(Placeholders.Match("待って{%D500}", "Wait"));
        Assert.AreEqual("missing {%D500}; unexpected {x}", Placeholders.DescribeDifference("待って{%D500}", "Wait{x}"));
    }

    [TestMethod]
    public void Wrap_BreaksAtSpaces()
    {
        Assert.AreEqual("The quick brown\nfox jumps over\nthe lazy dog.", WordWrapper.Wrap("The quick brown fox jumps over the lazy dog.", 15, Columns));
    }

    [TestMethod]
    public void Wrap_KeepsExistingLineBreaks()
    {
        Assert.AreEqual("Short.\nAnother line\nthat wraps.", WordWrapper.Wrap("Short.\nAnother line that wraps.", 12, Columns));
    }

    [TestMethod]
    public void Wrap_TreatsPlaceholdersAsZeroWidth()
    {
        Assert.AreEqual("Wait!{%D500}{%D500} Don't\ngo.", WordWrapper.Wrap("Wait!{%D500}{%D500} Don't go.", 11, Columns));
        Assert.AreEqual(4, WordWrapper.Measure("ab{x}{{c", Columns), "a, b, { and c: the placeholder is invisible and doubled braces show as one.");
    }

    [TestMethod]
    public void Wrap_NeverBreaksInsideAPlaceholder()
    {
        // Font codes can contain spaces, like {%fＭＳ ゴシック;}; those aren't places to break a line.
        const string text = "And then{%p-1;}{%fＭＳ ゴシック;}--{%p;}{%fuser;}murder came.";

        string wrapped = WordWrapper.Wrap(text, 14, Columns);

        Assert.AreEqual("And\nthen{%p-1;}{%fＭＳ ゴシック;}--{%p;}{%fuser;}murder\ncame.", wrapped);
        CollectionAssert.AreEqual(Placeholders.Find(text).ToList(), Placeholders.Find(wrapped).ToList());
    }

    [TestMethod]
    public void Fitter_ShrinksLinesTooLongForTheWindow_ToTheLargestSizeThatFits()
    {
        // 10 columns, 2 lines: "aaaaa bbbbb" is 11 columns at full size and 9.9 at 90%.
        var fitter = new TextFitter(new WrapSettings { Mode = WrapMode.Fixed, Width = 10, MaxLines = 2, MinScale = 80 }, "");

        Assert.AreEqual(new TextFit("aaaaa\nbbbbb", 2, 100), fitter.Fit("aaaaa bbbbb", canShrink: true), "Fits: unchanged.");
        Assert.AreEqual(new TextFit("aaaaa bbbbb\nccccc", 2, 90), fitter.Fit("aaaaa bbbbb ccccc", canShrink: true));
        Assert.AreEqual(new TextFit("aaaaa\nbbbbb\nccccc", 3, 100), fitter.Fit("aaaaa bbbbb ccccc", canShrink: false), "The format can't shrink.");
        Assert.AreEqual(5, fitter.Fit("aaaaa bbbbb ccccc ddddd eeeee", canShrink: true).Lines, "Too long even at 80%: left at full size.");
    }

    [TestMethod]
    public void Fitter_NeverShrinksBelowTheSafetyLimitOrWhenOff()
    {
        Assert.AreEqual(100, new TextFitter(new WrapSettings { Mode = WrapMode.Fixed, Width = 10 }, "").MinScale, "100 by default: off.");
        Assert.AreEqual(TextFitter.SmallestScale, new TextFitter(new WrapSettings { Mode = WrapMode.Fixed, Width = 10, MinScale = 5 }, "").MinScale);
    }

    [TestMethod]
    public void Wrap_SplitsWordsLongerThanALine()
    {
        Assert.AreEqual("abcde\nfghij\nk end", WordWrapper.Wrap("abcdefghijk end", 5, Columns));
    }

    [TestMethod]
    public void Wrap_CountsLines()
    {
        Assert.AreEqual(3, WordWrapper.CountLines("The quick brown fox jumps over the lazy dog.", 15, Columns));
        Assert.AreEqual(1, WordWrapper.CountLines("", 15, Columns));
    }

    [TestMethod]
    public void FixedWidth_CountsFullWidthCharactersTwice()
    {
        Assert.AreEqual(1, Columns.Width('A'));
        Assert.AreEqual(2, Columns.Width('あ'));
        Assert.AreEqual(2, Columns.Width('Ａ'));
        Assert.AreEqual(1, Columns.Width('ｱ'), "Half-width katakana is narrow.");
    }

    [TestMethod]
    [DataRow(4)]
    [DataRow(12)]
    public void Font_ReadsAdvanceWidthsThroughTheCharacterMap(int cmapFormat)
    {
        // Glyph 1 = 'A' (600 units), glyph 2 = 'i' (250 units), glyph 3 = 'あ' (1000 units); 1000 units per em.
        TrueTypeFont font = TrueTypeFont.Load(TestFont.Build(cmapFormat));

        Assert.AreEqual(1000, font.UnitsPerEm);
        Assert.AreEqual(600, font.AdvanceWidth('A'));
        Assert.AreEqual(250, font.AdvanceWidth('i'));
        Assert.AreEqual(1000, font.AdvanceWidth('あ'));
        Assert.AreEqual(500, font.AdvanceWidth('Z'), "Missing characters use glyph 0.");
        Assert.IsTrue(font.HasGlyph('A'));
        Assert.IsFalse(font.HasGlyph('Z'));

        var measurer = new FontMeasurer(font, fontSize: 20, pitch: -1);
        Assert.AreEqual(11, measurer.Width('A'), 1e-9, "600/1000 × 20 − 1");
        Assert.AreEqual("AAA\nAAA", WordWrapper.Wrap("AAA AAA", 40, measurer));
        Assert.AreEqual("AAA iii", WordWrapper.Wrap("AAA iii", 60, measurer));
    }

    [TestMethod]
    public void Font_RejectsOtherFiles()
    {
        StringAssertions.Mentions(Assert.ThrowsExactly<VntException>(() => TrueTypeFont.Load(new byte[64])).Message, "TrueType");
    }
}
