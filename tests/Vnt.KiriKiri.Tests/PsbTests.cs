using System.Buffers.Binary;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.KiriKiri.Psb;
using Vnt.KiriKiri.Xp3;

namespace Vnt.KiriKiri.Tests;

[TestClass]
public sealed class PsbTests
{
    internal static PsbObject Obj(params (string Key, PsbValue Value)[] entries) =>
        new(entries.Select(e => new KeyValuePair<string, PsbValue>(e.Key, e.Value)).ToList());

    internal static PsbList List(params PsbValue[] items) => new([.. items]);

    internal static PsbString Str(string value) => new(value);

    /// <summary>A file whose name table is built from the keys used in <paramref name="root"/>.</summary>
    internal static PsbFile FileWith(PsbValue root, ushort version = 2)
    {
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        CollectKeys(root, keys);
        return new PsbFile(root, keys.ToList()) { Version = version };
    }

    private static void CollectKeys(PsbValue value, SortedSet<string> keys)
    {
        switch (value)
        {
            case PsbObject obj:
                foreach (KeyValuePair<string, PsbValue> entry in obj.Entries)
                {
                    keys.Add(entry.Key);
                    CollectKeys(entry.Value, keys);
                }

                break;
            case PsbList list:
                foreach (PsbValue item in list.Items)
                {
                    CollectKeys(item, keys);
                }

                break;
        }
    }

    private static PsbObject EveryValueType() => Obj(
        ("null", PsbNull.Instance),
        ("true", new PsbBool(true)),
        ("false", new PsbBool(false)),
        ("ints", List(new PsbInt(0), new PsbInt(1), new PsbInt(-1), new PsbInt(127), new PsbInt(128), new PsbInt(-129),
            new PsbInt(70000), new PsbInt(long.MaxValue), new PsbInt(long.MinValue))),
        ("floats", List(new PsbFloat(0), new PsbFloat(-0.0f), new PsbFloat(1.5f), new PsbDouble(Math.PI))),
        ("strings", List(Str(""), Str("ascii"), Str("日本語のテキスト\n二行目"), Str("ascii"))),
        ("array", new PsbIntArray([0, 1, 255, 256, 70000])),
        ("resource", new PsbResource(0)),
        ("compiler", new PsbCompilerMarker(0x81)),
        ("nested", List(Obj(("a", new PsbInt(1)), ("b", List())), Obj()))
    );

    private static PsbFile RoundTrip(PsbFile file) => PsbReader.Read(PsbWriter.Write(file));

