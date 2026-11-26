using System.Buffers.Binary;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Images;
using Vnt.ShiinaRio.S25;

namespace Vnt.ShiinaRio.Tests;

/// <summary>
/// Shiina Rio's <c>.S25</c> images (<see cref="S25Image"/>, <see cref="S25Writer"/>), on files assembled byte by byte
/// here from the layout in dev-docs/games/libra.md ("Interface pictures"), independent of vnt's writer.
/// </summary>
[TestClass]
public sealed class S25Tests
{
    /// <summary>Assembles S25 files: rows (each its packets) where asked, then frame headers pointing at them.</summary>
    private sealed class Builder
    {
        private readonly List<byte> _bytes = [.. "S25\0"u8.ToArray()];
        private readonly int[] _slots;

        public Builder(int slots)
        {
            _slots = new int[slots];
            _bytes.AddRange(BitConverter.GetBytes(slots));
            _bytes.AddRange(new byte[4 * slots]);
        }

        /// <summary>A row of packets, at an odd offset when asked (then a padding byte follows the length); returns its offset.</summary>
        public int Row(bool odd, params byte[][] packets)
        {
            while (_bytes.Count % 2 == (odd ? 0 : 1))
            {
                _bytes.Add(0xEE);
            }

            int at = _bytes.Count;
            byte[] data = [.. packets.SelectMany(p => p)];
            _bytes.AddRange(BitConverter.GetBytes((ushort)(data.Length + (odd ? 1 : 0))));
            if (odd)
            {
                _bytes.Add(0xEE);
            }

            _bytes.AddRange(data);
            return at;
        }

        public int Row(params byte[][] packets) => Row(false, packets);

        public int Frame(int slot, int width, int x, int y, uint flags, params int[] rows)
        {
            while (_bytes.Count % 4 != 0)
            {
                _bytes.Add(0);
            }

            _slots[slot] = _bytes.Count;
            foreach (int value in new[] { width, rows.Length, x, y })
            {
                _bytes.AddRange(BitConverter.GetBytes(value));
            }

            _bytes.AddRange(BitConverter.GetBytes(flags));
            foreach (int row in rows)
            {
                _bytes.AddRange(BitConverter.GetBytes(row));
            }

            return _slots[slot];
        }

        /// <summary>A frame header with no picture: 0×0.</summary>
        public void Empty(int slot)
        {
            while (_bytes.Count % 4 != 0)
            {
                _bytes.Add(0);
            }

            _slots[slot] = _bytes.Count;
            _bytes.AddRange(new byte[20]);
        }

        public byte[] ToArray()
        {
            byte[] data = [.. _bytes];
            for (int i = 0; i < _slots.Length; i++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8 + (4 * i)), _slots[i]);
            }

