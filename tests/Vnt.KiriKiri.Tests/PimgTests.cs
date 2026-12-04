using System.Buffers.Binary;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Images;
using Vnt.KiriKiri.Pimg;
using Vnt.KiriKiri.Psb;
using Vnt.KiriKiri.Tlg;
using static Vnt.KiriKiri.Tests.PsbTests;

namespace Vnt.KiriKiri.Tests;

/// <summary>
/// KiriKiri's TLG5 pictures (<see cref="TlgCodec"/>) on files assembled byte by byte here from the format, independent
/// of vnt's writer, and KAGEX's <c>.pimg</c> layered pictures (<see cref="PimgImage"/>) on small PSB files.
/// </summary>
[TestClass]
public sealed class PimgTests
{
    private static readonly byte[] Tlg5Magic = "TLG5.0\0raw\u001a"u8.ToArray();
    private static readonly byte[] Tlg0Magic = "TLG0.0\0sds\u001a"u8.ToArray();

    /// <summary>
    /// A TLG5 file: the header, then one block per <paramref name="blocks"/> entry, each a list of channel planes as
    /// they're stored (mark, then the bytes).
    /// </summary>
    private static byte[] Tlg5(int colors, int width, int height, int rowsPerBlock, params (byte Mark, byte[] Data)[][] blocks)
    {
        var bytes = new List<byte>(Tlg5Magic) { (byte)colors };
        foreach (int value in new[] { width, height, rowsPerBlock })
        {
            bytes.AddRange(BitConverter.GetBytes(value));
        }

        foreach ((byte Mark, byte[] Data)[] block in blocks)
        {
            bytes.AddRange(BitConverter.GetBytes(block.Sum(p => 5 + p.Data.Length)));
        }

        foreach ((byte mark, byte[] data) in blocks.SelectMany(b => b))
        {
            bytes.Add(mark);
            bytes.AddRange(BitConverter.GetBytes(data.Length));
            bytes.AddRange(data);
        }

        return [.. bytes];
    }

    /// <summary>
    /// 2×2 with alpha, planes stored raw. Worked out by hand: each value less the one above, then less the one to the
    /// left, and blue and red less green.
    /// </summary>
    private static byte[] TwoByTwo() => Tlg5(4, 2, 2, 4,
    [
        (1, [10, 5, 1, 240]),
        (1, [20, 5, 2, 229]),
        (1, [246, 253, 255, 14]),
        (1, [255, 129, 0, 128]),
    ]);

    private static readonly byte[] TwoByTwoPixels = [10, 20, 30, 255, 12, 25, 40, 128, 11, 22, 33, 255, 0, 0, 0, 0];

    private static RgbaImage RandomPicture(int width, int height, int seed)
    {
        var random = new Random(seed);
        byte[] pixels = new byte[width * height * 4];
        random.NextBytes(pixels);
        return new RgbaImage(width, height, pixels);
    }

    /// <summary>A menu picture's kind of content: transparent, with a few opaque shapes in a smooth colour.</summary>
    private static RgbaImage MenuLikePicture(int width, int height)
    {
        var picture = new RgbaImage(width, height);
        for (int y = height / 4; y < height * 3 / 4; y++)
        {
            for (int x = width / 3; x < width * 2 / 3; x++)
            {
                int o = ((y * width) + x) * 4;
                (picture.Pixels[o], picture.Pixels[o + 1], picture.Pixels[o + 2], picture.Pixels[o + 3]) = ((byte)x, (byte)y, 200, 255);
            }
        }

        return picture;
    }

    [TestMethod]
    public void Decode_RawPlanes_UndoesTheDifferences()
    {
        RgbaImage picture = TlgCodec.Decode(TwoByTwo());

        Assert.AreEqual(2, picture.Width);
        Assert.AreEqual(2, picture.Height);
        CollectionAssert.AreEqual(TwoByTwoPixels, picture.Pixels);
    }

    [TestMethod]
    public void Decode_CompressedPlanes_ShareOneWindow()
    {
        // 4×1 without alpha. Blue: 4 bytes as they are. Green: a copy of blue's 4 bytes from the window (position 0),
        // which runs on from plane to plane. Red: 5, then a copy of 3 from the byte just written, overlapping itself.
        byte[] data = Tlg5(3, 4, 1, 4,
        [
            (0, [0x00, 1, 2, 3, 4]),
            (0, [0x01, 0x00, 0x10]),
            (0, [0x02, 5, 0x08, 0x00]),
        ]);

        RgbaImage picture = TlgCodec.Decode(data);

        CollectionAssert.AreEqual(new byte[] { 6, 1, 2, 255, 13, 3, 6, 255, 21, 6, 12, 255, 30, 10, 20, 255 }, picture.Pixels);
    }