    [TestMethod]
    public void RoundTrip_KeepsEveryValueType()
    {
        PsbFile file = FileWith(EveryValueType());
        file = new PsbFile(file.Root, file.Names) { Resources = [[1, 2, 3], []] };

        PsbFile back = RoundTrip(file);

        Assert.IsTrue(PsbValue.StructuralEquals(file.Root, back.Root));
        CollectionAssert.AreEqual(file.Names.ToList(), back.Names.ToList());
        Assert.AreEqual(2, back.Resources.Count);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, back.Resources[0]);
        Assert.AreEqual(2, back.Version);
    }

    [TestMethod]
    public void Writing_IsRepeatable()
    {
        PsbFile file = FileWith(EveryValueType());

        CollectionAssert.AreEqual(PsbWriter.Write(file), PsbWriter.Write(RoundTrip(file)));
    }

    [TestMethod]
    public void NameTable_DecodesWhatItEncodes()
    {
        string[] names = ["", "a", "ab", "abc", "abd", "b", "z", "名前", "名前の", "texts", "title", "selects", "\u007f"];
        PsbFile file = new(Obj(), names);

        CollectionAssert.AreEqual(names, PsbReader.Read(PsbWriter.Write(file)).Names.ToList());
    }

    [TestMethod]
    public void NameSectionFromTheFile_IsCopiedAsIs()
    {
        PsbFile original = FileWith(Obj(("b", new PsbInt(1)), ("a", new PsbInt(2))));
        byte[] section = PsbReader.Read(PsbWriter.Write(original)).NamesSection!;

        PsbFile copy = new(original.Root, original.Names) { NamesSection = section };

        CollectionAssert.AreEqual(section, PsbReader.Read(PsbWriter.Write(copy)).NamesSection);
    }

    [TestMethod]
    public void IdenticalItems_AreStoredOnce()
    {
        PsbObject big = Obj(("text", Str(new string('あ', 50))), ("values", new PsbIntArray(Enumerable.Range(0, 100).Select(i => (long)i).ToList())));
        int one = PsbWriter.Write(FileWith(List(big))).Length;
        int three = PsbWriter.Write(FileWith(List(big, big, big))).Length;

        Assert.IsTrue(three < one + 10, $"One copy: {one} bytes; three copies: {three} bytes.");
    }

    [TestMethod]
    public void Version3_HasAHeaderChecksum()
    {
        byte[] data = PsbWriter.Write(FileWith(Obj(("a", new PsbInt(1))), version: 3));

        uint stored = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(40));
        Assert.AreEqual(Adler32.Compute(data.AsSpan(8, 32)), stored);
        Assert.AreEqual(3, PsbReader.Read(data).Version);
    }

    /// <summary>Like the original tool's .pimg files: each resource 4 bytes aligned from the first, zeros between.</summary>
    [TestMethod]
    public void Resources_StartFourBytesApart()
    {
        PsbFile file = FileWith(Obj(("a", new PsbResource(0)))).WithResources([[1, 2, 3], [4], [5, 6, 7, 8, 9], [10]]);

        byte[] data = PsbWriter.Write(file);

        int offsetsAt = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(24));
        int dataAt = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(32));
        // An integer array: 0x0D and a 1-byte count, then 0x0D and 1-byte elements.
        CollectionAssert.AreEqual(new byte[] { 0x0D, 4, 0x0D, 0, 4, 8, 16 }, data[offsetsAt..(offsetsAt + 7)]);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 0, 4, 0, 0, 0, 5, 6, 7, 8, 9, 0, 0, 0, 10 }, data[dataAt..]);
        PsbFile back = RoundTrip(file);
        CollectionAssert.AreEqual(new byte[] { 5, 6, 7, 8, 9 }, back.Resources[2]);
    }

    [TestMethod]
    public void Version4_KeepsExtraResources()
    {
        PsbFile file = FileWith(Obj(("res", new PsbResource(0)), ("extra", new PsbResource(1, isExtra: true))), version: 4);
        file = new PsbFile(file.Root, file.Names) { Version = 4, Resources = [[9]], ExtraResources = [[7], [8, 8]] };

        PsbFile back = RoundTrip(file);

        Assert.IsTrue(PsbValue.StructuralEquals(file.Root, back.Root));
        Assert.AreEqual(2, back.ExtraResources.Count);
        CollectionAssert.AreEqual(new byte[] { 8, 8 }, back.ExtraResources[1]);
    }

    [TestMethod]
    public void Mdf_CompressedFilesStayCompressed()
    {
        PsbFile file = FileWith(EveryValueType());
        byte[] compressed = PsbDocument.Compress(PsbWriter.Write(file));

        PsbDocument document = PsbDocument.Load(compressed);
        byte[] saved = document.Save();

        Assert.IsTrue(document.IsCompressed);
        Assert.IsTrue(saved.AsSpan().StartsWith("mdf\0"u8));
        Assert.IsTrue(PsbValue.StructuralEquals(file.Root, PsbDocument.Load(saved).File.Root));
    }

    [TestMethod]
    public void KeysMissingFromTheNameTable_AreRefused()
    {
        var file = new PsbFile(Obj(("unknown", new PsbInt(1))), ["known"]);

        VntException error = Assert.ThrowsExactly<VntException>(() => PsbWriter.Write(file));

        StringAssert.Contains(error.Message, "'unknown' isn't in the file's name table");
    }

    [TestMethod]
    public void Reader_RejectsWhatItCantRead()
    {
        StringAssert.Contains(Assert.ThrowsExactly<VntException>(() => PsbReader.Read(new byte[64])).Message, "Not a PSB file");

        byte[] encrypted = PsbWriter.Write(FileWith(Obj()));
        encrypted[6] = 1;
        StringAssert.Contains(Assert.ThrowsExactly<VntException>(() => PsbReader.Read(encrypted)).Message, "Encrypted");

        byte[] badType = PsbWriter.Write(FileWith(Obj()));
        uint root = BinaryPrimitives.ReadUInt32LittleEndian(badType.AsSpan(36));
        badType[root] = 0x7F;
        StringAssert.Contains(Assert.ThrowsExactly<VntException>(() => PsbReader.Read(badType)).Message, "unknown value type 0x7F");
    }
}
