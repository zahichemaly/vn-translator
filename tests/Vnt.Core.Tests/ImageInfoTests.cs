using System.Buffers.Binary;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Images;
using Vnt.Testing;

namespace Vnt.Core.Tests;

[TestClass]
public sealed class ImageInfoTests
{
    [TestMethod]
    public void Read_PngJpegAndBmpHeaders()
    {
        Assert.AreEqual(new ImageInfo("png", 337, 43), ImageInfo.Read(TestImages.Png(337, 43)));
        Assert.AreEqual(new ImageInfo("jpeg", 1280, 720), ImageInfo.Read(TestImages.Jpeg(1280, 720)));

        byte[] bmp = new byte[54];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18), 91);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22), -77); // Top-down rows.
        Assert.AreEqual(new ImageInfo("bmp", 91, 77), ImageInfo.Read(bmp));
    }

    [TestMethod]
    public void Read_OtherFilesAreNotImages()
    {
        Assert.IsNull(ImageInfo.Read("not really a png"u8));
        Assert.IsNull(ImageInfo.Read("TLG5.0\0raw\x1a"u8), "KiriKiri's own format isn't editable.");
        Assert.IsNull(ImageInfo.Read(TestImages.Png(10, 10).AsSpan(0, 20)), "A truncated header.");
        Assert.IsNull(ImageInfo.Read([]));
    }

    [TestMethod]
    public void HasImageExtension_KnowsTheEditableFormats()
    {
        Assert.IsTrue(ImageInfo.HasImageExtension("uipsd/title@全ボタン%cref;normal.png"));
        Assert.IsTrue(ImageInfo.HasImageExtension("image/BI03.JPG"));
        Assert.IsFalse(ImageInfo.HasImageExtension("fgimage/いろは１/a.tlg"));
    }

    [TestMethod]
    public void CompareEdit_RefusesAnotherFormat_AndWarnsAboutAnotherSize()
    {
        var original = new ImageInfo("png", 337, 43);

        Assert.AreEqual((null, null), ImageInfo.CompareEdit(original, TestImages.Png(337, 43, content: 7)));

        (string? error, string? warning) = ImageInfo.CompareEdit(original, TestImages.Jpeg(337, 43));
        StringAssert.Contains(error, "it's a JPEG file; save it as PNG");
        Assert.IsNull(warning);

        (error, _) = ImageInfo.CompareEdit(original, "oops"u8);
        StringAssert.Contains(error, "it isn't an image vnt can read");

        (error, warning) = ImageInfo.CompareEdit(original, TestImages.Png(400, 43));
        Assert.IsNull(error);
        StringAssert.Contains(warning, "it's 400×43 but the original is 337×43");
    }
}