    [TestMethod]
    public void Decode_LongCopy_TakesTheNextByteAsExtraLength()
    {
        // 20×1 without alpha: each plane is one copy of 18 + 2 bytes from the window's starting zeros.
        byte[] plane = [0x01, 0x10, 0xF0, 2];
        byte[] data = Tlg5(3, 20, 1, 4, [(0, plane), (0, plane), (0, plane)]);

        RgbaImage picture = TlgCodec.Decode(data);

        Assert.IsTrue(Enumerable.Range(0, 20).All(x => picture.Pixels.AsSpan(x * 4, 4).SequenceEqual(new byte[] { 0, 0, 0, 255 })));
    }

    [TestMethod]
    public void Decode_SeveralBlocks_ContinueFromTheRowAbove()
    {
        // 1×3 with one row per block: rows 2 and 3 are stored as their difference from the row above.
        byte[] data = Tlg5(4, 1, 3, 1,
            [(1, [0]), (1, [100]), (1, [0]), (1, [255])],
            [(1, [0]), (1, [1]), (1, [0]), (1, [0])],
            [(1, [0]), (1, [1]), (1, [0]), (1, [0])]);

        RgbaImage picture = TlgCodec.Decode(data);

        CollectionAssert.AreEqual(new byte[] { 100, 100, 100, 255, 101, 101, 101, 255, 102, 102, 102, 255 }, picture.Pixels);
    }

    [TestMethod]
    public void Decode_Tlg0_ReadsTheTlg5Inside()
    {
        byte[] tlg5 = TwoByTwo();
        byte[] wrapped = [.. Tlg0Magic, .. BitConverter.GetBytes(tlg5.Length), .. tlg5, .. "tags"u8, .. BitConverter.GetBytes(4), .. "1:a="u8];

        CollectionAssert.AreEqual(TwoByTwoPixels, TlgCodec.Decode(wrapped).Pixels);
    }

