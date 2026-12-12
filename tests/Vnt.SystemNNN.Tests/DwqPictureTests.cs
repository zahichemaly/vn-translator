using System.Buffers.Binary;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Images;
using Vnt.SystemNNN.Gpk;
using Vnt.Testing;

namespace Vnt.SystemNNN.Tests;

/// <summary>
/// The pictures SystemNNN stores as plain BMPs or with a mask (<see cref="DwqPicture"/>), built by
/// <see cref="GpkBuilder"/> as the engine's source and MinDeaD BlooD's entries lay them out, and the image hook that
/// offers them as PNG files (<see cref="DwqPictureFormat"/>).
/// </summary>
[TestClass]
public sealed class DwqPictureTests
{
    private static readonly RgbaImage Picture = GpkBuilder.MaskedPicture();

    /// <summary><see cref="Picture"/> without its mask: every pixel opaque.</summary>
    private static readonly RgbaImage Opaque = new(Picture.Width, Picture.Height, [.. Picture.Pixels.Select((b, i) => i % 4 == 3 ? (byte)255 : b)]);

    /// <summary>The one entry of a pack built by <paramref name="build"/>.</summary>
    private static byte[] Entry(Func<GpkBuilder, GpkBuilder> build) => build(new GpkBuilder()).Build().Pack;

    private static void AssertSame(RgbaImage expected, RgbaImage actual)
    {
        Assert.AreEqual((expected.Width, expected.Height), (actual.Width, actual.Height));
        CollectionAssert.AreEqual(expected.Pixels, actual.Pixels);
    }

    [TestMethod]
    public void APackedBmp_IsItsPaletteColours_WithItsMaskAsAlpha()
    {
        AssertSame(Picture, DwqPicture.Decode(Entry(b => b.PackedBmpWithMask("button", Picture))));
        AssertSame(Picture, DwqPicture.Decode(Entry(b => b.PackedBmpWithMask("button", Picture, positiveHeight: true))));
    }

