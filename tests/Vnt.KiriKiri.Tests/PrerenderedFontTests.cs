using System.Buffers.Binary;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.KiriKiri.Text;

namespace Vnt.KiriKiri.Tests;

[TestClass]
public sealed class PrerenderedFontTests
{
    /// <summary>A .tft with the given characters and pixel advances (no bitmaps; word wrap doesn't need them).</summary>
    private static byte[] Build(params (char Character, short Advance)[] glyphs)
    {
        byte[] signature = Encoding.ASCII.GetBytes("TVP pre-rendered font\x1A");
        int header = signature.Length + 2 + 12;
        int charactersAt = header;
        int recordsAt = charactersAt + (glyphs.Length * 2);
        byte[] data = new byte[recordsAt + (glyphs.Length * 20)];
        signature.CopyTo(data, 0);
        data[signature.Length] = 1;
        data[signature.Length + 1] = 2;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(signature.Length + 2), (uint)glyphs.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(signature.Length + 6), (uint)charactersAt);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(signature.Length + 10), (uint)recordsAt);
        for (int i = 0; i < glyphs.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(charactersAt + (i * 2)), glyphs[i].Character);
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(recordsAt + (i * 20) + 12), glyphs[i].Advance);
        }

        return data;
    }

    [TestMethod]
    public void Advances_AreReadInPixels()
    {
        PrerenderedFont font = PrerenderedFont.Load(Build(('?', 12), ('0', 19), ('i', 6), ('あ', 24)));

        Assert.AreEqual(4, font.GlyphCount);
        Assert.AreEqual(19, font.AdvancePixels('0', 24));
        Assert.AreEqual(19, font.AdvancePixels('0', 40), "The size is fixed when the font is rendered.");
        Assert.AreEqual(6, font.AdvancePixels('i', 24));
        Assert.AreEqual(12, font.AdvancePixels('Z', 24), "Missing characters use '?'.");
        Assert.IsTrue(font.HasGlyph('あ'));
    }

    [TestMethod]
    public void Engine_LoadsTftFontsAndLeavesOthersToTrueType()
    {
        var engine = new KiriKiriEngine();

        Assert.IsInstanceOfType<PrerenderedFont>(engine.LoadFont("font8_24.tft", Build(('0', 19))));
        Assert.IsNull(engine.LoadFont("font.ttf", new byte[64]));
    }

    [TestMethod]
    public void DamagedFonts_AreRefused()
    {
        byte[] data = Build(('0', 19));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(24), 1000);

        StringAssert.Contains(Assert.ThrowsExactly<VntException>(() => PrerenderedFont.Load(data)).Message, "damaged");
    }
}