    [TestMethod]
    public void Decode_OtherKindsAndDamage_SayWhy()
    {
        byte[] tlg6 = [.. "TLG6.0\0raw\u001a"u8, 4, .. new byte[40]];
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => TlgCodec.Decode(tlg6)).Message, "TLG6");
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => TlgCodec.Decode("PNG"u8)).Message, "isn't a TLG picture");

        byte[] truncated = TwoByTwo()[..^3];
        Assert.ThrowsExactly<InvalidDataException>(() => TlgCodec.Decode(truncated));

        byte[] fiveChannels = TwoByTwo();
        fiveChannels[11] = 5;
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => TlgCodec.Decode(fiveChannels)).Message, "5 channels");

        // A copy longer than the plane.
        byte[] overlong = Tlg5(3, 4, 1, 4, [(0, [0x01, 0x00, 0x20]), (0, [0x00, 1, 2, 3, 4]), (0, [0x00, 1, 2, 3, 4])]);
        Assert.ThrowsExactly<InvalidDataException>(() => TlgCodec.Decode(overlong));
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(1, 7)]
    [DataRow(5, 3)]
    [DataRow(17, 9)]
    [DataRow(64, 33)]
    public void Encode_ThenDecode_GivesTheSamePixels(int width, int height)
    {
        RgbaImage picture = RandomPicture(width, height, width * 1000 + height);

        byte[] encoded = TlgCodec.Encode(picture);

        CollectionAssert.AreEqual(Tlg5Magic, encoded[..11]);
        CollectionAssert.AreEqual(picture.Pixels, TlgCodec.Decode(encoded).Pixels, "Every byte, including the colour of transparent pixels.");
    }

    [TestMethod]
    public void Encode_MenuLikePicture_IsCompressedAndExact()
    {
        RgbaImage picture = MenuLikePicture(1280, 720);

        byte[] encoded = TlgCodec.Encode(picture);

        CollectionAssert.AreEqual(picture.Pixels, TlgCodec.Decode(encoded).Pixels);
        Assert.IsTrue(encoded.Length < picture.Pixels.Length / 50, $"{encoded.Length:N0} bytes for {picture.Pixels.Length:N0} bytes of pixels.");
    }

    [TestMethod]
    public void Encode_InPlaceOfTlg0_KeepsTheWrapperAndTags()
    {
        byte[] tlg5 = TwoByTwo();
        byte[] tags = [.. "tags"u8, .. BitConverter.GetBytes(4), .. "1:a="u8];
        byte[] wrapped = [.. Tlg0Magic, .. BitConverter.GetBytes(tlg5.Length), .. tlg5, .. tags];
        RgbaImage picture = RandomPicture(3, 3, 7);

        byte[] encoded = TlgCodec.Encode(picture, wrapped);

        CollectionAssert.AreEqual(Tlg0Magic, encoded[..11]);
        CollectionAssert.AreEqual(tags, encoded[^tags.Length..]);
        Assert.AreEqual(encoded.Length - 15 - tags.Length, BinaryPrimitives.ReadInt32LittleEndian(encoded.AsSpan(11)));
        CollectionAssert.AreEqual(picture.Pixels, TlgCodec.Decode(encoded).Pixels);
    }

    private static PsbInt Int(long value) => new(value);

    private static PsbObject Layer(long id, string name, long? group = null, long type = 0, long? sameImage = null, int width = 2, int height = 2)
    {
        var entries = new List<(string, PsbValue)>();
        if (group is { } g)
        {
            entries.Add(("group_layer_id", Int(g)));
        }

        entries.AddRange([("height", Int(height)), ("layer_id", Int(id)), ("layer_type", Int(type)), ("left", Int(5)), ("name", Str(name))]);
        entries.AddRange([("opacity", Int(255))]);
        if (sameImage is { } s)
        {
            entries.Add(("same_image", Int(s)));
        }

        entries.AddRange([("top", Int(6)), ("type", Int(13)), ("visible", Int(1)), ("width", Int(width))]);
        return Obj([.. entries]);
    }

    /// <summary>
    /// A small menu: in the group <c>menu/buttons</c>, two layers both named <c>off</c> and a hit area with no
    /// picture; in <c>menu</c>, a layer named <c>a:b*c</c>; at the top, one named <c>CON</c> and one showing the first
    /// <c>off</c>'s picture; and a picture no layer uses.
    /// </summary>
    private static (byte[] Data, RgbaImage[] Pictures) Menu(bool compressed = false)
    {
        RgbaImage[] pictures = [.. Enumerable.Range(0, 5).Select(i => RandomPicture(2, 2, i))];
        PsbObject root = Obj(
            ("10.tlg", new PsbResource(0)),
            ("11.tlg", new PsbResource(1)),
            ("12.tlg", new PsbResource(2)),
            ("13.tlg", new PsbResource(3)),
            ("99.tlg", new PsbResource(4)),
            ("height", Int(720)),
            ("layers", List(
                Layer(10, "off", group: 1),
                Layer(11, "off", group: 1),
                Layer(-1, "#1", group: 1),
                Layer(12, "a:b*c", group: 2),
                Layer(13, "CON"),
                Layer(14, "copy", sameImage: 10),
                Layer(1, "buttons", group: 2, type: 2),
                Layer(2, "menu", type: 2))),
            ("width", Int(1280)));
        PsbFile file = FileWith(root, version: 3).WithResources([.. pictures.Select(p => TlgCodec.Encode(p))]);
        byte[] psb = PsbWriter.Write(file);
        return (compressed ? PsbDocument.Compress(psb) : psb, pictures);
    }

    private static PsbObject LayerWithId(PsbFile file, long id) =>
        ((PsbList)((PsbObject)file.Root)["layers"]!).Items.Cast<PsbObject>().First(l => ((PsbInt)l["layer_id"]!).Value == id);

    [TestMethod]
    public void Pictures_AreNamedByTheirGroups_LikeTheFuncFiles()
    {
        (byte[] data, RgbaImage[] pictures) = Menu();

        PimgImage image = PimgImage.Open(data);

        CollectionAssert.AreEqual(
            new[] { "menu/buttons/off (10)", "menu/buttons/off (11)", "menu/a_b_c", "_CON", "99" },
            image.Pictures.ToArray(),
            "Repeated paths get the layer's id, Windows' forbidden characters and device names are avoided, and a picture no layer uses keeps its key.");
        CollectionAssert.AreEqual(pictures[2].Pixels, image.Decode("menu/a_b_c").Pixels);
        CollectionAssert.AreEqual(pictures[4].Pixels, image.Decode("99").Pixels);
        Assert.ThrowsExactly<InvalidDataException>(() => image.Decode("menu/buttons/off"));
    }

    [TestMethod]
    public void Replace_WritesTheNewPicture_AndKeepsTheRest()
    {
        (byte[] data, RgbaImage[] pictures) = Menu();
        RgbaImage wider = RandomPicture(3, 2, 42);

        byte[] replaced = PimgImage.Open(data).Replace(new Dictionary<string, RgbaImage> { ["menu/buttons/off (10)"] = wider });

        PimgImage again = PimgImage.Open(replaced);
        CollectionAssert.AreEqual(PimgImage.Open(data).Pictures.ToArray(), again.Pictures.ToArray());
        CollectionAssert.AreEqual(wider.Pixels, again.Decode("menu/buttons/off (10)").Pixels);
        PsbFile before = PsbReader.Read(data), after = PsbReader.Read(replaced);
        for (int i = 1; i < before.Resources.Count; i++)
        {
            CollectionAssert.AreEqual(before.Resources[i], after.Resources[i], $"Resource {i} is kept byte for byte.");
        }

        Assert.AreEqual(3L, ((PsbInt)LayerWithId(after, 10)["width"]!).Value, "The layer takes the new picture's size.");
        Assert.AreEqual(3L, ((PsbInt)LayerWithId(after, 14)["width"]!).Value, "So does the layer showing the same picture.");
        Assert.AreEqual(2L, ((PsbInt)LayerWithId(after, 11)["width"]!).Value);
        LayerWithId(after, 10).Set("width", Int(2));
        LayerWithId(after, 14).Set("width", Int(2));
        Assert.IsTrue(PsbValue.StructuralEquals(before.Root, after.Root), "Nothing else in the value tree changes.");
    }

    [TestMethod]
    public void Replace_Nothing_GivesTheFileBack()
    {
        (byte[] data, _) = Menu();

        CollectionAssert.AreEqual(data, PimgImage.Open(data).Replace(new Dictionary<string, RgbaImage>()));
    }

    [TestMethod]
    public void Replace_InACompressedFile_StaysCompressed()
    {
        (byte[] data, _) = Menu(compressed: true);
        RgbaImage picture = RandomPicture(2, 2, 5);

        byte[] replaced = PimgImage.Open(data).Replace(new Dictionary<string, RgbaImage> { ["_CON"] = picture });

        CollectionAssert.AreEqual("mdf\0"u8.ToArray(), replaced[..4]);
        CollectionAssert.AreEqual(picture.Pixels, PimgImage.Open(replaced).Decode("_CON").Pixels);
    }

    [TestMethod]
    public void Replace_ASharedResource_LeavesTheOtherPictureAlone()
    {
        RgbaImage shared = RandomPicture(2, 2, 1), edited = RandomPicture(2, 2, 2);
        PsbObject root = Obj(
            ("1.tlg", new PsbResource(0)),
            ("2.tlg", new PsbResource(0)),
            ("layers", List(Layer(1, "one"), Layer(2, "two"))));
        byte[] data = PsbWriter.Write(FileWith(root, version: 3).WithResources([TlgCodec.Encode(shared)]));

        byte[] replaced = PimgImage.Open(data).Replace(new Dictionary<string, RgbaImage> { ["two"] = edited });

        PimgImage again = PimgImage.Open(replaced);
        CollectionAssert.AreEqual(shared.Pixels, again.Decode("one").Pixels);
        CollectionAssert.AreEqual(edited.Pixels, again.Decode("two").Pixels);
    }

    [TestMethod]
    public void Open_OtherFiles_SayWhy()
    {
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => PimgImage.Open(new byte[64])).Message, "isn't a PSB file");
        byte[] noLayers = PsbWriter.Write(FileWith(Obj(("width", Int(1))), version: 3));
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => PimgImage.Open(noLayers)).Message, "no list of layers");
        byte[] outside = PsbWriter.Write(FileWith(Obj(("1.tlg", new PsbResource(3)), ("layers", List(Layer(1, "a")))), version: 3));
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => PimgImage.Open(outside)).Message, "outside the file");
    }

    [TestMethod]
    public void Format_HandlesPimgFiles()
    {
        IImageContainerFormat format = new KiriKiriEngine().ImageContainers.Single();

        Assert.IsTrue(format.CanHandle("uipsd/title.pimg"));
        Assert.IsTrue(format.CanHandle("UIPSD/TITLE.PIMG"));
        Assert.IsFalse(format.CanHandle("uipsd/title.func"));
        Assert.AreEqual(5, format.Open(Menu().Data).Pictures.Count);
    }
}