    /// <summary>
    /// A 24-bit BMP's pixels are red, green, blue, the reverse of an ordinary BMP: the engine reads them so, and the game
    /// draws MinDeaD BlooD's title logo red that way, where an ordinary BMP's order makes it blue.
    /// </summary>
    [TestMethod]
    public void ABmp_IsReadTopFirstAndRedFirst_ThoughItsHeightIsPositive()
    {
        byte[] entry = Entry(b => b.BmpWithMask("button", Picture));

        Assert.IsTrue(BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(GpkHeader.Size + 22)) > 0);
        int pixels = GpkHeader.Size + BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(GpkHeader.Size + 10));
        CollectionAssert.AreEqual(Picture.Pixels[..3], entry[pixels..(pixels + 3)], "The top left pixel comes first, red first.");
        Assert.AreNotEqual(Picture.Pixels[0], Picture.Pixels[2], "A pixel whose red and blue differ, so the order shows.");
        AssertSame(Picture, DwqPicture.Decode(entry));
    }

    /// <summary>
    /// A plain BMP is read as one with a mask is, rows top first and 24-bit pixels red first, and opaque. Its size is its
    /// own BMP header's: most of the game's have a note where the entry's header gives it.
    /// </summary>
    [TestMethod]
    public void APlainBmp_IsReadTopFirstAndRedFirst_AndOpaque()
    {
        foreach (int bits in new[] { 8, 24 })
        {
            byte[] bmp = GpkBuilder.PlainBmpFile(Opaque, bits);
            Assert.IsTrue(BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(22)) > 0, "A positive height, as the game's have.");

            AssertSame(Opaque, DwqPicture.Decode(Entry(b => b.Bmp("old", bmp))));
            AssertSame(Opaque, DwqPicture.Decode([.. GpkBuilder.BmpHeader(Opaque.Width, Opaque.Height), .. bmp]));
        }

        byte[] negative = GpkBuilder.PlainBmpFile(Opaque);
        BinaryPrimitives.WriteInt32LittleEndian(negative.AsSpan(22), -Opaque.Height);
        AssertSame(Opaque, DwqPicture.Decode(Entry(b => b.Bmp("area_effect01", negative))));
    }

    [TestMethod]
    public void AJpeg_IsReadWithItsMask()
    {
        var picture = new RgbaImage(19, 11);
        for (int i = 0; i < picture.Pixels.Length; i += 4)
        {
            (picture.Pixels[i], picture.Pixels[i + 1], picture.Pixels[i + 2], picture.Pixels[i + 3]) = ((byte)(i / 4 % 19 * 13), 90, (byte)(i / 4 / 19 * 20), (byte)(i % 3 * 120));
        }

        RgbaImage decoded = DwqPicture.Decode(Entry(b => b.JpegWithMask("message", TestJpeg.Write(picture), picture)));

        for (int i = 0; i < picture.Pixels.Length; i++)
        {
            int difference = Math.Abs(picture.Pixels[i] - decoded.Pixels[i]);
            Assert.IsTrue(i % 4 == 3 ? difference == 0 : difference <= 4, $"Sample {i} is off by {difference}.");
        }
    }

    [TestMethod]
    public void PackedRows_TakeZeroRunsToTheRowsEnd_AndXorEachRowWithTheOneAbove()
    {
        // Rows 5 0 0 and 7 7 7: the first row's run of 0s says 9 but stops at its end; the second row is stored as its
        // XOR with the first, 2 7 7. The mask, of a palette of opacity 0 and 255, is 1 0 0 / 0 1 1, stored as 1 0 0 / 1 1 1.
        byte[] picture = [.. GpkBuilder.BitmapHeaders(3, -2, 8, Palette(256, i => (byte)(i * 30)), 0), 5, 0, 9, 2, 7, 7];
        byte[] mask = [.. GpkBuilder.BitmapHeaders(3, -2, 8, Palette(2, i => (byte)(i * 255)), 0), 1, 0, 2, 1, 1, 1];
        byte[] entry = [.. GpkBuilder.Header("PACKBMP+MASK", "3A", picture.Length, 3, 2), .. picture, .. mask];

        RgbaImage decoded = DwqPicture.Decode(entry);

        CollectionAssert.AreEqual(
            new byte[] { 150, 255, 0, 0, 0, 0, 210, 0, 210, 255, 210, 255 },
            Enumerable.Range(0, 6).SelectMany(i => new[] { decoded.Pixels[4 * i], decoded.Pixels[4 * i + 3] }).ToArray(),
            "Each pixel's red (30 for each step of the palette) and alpha.");
    }

    /// <summary>A palette of <paramref name="count"/> colours whose red is given, green and blue something else.</summary>
    private static byte[] Palette(int count, Func<int, byte> red) =>
        [.. Enumerable.Range(0, count).SelectMany(i => new byte[] { 1, 2, red(i), 0 })];

    [TestMethod]
    public void DamagedEntries_AreRefused_WithTheReason()
    {
        byte[] entry = Entry(b => b.Masked("button"));

        string Refused(byte[] data) => Assert.ThrowsExactly<InvalidDataException>(() => DwqPicture.Decode(data)).Message;

        StringAssert.Contains(Refused(entry[..^3]), "its mask is cut short");
        StringAssert.Contains(Refused(entry[..(GpkHeader.Size + 40)]), "picture");
        byte[] wrongSize = (byte[])entry.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(wrongSize.AsSpan(0x24), 8);
        StringAssert.Contains(Refused(wrongSize), "BMP header gives 7×3, but the entry's says 8×3");
        StringAssert.Contains(Refused(Entry(b => b.Png("title", GpkBuilder.PngFile()))), "which vnt offers as it is");

        byte[] bmp = Entry(b => b.Bmp("old", GpkBuilder.PlainBmpFile(Opaque)));
        StringAssert.Contains(Refused(bmp[..^4]), "its picture is cut short");
        byte[] noWidth = (byte[])bmp.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(noWidth.AsSpan(GpkHeader.Size + 18), 0);
        StringAssert.Contains(Refused(noWidth), "BMP header gives its size as 0×3");

        // A mask value past the end of its palette.
        byte[] picture = [.. GpkBuilder.BitmapHeaders(1, 1, 8, Palette(256, _ => 0), 0), 1];
        byte[] mask = [.. GpkBuilder.BitmapHeaders(1, 1, 8, Palette(2, _ => 0), 0), 9];
        StringAssert.Contains(Refused([.. GpkBuilder.Header("PACKBMP+MASK", "3A", picture.Length, 1, 1), .. picture, .. mask]), "colour 9 of a palette of 2");
    }

    [TestMethod]
    public void AnEditedPicture_BecomesAPngEntry_WithTheGamesHeader()
    {
        var edited = new RgbaImage(9, 4, [.. Enumerable.Range(0, 36).SelectMany(i => new byte[] { (byte)i, 50, 60, (byte)(i * 7) })]);

        byte[] entry = DwqPicture.PngEntry(edited);

        byte[] png = Png.Encode(edited);
        CollectionAssert.AreEqual(GpkBuilder.Header("PNG", "8A", png.Length, 9, 4), entry[..GpkHeader.Size], "As the game's PNG entries without margins.");
        CollectionAssert.AreEqual(png, entry[GpkHeader.Size..]);
        GpkHeader header = GpkHeader.Read(entry);
        Assert.AreEqual((GpkKind.Png, (0, 0, 0, 0)), (header.Kind, header.Margins));
    }

    /// <summary>
    /// An edited plain BMP left opaque stays a BMP entry, as the engine reads one: the original's header, then a 24-bit BMP
    /// with rows top first, which its negative height says to an ordinary reader too, and each pixel red first. With
    /// transparency, it becomes a PNG entry, whose alpha the engine takes as a mask.
    /// </summary>
    [TestMethod]
    public void AnEditedPlainBmp_StaysABmpEntry_UnlessItHasTransparency()
    {
        var wider = new RgbaImage(10, 3, [.. Enumerable.Range(0, 30).SelectMany(i => new byte[] { (byte)(i * 8), 40, 200, 255 })]);
        foreach (byte[] original in new[]
        {
            Entry(b => b.Bmp("old", GpkBuilder.PlainBmpFile(Opaque))),
            [.. GpkBuilder.BmpHeader(Opaque.Width, Opaque.Height), .. GpkBuilder.PlainBmpFile(Opaque)],
        })
        {
            GpkHeader header = GpkHeader.Read(original);
            byte[] entry = DwqPicture.Replacement(header, wider);

            AssertSame(wider, DwqPicture.Decode(entry));
            byte[] bmp = entry[GpkHeader.Size..];
            Assert.AreEqual((24, -3), (BinaryPrimitives.ReadInt16LittleEndian(bmp.AsSpan(28)), BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(22))));
            int pixels = BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(10));
            CollectionAssert.AreEqual(wider.Pixels[..3], bmp[pixels..(pixels + 3)], "The top left pixel first, red first.");
            CollectionAssert.AreEqual(
                header.Type == "BMP" ? GpkBuilder.BmpHeader(10, 3) : original[..GpkHeader.Size], entry[..GpkHeader.Size],
                "The header as it was, with the new size where it gives one.");
        }

        byte[] withAlpha = DwqPicture.Replacement(GpkHeader.Read(Entry(b => b.Bmp("old", GpkBuilder.PlainBmpFile(Opaque)))), Picture);
        Assert.AreEqual(GpkKind.Png, GpkHeader.Read(withAlpha).Kind);
        AssertSame(Picture, Png.Decode(withAlpha.AsSpan(GpkHeader.Size)));
    }

    [TestMethod]
    public void TheImageHook_OffersEachBmpOrEntryWithAMask_AsAPngBesideIt()
    {
        IImageContainerFormat format = new SystemNNNEngine().ImageContainers.Single();

        Assert.IsTrue(format.CanHandle("dwq/sys0.gpk/ta_title_bt01.dwq"));
        Assert.IsFalse(format.CanHandle("dwq/sys0.gpk/ta_title_bt01.png"));
        Assert.IsFalse(format.CanHandle("spt/ta_title_bt01.dwq"), "Only an entry of a pack.");
        Assert.AreEqual("dwq/sys0.gpk/ta_title_bt01.png", format.PicturePath("dwq/sys0.gpk/ta_title_bt01.dwq", "picture"));

        byte[] entry = Entry(b => b.Masked("button"));
        IImageContainer container = format.Open(entry);
        string name = container.Pictures.Single();
        AssertSame(Picture, container.Decode(name));
        CollectionAssert.AreEqual(entry, container.Replace(new Dictionary<string, RgbaImage>()), "Nothing edited: the entry as it was.");
        byte[] replaced = container.Replace(new Dictionary<string, RgbaImage> { [name] = Picture });
        Assert.AreEqual(GpkKind.Png, GpkHeader.Read(replaced).Kind);
        AssertSame(Picture, Png.Decode(replaced.AsSpan(GpkHeader.Size)));

        IImageContainer bmp = format.Open(Entry(b => b.Bmp("old", GpkBuilder.PlainBmpFile(Opaque))));
        AssertSame(Opaque, bmp.Decode(name));
        Assert.AreEqual(GpkKind.Bmp, GpkHeader.Read(bmp.Replace(new Dictionary<string, RgbaImage> { [name] = Opaque })).Kind, "Opaque, it stays a BMP.");

        StringAssert.Contains(
            Assert.ThrowsExactly<InvalidDataException>(() => format.Open(Entry(b => b.Png("title", GpkBuilder.PngFile())))).Message,
            "PACKTYPE=8A");
    }
}
