using System.Buffers.Binary;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.SystemNNN.Gpk;

namespace Vnt.SystemNNN.Tests;

/// <summary>The picture packs' index and entries (<see cref="GpkPack"/>, <see cref="GpkHeader"/>), on packs built by <see cref="GpkBuilder"/>.</summary>
[TestClass]
public sealed class GpkPackTests
{
    private static readonly byte[] Title = GpkBuilder.PngFile();
    private static readonly byte[] Notice = GpkBuilder.JpegFile();
    private static readonly byte[] Effect = GpkBuilder.BmpFile();

    private static (byte[] Index, byte[] Pack) Sample() =>
        new GpkBuilder().Png("title", Title).Jpeg("notice", Notice).Bmp("effect", Effect).Masked("button").Png("zz_last", GpkBuilder.PngFile(1, 1)).Build();

    private static async Task<(byte[] Index, byte[] Pack)> WriteAsync(GpkPack pack, byte[] original, Dictionary<int, byte[]> replacements)
    {
        using var output = new MemoryStream();
        byte[] index = await pack.WriteAsync(new MemoryStream(original), replacements, output, CancellationToken.None);
        return (index, output.ToArray());
    }

    private static GpkHeader HeaderOf(byte[] pack, GpkEntry entry) => GpkHeader.Read(pack.AsSpan((int)entry.Offset, GpkHeader.Size));

    [TestMethod]
    public void TheIndex_GivesEachPictureItsNameAndEntry()
    {
        (byte[] index, byte[] data) = Sample();

        GpkPack pack = GpkPack.Read(index, data.Length);

        CollectionAssert.AreEqual(new[] { "title", "notice", "effect", "button", "zz_last" }, pack.Entries.Select(e => e.Name).ToArray());
        Assert.AreEqual(0, pack.Entries[0].Offset);
        Assert.AreEqual(GpkHeader.Size + Title.Length, pack.Entries[0].Length);
        Assert.AreEqual(data.Length, pack.Entries[^1].Offset + pack.Entries[^1].Length);
        CollectionAssert.AreEqual(
            new[] { GpkKind.Png, GpkKind.Jpeg, GpkKind.Bmp, GpkKind.PackedBmpWithMask, GpkKind.Png },
            pack.Entries.Select(e => HeaderOf(data, e).Kind).ToArray());
    }

    [TestMethod]
    public void APngOrJpeg_IsOfferedAsTheFileItsStoredAs_AndABmpOrOneWithAMaskAsItsWholeEntry()
    {
        (byte[] index, byte[] data) = Sample();
        GpkPack pack = GpkPack.Read(index, data.Length);

        CollectionAssert.AreEqual(new[] { ".png", ".jpg", ".dwq", ".dwq", ".png" }, pack.Entries.Select(e => HeaderOf(data, e).Extension).ToArray());
        Assert.AreEqual((0L, pack.Entries[3].Length), HeaderOf(data, pack.Entries[3]).Data(pack.Entries[3].Length), "Header and mask included.");
        (long start, long length) = HeaderOf(data, pack.Entries[0]).Data(pack.Entries[0].Length);
        CollectionAssert.AreEqual(Title, data.AsSpan((int)start, (int)length).ToArray());
        GpkEntry bmp = pack.Entries[2];
        GpkHeader note = HeaderOf(data, bmp);
        Assert.AreEqual("IF PACKTYPE==0", note.Type, "Some BMPs have a note in place of the header's fields.");
        Assert.AreEqual((0L, (long)GpkHeader.Size + Effect.Length), note.Data(bmp.Length), "A BMP is its whole entry too.");
        Assert.AreEqual((true, false), (note.IsConverted, note.IsMasked));
    }

    [TestMethod]
    public async Task AnUnchangedPack_IsWrittenBackByteForByte()
    {
        (byte[] index, byte[] data) = Sample();

        (byte[] newIndex, byte[] newData) = await WriteAsync(GpkPack.Read(index, data.Length), data, []);

        CollectionAssert.AreEqual(index, newIndex);
        CollectionAssert.AreEqual(data, newData);
    }

