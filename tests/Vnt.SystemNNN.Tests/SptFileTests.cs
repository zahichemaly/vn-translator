using System.Buffers.Binary;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.SystemNNN.Spt;

namespace Vnt.SystemNNN.Tests;

[TestClass]
public sealed class SptFileTests
{
    private static SptBuilder Sample() => new()
    {
        Texts = { "しずる\r\n「おはよう」\r\n", "朝だ。\r\n" },
        Symbols = { "label1", "%#黄見ますか？", "見る", "見ない", "var_a" },
        Choice = (1, [2, 3]),
    };

    [TestMethod]
    public void Read_FindsTheStringsAndTheCommandsThatShowThem()
    {
        SptFile script = SptFile.Read(Sample().Build());

        Assert.AreEqual(0x20, script.HeaderSize);
        CollectionAssert.AreEqual(new[] { "しずる\r\n「おはよう」\r\n", "朝だ。\r\n" }, script.Texts.Select(t => NnnText.Decode(t)).ToArray());
        Assert.AreEqual("%#黄見ますか？", NnnText.Decode(script.Symbols[1]));
        SptChoice choice = script.Commands.OfType<SptChoice>().Single();
        Assert.AreEqual(1, choice.Prompt);
        CollectionAssert.AreEqual(new[] { 2, 3 }, choice.Options.ToArray());
        CollectionAssert.AreEqual(new[] { 0, 1 }, script.Commands.OfType<SptMessage>().Select(m => m.Text).ToArray());
    }

    [TestMethod]
    public void Read_AChoiceWithoutAQuestion()
    {
        SptBuilder builder = Sample();
        builder.Choice = (null, [2, 3]);

        SptChoice choice = SptFile.Read(builder.Build()).Commands.OfType<SptChoice>().Single();

        Assert.IsNull(choice.Prompt);
        CollectionAssert.AreEqual(new[] { 2, 3 }, choice.Options.ToArray());
    }

    [TestMethod]
    public void Build_WithNothingChanged_IsTheOriginal()
    {
        byte[] file = Sample().Build();
        SptFile script = SptFile.Read(file);

        CollectionAssert.AreEqual(file, script.Build(script.Texts, script.Symbols));
    }

    /// <summary>
    /// Longer strings move everything after the symbols: the header's addresses past them follow, the code is the same
    /// word for word, and unchanged strings keep their padding.
    /// </summary>
    [TestMethod]
    public void Build_WithLongerStrings_MovesWhatFollowsAndKeepsTheRest()
    {
        byte[] file = Sample().Build();
        SptFile script = SptFile.Read(file);
        List<byte[]> texts = [.. script.Texts];
        List<byte[]> symbols = [.. script.Symbols];
        texts[1] = NnnText.ShiftJis.GetBytes("It was morning, a long and quiet one.\r\n");
        symbols[2] = NnnText.ShiftJis.GetBytes("Watch it");

        byte[] built = script.Build(texts, symbols);
        SptFile reread = SptFile.Read(built);

        CollectionAssert.AreEqual(texts.Select(t => NnnText.Decode(t)).ToArray(), reread.Texts.Select(t => NnnText.Decode(t)).ToArray());
        CollectionAssert.AreEqual(symbols.Select(t => NnnText.Decode(t)).ToArray(), reread.Symbols.Select(t => NnnText.Decode(t)).ToArray());
        CollectionAssert.AreEqual(SptBuilder.Describe(script), SptBuilder.Describe(reread));

        byte[] before = NnnText.Scramble(file);
        byte[] after = NnnText.Scramble(built);
        int delta = (after.Length - before.Length) / 4;
        Assert.IsTrue(delta > 0);
        Assert.AreEqual(Word(before, 0x40 / 4) + delta, Word(after, 0x40 / 4), "The header's address of the choice moves.");
        Assert.AreEqual((uint)(after.Length / 4), Word(after, 0x5C / 4), "The header's file end moves.");
        Assert.AreEqual(Word(before, 5), Word(after, 5), "The text table stays where it was.");
        CollectionAssert.AreEqual(
            before[((int)Word(before, 0x40 / 4) * 4)..], after[((int)Word(after, 0x40 / 4) * 4)..], "The code after the strings is the same.");
        CollectionAssert.AreEqual(
            before[0x80..(((int)Word(before, 5) - 4) * 4)], after[0x80..(((int)Word(after, 5) - 4) * 4)], "So is the code before them.");

        // The first text didn't change, so its garbage padding is still there.
        int first = (int)Word(after, (int)Word(after, 5)) * 4;
        int length = NnnText.ShiftJis.GetByteCount("しずる\r\n「おはよう」\r\n");
        Assert.AreEqual(0, after[first + length]);
        Assert.AreEqual(0xCC, after[first + length + 1]);
    }

    [TestMethod]
    public void Build_RefusesADifferentNumberOfStrings()
    {
        SptFile script = SptFile.Read(Sample().Build());

        Assert.ThrowsExactly<ArgumentException>(() => script.Build([.. script.Texts.Skip(1)], script.Symbols));
    }

    [TestMethod]
    public void Read_RejectsABrokenChainOfRecords()
    {
        byte[] data = NnnText.Scramble(Sample().Build());
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0x20 * 4), 0x7FFFFFFF);

        InvalidDataException error = Assert.ThrowsExactly<InvalidDataException>(() => SptFile.Read(NnnText.Scramble(data)));
        StringAssert.Contains(error.Message, "chain of records");
    }

    private static uint Word(byte[] data, int index) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(index * 4));
}
