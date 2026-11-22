using System.Buffers.Binary;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.KiriKiri.Text;

namespace Vnt.KiriKiri.Tests;

[TestClass]
public sealed class KiriKiriTextTests
{
    private const string Sample = "*start\r\n[cm]ハル「おはよう！」[p]\r\n\t;コメント\r\n";

    [TestMethod]
    public void Decode_ShiftJisWithoutBom()
    {
        DecodedText decoded = KiriKiriText.Decode(KiriKiriText.ShiftJis.GetBytes(Sample));

        Assert.AreEqual(Sample, decoded.Text);
        Assert.AreEqual("Shift-JIS", decoded.Encoding);
    }

    [TestMethod]
    [DataRow("UTF-8")]
    [DataRow("UTF-16")]
    [DataRow("UTF-16 big-endian")]
    public void Decode_FilesWithAByteOrderMark(string encoding)
    {
        byte[] bytes = encoding switch
        {
            "UTF-8" => [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Sample)],
            "UTF-16" => [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(Sample)],
            _ => [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(Sample)],
        };

        DecodedText decoded = KiriKiriText.Decode(bytes);

        Assert.AreEqual(Sample, decoded.Text);
        Assert.AreEqual(encoding, decoded.Encoding);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void Decode_ScrambledFiles(int mode)
    {
        DecodedText decoded = KiriKiriText.Decode(Scramble(Sample, mode));

        Assert.AreEqual(Sample, decoded.Text);
        Assert.AreEqual($"scrambled (mode {mode})", decoded.Encoding);
    }

    [TestMethod]
    public void Decode_UnknownScramblingMode_Fails()
    {
        VntException error = Assert.ThrowsExactly<VntException>(() => KiriKiriText.Decode([0xFE, 0xFE, 0x09, 0xFF, 0xFE, 0x41, 0x00]));

        StringAssert.Contains(error.Message, "unknown scrambling mode (9)");
    }

    [TestMethod]
    public void Decode_BinaryData_Fails()
    {
        // 0x81 starts a two-byte character, but 0x7F can't be its second byte.
        VntException error = Assert.ThrowsExactly<VntException>(() => KiriKiriText.Decode([0x41, 0x81, 0x7F, 0x42]));

        StringAssert.Contains(error.Message, "isn't valid Shift-JIS, UTF-8 or UTF-16");
    }

    [TestMethod]
    public void Encode_WritesUtf16WithBom_AndDecodesBack()
    {
        byte[] encoded = KiriKiriText.Encode(Sample);

        Assert.AreEqual(0xFF, encoded[0]);
        Assert.AreEqual(0xFE, encoded[1]);
        Assert.AreEqual(Sample, KiriKiriText.Decode(encoded).Text);
    }

    /// <summary>The scrambling KiriKiri games use, the inverse of what KiriKiriText.Decode undoes.</summary>
    private static byte[] Scramble(string text, int mode)
    {
        byte[] utf16 = Encoding.Unicode.GetBytes(text);
        byte[] header = [0xFE, 0xFE, (byte)mode, 0xFF, 0xFE];
        switch (mode)
        {
            case 0:
                for (int i = 0; i < utf16.Length; i += 2)
                {
                    if (utf16[i + 1] == 0 && utf16[i] < 0x20)
                    {
                        continue;
                    }

                    utf16[i + 1] ^= (byte)(utf16[i] & 0xFE);
                    utf16[i] ^= 1;
                }

                return [.. header, .. utf16];

            case 1:
                for (int i = 0; i < utf16.Length; i += 2)
                {
                    int c = utf16[i] | (utf16[i + 1] << 8);
                    c = ((c & 0xAAAA) >> 1) | ((c & 0x5555) << 1);
                    utf16[i] = (byte)c;
                    utf16[i + 1] = (byte)(c >> 8);
                }

                return [.. header, .. utf16];

            default:
                byte[] compressed = Xp3TestBuilder.Zlib(utf16);
                byte[] sizes = new byte[16];
                BinaryPrimitives.WriteInt64LittleEndian(sizes, compressed.Length);
                BinaryPrimitives.WriteInt64LittleEndian(sizes.AsSpan(8), utf16.Length);
                return [.. header, .. sizes, .. compressed];
        }
    }
}