    [TestMethod]
    public async Task AReplacedPicture_MovesTheOnesAfterIt_AndKeepsEverythingElse()
    {
        (byte[] index, byte[] data) = Sample();
        GpkPack pack = GpkPack.Read(index, data.Length);
        byte[] png = GpkBuilder.PngFile(40, 12, red: 7);
        byte[] entry = [.. HeaderOf(data, pack.Entries[1]).WithPicture(png.Length, 40, 12), .. png];

        (byte[] newIndex, byte[] newData) = await WriteAsync(pack, data, new() { [1] = entry });

        GpkPack rebuilt = GpkPack.Read(newIndex, newData.Length);
        CollectionAssert.AreEqual(pack.Entries.Select(e => e.Name).ToArray(), rebuilt.Entries.Select(e => e.Name).ToArray());
        int names = 4 + 8 * pack.Entries.Count;
        CollectionAssert.AreEqual(index.AsSpan(0, 4 + 4 * pack.Entries.Count).ToArray(), newIndex.AsSpan(0, 4 + 4 * pack.Entries.Count).ToArray(), "The name offsets stay.");
        CollectionAssert.AreEqual(index.AsSpan(names).ToArray(), newIndex.AsSpan(names).ToArray(), "The names stay.");
        CollectionAssert.AreEqual(entry, newData.AsSpan((int)rebuilt.Entries[1].Offset, (int)rebuilt.Entries[1].Length).ToArray());
        int growth = entry.Length - (int)pack.Entries[1].Length;
        for (int i = 2; i < pack.Entries.Count; i++)
        {
            Assert.AreEqual(pack.Entries[i].Offset + growth, rebuilt.Entries[i].Offset);
            CollectionAssert.AreEqual(
                data.AsSpan((int)pack.Entries[i].Offset, (int)pack.Entries[i].Length).ToArray(),
                newData.AsSpan((int)rebuilt.Entries[i].Offset, (int)rebuilt.Entries[i].Length).ToArray(),
                $"{pack.Entries[i].Name} is copied as it is, its mask too.");
        }
    }

    [TestMethod]
    public void ANewPicturesHeader_GivesItsSize_WhereTheHeaderHasOne()
    {
        GpkHeader png = GpkHeader.Read(GpkBuilder.Header("PNG", "8A", 100, 3, 2));
        byte[] header = png.WithPicture(500, 30, 20);
        Assert.AreEqual((500, 30, 20), (GpkHeader.Read(header).DataSize, GpkHeader.Read(header).Width, GpkHeader.Read(header).Height));
        CollectionAssert.AreEqual(GpkBuilder.Header("PNG", "8A", 100, 3, 2).AsSpan(0x2C).ToArray(), header.AsSpan(0x2C).ToArray());

        byte[] note = GpkBuilder.BmpNoteHeader();
        CollectionAssert.AreEqual(note, GpkHeader.Read(note).WithPicture(500, 30, 20), "A BMP's note stays as it is.");

        byte[] bmp = GpkBuilder.Header("BMP", "0", 0, 976, 130);
        "    "u8.CopyTo(bmp.AsSpan(0x20));
        byte[] resized = GpkHeader.Read(bmp).WithPicture(500, 30, 20);
        Assert.AreEqual((30, 20), (GpkHeader.Read(resized).Width, GpkHeader.Read(resized).Height));
        CollectionAssert.AreEqual("    "u8.ToArray(), resized.AsSpan(0x20, 4).ToArray(), "A BMP's header has no size.");
    }

    [TestMethod]
    public void ADamagedIndex_IsRejected()
    {
        (byte[] index, byte[] data) = Sample();

        byte[] tooMany = (byte[])index.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(tooMany, 1000);
        byte[] outOfOrder = (byte[])index.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(outOfOrder.AsSpan(4 + 4 * 5 + 4 * 2), 0);
        byte[] noName = (byte[])index.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(noName.AsSpan(4), 5000);

        Assert.ThrowsExactly<InvalidDataException>(() => GpkPack.Read(tooMany, data.Length));
        Assert.ThrowsExactly<InvalidDataException>(() => GpkPack.Read(outOfOrder, data.Length));
        Assert.ThrowsExactly<InvalidDataException>(() => GpkPack.Read(noName, data.Length));
        Assert.ThrowsExactly<InvalidDataException>(() => GpkPack.Read(index, 10), "The pack is shorter than the index says.");
        Assert.ThrowsExactly<InvalidDataException>(() => GpkPack.Read([1, 0], 0));
    }
}