            return data;
        }
    }

    /// <summary>A packet: its header (method, padding to skip, count, or 0 and a 4-byte count), then its data, to an even length.</summary>
    private static byte[] Packet(int method, int count, byte[] data, int skip = 0, bool longCount = false)
    {
        var bytes = new List<byte>();
        bytes.AddRange(BitConverter.GetBytes((ushort)((method << 13) | (skip << 11) | (longCount ? 0 : count))));
        bytes.AddRange(new byte[skip]);
        if (longCount)
        {
            bytes.AddRange(BitConverter.GetBytes(count));
        }

        bytes.AddRange(data);
        if (bytes.Count % 2 != 0)
        {
            bytes.Add(0);
        }

        return [.. bytes];
    }

    private static byte[] Pixel(params byte[] rgba) => rgba;

    private static void AssertPixels(RgbaImage image, params byte[][] pixels) =>
        CollectionAssert.AreEqual(pixels.SelectMany(p => p).ToArray(), image.Pixels);

    [TestMethod]
    public void Decode_ReadsEveryPacketMethod_PaddingAndLongCounts()
    {
        var file = new Builder(3);
        int row0 = file.Row(Packet(2, 2, [1, 2, 3, 4, 5, 6]), Packet(0, 2, []));
        int row1 = file.Row(odd: true, Packet(3, 3, [7, 8, 9], skip: 2), Packet(5, 1, [128, 10, 11, 12]));
        int row2 = file.Row(Packet(4, 4, [255, 1, 1, 1, 0, 2, 2, 2, 64, 3, 3, 3, 255, 4, 4, 4], longCount: true));
        file.Frame(2, 4, 10, 20, 0, row0, row1, row2);

        S25Image image = S25Image.Open(file.ToArray());

        CollectionAssert.AreEqual(new[] { "0002" }, image.Pictures.ToArray());
        Assert.AreEqual((10, 20), (image.Frame(2)!.X, image.Frame(2)!.Y));
        AssertPixels(
            image.Decode("0002"),
            Pixel(3, 2, 1, 255), Pixel(6, 5, 4, 255), Pixel(0, 0, 0, 0), Pixel(0, 0, 0, 0),
            Pixel(9, 8, 7, 255), Pixel(9, 8, 7, 255), Pixel(9, 8, 7, 255), Pixel(12, 11, 10, 128),
            Pixel(1, 1, 1, 255), Pixel(2, 2, 2, 0), Pixel(3, 3, 3, 64), Pixel(4, 4, 4, 255));
    }

    [TestMethod]
    public void Decode_UndoesAnIncrementalRow_OncePerReference()
    {
        // Two incremental frames share a row: it's stored differenced twice. The third frame's row is differenced once.
        // The pixels are blue-green-red (10, 20, 30) and (15, 25, 35).
        var file = new Builder(3);
        int shared = file.Row(Packet(2, 2, [10, 20, 30, 251, 241, 231]));
        int own = file.Row(Packet(2, 2, [10, 20, 30, 5, 5, 5]));
        file.Frame(0, 2, 0, 0, S25Image.IncrementalFlag, shared);
        file.Frame(1, 2, 0, 0, S25Image.IncrementalFlag, shared);
        file.Frame(2, 2, 0, 0, S25Image.IncrementalFlag, own);

        S25Image image = S25Image.Open(file.ToArray());

        foreach (string name in image.Pictures)
        {
            AssertPixels(image.Decode(name), Pixel(30, 20, 10, 255), Pixel(35, 25, 15, 255));
        }
    }

    [TestMethod]
    public void EmptySlots_AndFramesOfNoSize_AreNoPictures()
    {
        var file = new Builder(12345 + 1);
        file.Empty(3);
        file.Frame(12345, 1, 0, 0, 0, file.Row(Packet(3, 1, [1, 2, 3])));

        S25Image image = S25Image.Open(file.ToArray());

        CollectionAssert.AreEqual(new[] { "12345" }, image.Pictures.ToArray());
        Assert.IsNull(image.Frame(0));
    }

    [TestMethod]
    public void DamagedFiles_SayWhatsWrong()
    {
        Assert.AreEqual("it isn't an S25 image", Assert.ThrowsExactly<InvalidDataException>(() => S25Image.Open("PNG\0...."u8.ToArray())).Message);

        byte[] outside = new Builder(1).ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(outside.AsSpan(8), 1000);
        Assert.AreEqual("frame 0 lies outside the file", Assert.ThrowsExactly<InvalidDataException>(() => S25Image.Open(outside)).Message);

        var file = new Builder(1);
        file.Frame(0, 2, 0, 0, 0, 5000);
        Assert.AreEqual("a row of frame 0 lies outside the file", Assert.ThrowsExactly<InvalidDataException>(() => S25Image.Open(file.ToArray())).Message);

        var negative = new Builder(1);
        negative.Frame(0, -2, 0, 0, 0, 8);
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => S25Image.Open(negative.ToArray())).Message, "is damaged");
    }

    /// <summary>A picture with transparent, opaque and partly transparent pixels, runs of one colour and noise.</summary>
    private static RgbaImage Sample(int width, int height, int seed)
    {
        var random = new Random(seed);
        var picture = new RgbaImage(width, height);
        for (int i = 0; i < width * height; i++)
        {
            Span<byte> pixel = picture.Pixels.AsSpan(i * 4, 4);
            int kind = (i / 5) % 4;
            if (kind == 0)
            {
                continue; // transparent run
            }

            if (kind == 1)
            {
                pixel[0] = 200; // one opaque colour, repeated
                pixel[3] = 255;
                continue;
            }

            random.NextBytes(pixel);
            pixel[3] = kind == 2 ? (byte)255 : (byte)random.Next(1, 255);
        }

        return picture;
    }

    [TestMethod]
    public void Writer_GivesFramesTheReaderTakesBack_LaidOutLikeTheGamesFiles()
    {
        RgbaImage wide = Sample(2100, 2, 1);
        RgbaImage small = Sample(7, 5, 2);

        // Runs longer than the 2,047 pixels a packet's count holds: one colour, then transparent.
        var runs = new RgbaImage(2100, 2);
        for (int i = 0; i < 2100 * 4; i += 4)
        {
            (runs.Pixels[i], runs.Pixels[i + 3]) = (77, 255);
        }

        byte[] data = S25Writer.Create(4, new Dictionary<int, (RgbaImage, int, int)>
        {
            [1] = (wide, 3, 4), [2] = (runs, 0, 0), [3] = (small, -5, 6),
        });

        S25Image image = S25Image.Open(data);

        CollectionAssert.AreEqual(new[] { "0001", "0002", "0003" }, image.Pictures.ToArray());
        Assert.IsTrue(image.Decode("0001").LooksLike(wide));
        Assert.IsTrue(image.Decode("0002").LooksLike(runs));
        Assert.IsTrue(image.Decode("0003").LooksLike(small));
        Assert.AreEqual((-5, 6, 0u), (image.Frame(3)!.X, image.Frame(3)!.Y, image.Frame(3)!.Flags));
        foreach (S25Frame frame in image.Frames.Values)
        {
            Assert.AreEqual(0, frame.Offset % 4, "Frames start at offsets divisible by 4.");
            Assert.IsTrue(frame.Rows.All(r => r % 2 == 0), "Rows start at even offsets.");
            foreach (int row in frame.Rows.Distinct())
            {
                AssertAligned(data, row, frame.Width);
            }
        }
    }

    /// <summary>Checks a row's packets: each at an even offset, and the data of methods 3, 4 and 5 at one divisible by 4.</summary>
    private static void AssertAligned(byte[] data, int row, int width)
    {
        int at = row + 2;
        int end = at + BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(row));
        int left = width;
        while (left > 0)
        {
            Assert.AreEqual(0, at % 2);
            ushort header = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at));
            int method = header >> 13, count = header & 0x7FF;
            at += 2 + ((header >> 11) & 3);
            Assert.IsTrue(count > 0, "Counts fit the header.");
            if (method is 3 or 4 or 5)
            {
                Assert.AreEqual(0, at % 4, $"Method {method}'s data is aligned.");
            }

            at += method switch { 2 => count * 3, 3 => 3, 4 => count * 4, 5 => 4, _ => 0 };
            at += at & 1;
            left -= count;
        }

        Assert.AreEqual(end, at, "The row's length counts its packets.");
    }

    [TestMethod]
    public void Writer_StoresIdenticalRowsOnce()
    {
        var picture = new RgbaImage(3, 4);
        picture.Pixels.AsSpan(12, 12).Fill(9); // rows 0, 2 and 3 are fully transparent; row 1 isn't
        byte[] data = S25Writer.Create(1, new Dictionary<int, (RgbaImage, int, int)> { [0] = (picture, 0, 0) });

        int[] rows = S25Image.Open(data).Frame(0)!.Rows;

        Assert.AreEqual(rows[0], rows[2]);
        Assert.AreEqual(rows[0], rows[3]);
        Assert.AreNotEqual(rows[0], rows[1]);
    }

    [TestMethod]
    public void Replace_AppendsTheNewFrame_AndPointsItsSlotAtIt_LeavingTheRestAsItWas()
    {
        RgbaImage a = Sample(5, 3, 1), b = Sample(4, 4, 2), c = Sample(6, 2, 3);
        byte[] data = S25Writer.Create(6, new Dictionary<int, (RgbaImage, int, int)> { [0] = (a, 1, 1), [2] = (b, 2, 2), [5] = (c, 3, 3) });
        RgbaImage english = Sample(8, 4, 9); // another size

        byte[] patched = S25Image.Open(data).Replace(new Dictionary<string, RgbaImage> { ["0002"] = english });

        S25Image image = S25Image.Open(patched);
        Assert.IsTrue(image.Decode("0002").LooksLike(english));
        Assert.AreEqual((2, 2), (image.Frame(2)!.X, image.Frame(2)!.Y), "Drawn where the original was.");
        Assert.IsTrue(image.Frame(2)!.Offset >= data.Length, "Appended.");
        Assert.IsTrue(image.Decode("0000").LooksLike(a));
        Assert.IsTrue(image.Decode("0005").LooksLike(c));
        byte[] before = patched[..data.Length];
        BinaryPrimitives.WriteInt32LittleEndian(before.AsSpan(8 + (4 * 2)), S25Image.Open(data).Frame(2)!.Offset);
        CollectionAssert.AreEqual(data, before, "Only the slot's offset changed in the original bytes.");
        CollectionAssert.AreEqual(data, S25Image.Open(data).Replace(new Dictionary<string, RgbaImage>()), "Nothing to replace.");
    }

    [TestMethod]
    public void Replace_RewritesIncrementalFramesThatShareRowsWithIt_SoTheyLookTheSame()
    {
        // Frames 0 and 1 share a row (differenced twice), 1 and 2 another; frame 3 is incremental on its own, frame 4
        // isn't incremental. Replacing 0 changes how often the shared rows are undone, so 1 and 2 are written again.
        var file = new Builder(5);
        int shared01 = file.Row(Packet(2, 2, [10, 20, 30, 251, 241, 231]));
        int shared12 = file.Row(Packet(2, 1, [40, 50, 60]), Packet(0, 1, []));
        int own0 = file.Row(Packet(2, 2, [1, 1, 1, 1, 1, 1]));
        int own3 = file.Row(Packet(2, 2, [7, 7, 7, 1, 1, 1]));
        int plain = file.Row(Packet(3, 2, [9, 9, 9]));
        file.Frame(0, 2, 0, 0, S25Image.IncrementalFlag, shared01, own0);
        file.Frame(1, 2, 0, 0, S25Image.IncrementalFlag, shared01, shared12);
        file.Frame(2, 2, 0, 0, S25Image.IncrementalFlag, shared12);
        file.Frame(3, 2, 0, 0, S25Image.IncrementalFlag, own3);
        file.Frame(4, 2, 0, 0, 0, plain);
        byte[] data = file.ToArray();
        S25Image original = S25Image.Open(data);
        var before = original.Pictures.ToDictionary(n => n, original.Decode);

        CollectionAssert.AreEquivalent(
            new[] { original.Frame(0)!.Offset, original.Frame(1)!.Offset, original.Frame(2)!.Offset },
            original.FramesToRewrite([original.Frame(0)!.Offset]).ToArray());

        RgbaImage english = Sample(2, 2, 7);
        S25Image patched = S25Image.Open(original.Replace(new Dictionary<string, RgbaImage> { ["0000"] = english }));

        Assert.IsTrue(patched.Decode("0000").LooksLike(english));
        foreach (string name in new[] { "0001", "0002", "0003", "0004" })
        {
            Assert.IsTrue(patched.Decode(name).LooksLike(before[name]), $"{name} looks as before.");
        }

        Assert.IsFalse(patched.Frame(1)!.Incremental, "Rewritten frames aren't incremental.");
        Assert.AreEqual(original.Frame(3)!.Offset, patched.Frame(3)!.Offset, "An incremental frame sharing nothing stays.");
        Assert.AreEqual(original.Frame(4)!.Offset, patched.Frame(4)!.Offset);
    }

    [TestMethod]
    public void Replace_WithoutIncrementalFrames_RewritesOnlyTheReplacedOne_EvenWhenRowsAreShared()
    {
        var file = new Builder(2);
        int shared = file.Row(Packet(3, 2, [9, 9, 9]));
        file.Frame(0, 2, 0, 0, 0, shared);
        file.Frame(1, 2, 0, 0, 0, shared, shared);
        S25Image original = S25Image.Open(file.ToArray());

        Assert.AreEqual(0, original.FramesToRewrite([original.Frame(0)!.Offset]).Count);
        S25Image patched = S25Image.Open(original.Replace(new Dictionary<string, RgbaImage> { ["0000"] = Sample(2, 1, 1) }));
        Assert.AreEqual(original.Frame(1)!.Offset, patched.Frame(1)!.Offset);
    }
}
