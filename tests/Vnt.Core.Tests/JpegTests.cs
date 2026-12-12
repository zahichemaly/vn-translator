using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Images;
using Vnt.Testing;

namespace Vnt.Core.Tests;

/// <summary>
/// vnt's baseline JPEG reader (<see cref="Jpeg"/>), on files written by the tests' own encoder (<see cref="TestJpeg"/>)
/// with a quantization of 1, so each decodes to within a few steps of the picture it was made from. The decoder was also
/// checked on MinDeaD BlooD's JPEG pictures against Windows' own decoder (dev-docs/games/mindead-blood.md).
/// </summary>
[TestClass]
public sealed class JpegTests
{
    /// <summary>Smooth colours with some edges, of a size that isn't a whole number of blocks.</summary>
    private static RgbaImage Picture(int width = 37, int height = 21)
    {
        var picture = new RgbaImage(width, height);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = (y * width + x) * 4;
                picture.Pixels[at] = (byte)(x * 255 / (width - 1));
                picture.Pixels[at + 1] = (byte)(y * 255 / (height - 1));
                picture.Pixels[at + 2] = (byte)(x > width / 2 ? 200 : 40 + 3 * y);
                picture.Pixels[at + 3] = 255;
            }
        }

        return picture;
    }

    /// <summary>The largest difference of any colour sample between the two, which must be the same size.</summary>
    private static int Largest(RgbaImage expected, RgbaImage actual)
    {
        Assert.AreEqual((expected.Width, expected.Height), (actual.Width, actual.Height));
        int largest = 0;
        for (int i = 0; i < expected.Pixels.Length; i++)
        {
            int difference = i % 4 == 3 ? (actual.Pixels[i] == 255 ? 0 : 255) : Math.Abs(expected.Pixels[i] - actual.Pixels[i]);
            largest = Math.Max(largest, difference);
        }

        return largest;
    }

    [TestMethod]
    public void AColourPicture_DecodesToTheColoursItWasMadeFrom()
    {
        RgbaImage picture = Picture();
        byte[] jpeg = TestJpeg.Write(picture);

        Assert.IsTrue(Jpeg.IsJpeg(jpeg));
        Assert.AreEqual(new ImageInfo("jpeg", 37, 21), ImageInfo.Read(jpeg));
        Assert.IsTrue(Largest(picture, Jpeg.Decode(jpeg)) <= 4, "Within the rounding of the colour conversion and the DCT; every pixel opaque.");
    }

    [TestMethod]
    public void ChromaSampledLess_IsSpreadOverItsPixels()
    {
        // Squares of one colour each, 16 pixels wide, so chroma is the same over every 2×2 pixels.
        var picture = new RgbaImage(40, 24);
        for (int i = 0; i < picture.Pixels.Length; i += 4)
        {
            int x = i / 4 % 40, y = i / 4 / 40;
            int square = x / 16 + y / 16;
            (picture.Pixels[i], picture.Pixels[i + 1], picture.Pixels[i + 2], picture.Pixels[i + 3]) =
                ((byte)(60 + 70 * (square % 3)), (byte)(200 - 50 * square), (byte)(90 + 40 * (square % 2)), 255);
        }

        foreach ((int h, int v) in new[] { (2, 2), (2, 1), (1, 2) })
        {
            RgbaImage decoded = Jpeg.Decode(TestJpeg.Write(picture, new TestJpeg.Options(Horizontal: h, Vertical: v)));
            int largest = 0;
            for (int i = 0; i < picture.Pixels.Length; i++)
            {
                int x = i / 4 % 40, y = i / 4 / 40;
                if (x % 16 is not (0 or 15) && y % 16 is not (0 or 15))
                {
                    largest = Math.Max(largest, Math.Abs(picture.Pixels[i] - decoded.Pixels[i])); // Away from the squares' edges, which ring.
                }
            }

            Assert.IsTrue(largest <= 6, $"{h}×{v} sampling: off by {largest}.");
        }
    }

    [TestMethod]
    public void AGreyPicture_DecodesToItsGreys()
    {
        RgbaImage picture = Picture();
        for (int i = 0; i < picture.Pixels.Length; i += 4)
        {
            picture.Pixels[i + 1] = picture.Pixels[i + 2] = picture.Pixels[i];
        }

        RgbaImage decoded = Jpeg.Decode(TestJpeg.Write(picture, new TestJpeg.Options(Grey: true)));

        Assert.IsTrue(Largest(picture, decoded) <= 2);
        for (int i = 0; i < decoded.Pixels.Length; i += 4)
        {
            Assert.IsTrue(decoded.Pixels[i] == decoded.Pixels[i + 1] && decoded.Pixels[i] == decoded.Pixels[i + 2], "Grey stays grey.");
        }
    }

    [TestMethod]
    public void RestartMarkers_AndAScanPerComponent_DecodeTheSamePicture()
    {
        RgbaImage picture = Picture(53, 35);
        foreach (TestJpeg.Options layout in new TestJpeg.Options[] { new(), new(Horizontal: 2, Vertical: 2) })
        {
            byte[] plain = Jpeg.Decode(TestJpeg.Write(picture, layout)).Pixels;
            foreach (TestJpeg.Options options in new[]
            {
                layout with { RestartInterval = 1 },
                layout with { RestartInterval = 3 },
                layout with { ScanPerComponent = true },
                layout with { ScanPerComponent = true, RestartInterval = 2 },
            })
            {
                CollectionAssert.AreEqual(plain, Jpeg.Decode(TestJpeg.Write(picture, options)).Pixels, options.ToString());
            }
        }
    }

    [TestMethod]
    public void StuffedBytes_InThePictureData_AreRead()
    {
        // Blocks of black and white: each jump between them is coded with a run of 1s, and some bytes of the picture data
        // come out as 0xFF, which the encoder follows with a 0. A byte read wrong would spoil the rest of the picture.
        var picture = new RgbaImage(72, 40);
        for (int i = 0; i < picture.Pixels.Length; i += 4)
        {
            int x = i / 4 % 72, y = i / 4 / 72;
            byte grey = (x / 8 + y / 8 + y / 16) % 2 == 0 ? (byte)0 : (byte)255;
            (picture.Pixels[i], picture.Pixels[i + 1], picture.Pixels[i + 2], picture.Pixels[i + 3]) = (grey, grey, grey, 255);
        }

        byte[] jpeg = TestJpeg.Write(picture, new TestJpeg.Options(Grey: true));

        Assert.IsTrue(jpeg.AsSpan().IndexOf(new byte[] { 0xFF, 0x00 }) > 0, "The test needs a stuffed byte.");
        Assert.IsTrue(Largest(picture, Jpeg.Decode(jpeg)) <= 2);
    }

    [TestMethod]
    public void FilesVntCantRead_AreRefused_WithTheReason()
    {
        byte[] jpeg = TestJpeg.Write(Picture());
        int frame = jpeg.AsSpan().IndexOf(new byte[] { 0xFF, 0xC0 });

        byte[] progressive = (byte[])jpeg.Clone();
        progressive[frame + 1] = 0xC2;
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => Jpeg.Decode(progressive)).Message, "progressive");

        byte[] twelveBit = (byte[])jpeg.Clone();
        twelveBit[frame + 4] = 12;
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => Jpeg.Decode(twelveBit)).Message, "12-bit");

        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => Jpeg.Decode(jpeg.AsSpan(0, frame + 6))).Message, "cut short");
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => Jpeg.Decode(jpeg.AsSpan(0, frame))).Message, "no picture data");
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => Jpeg.Decode(Png.Encode(Picture()))).Message, "isn't a JPEG");
    }
}
