using System.Buffers.Binary;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.KiriKiri.Xp3;
using Vnt.Testing;

namespace Vnt.KiriKiri.Tests;

[TestClass]
public sealed class Xp3Tests
{
    private static byte[] Bytes(int length, int seed)
    {
        var random = new Random(seed);
        byte[] bytes = new byte[length];
        random.NextBytes(bytes);
        return bytes;
    }

    private static async Task<byte[]> ExtractAsync(Xp3Reader reader, string path)
    {
        using var output = new MemoryStream();
        await reader.ExtractAsync(reader.Xp3Entries.Single(e => e.Path == path), output, CancellationToken.None);
        return output.ToArray();
    }

    private static string WriteArchive(TempDirectory temp, Xp3TestBuilder builder)
    {
        string path = temp.Combine("test.xp3");
        File.WriteAllBytes(path, builder.Build());
        return path;
    }

    [TestMethod]
    public async Task Writer_OutputReadsBackIdentically()
    {
        using var temp = new TempDirectory();
        var files = new Dictionary<string, byte[]>
        {
            ["AppConfig.tjs"] = Encoding.UTF8.GetBytes("global.ENV_GameName = \"test\";\n"),
            ["1_01.ks.scn"] = Bytes(200_000, 1),
            ["empty.txt"] = [],
            ["voice.ogg"] = Bytes(5_000, 2),
            ["いろは１_info.txt"] = Encoding.Unicode.GetBytes("日本語の名前"),
        };
        var packFiles = files.Select(f => new PackFile(f.Key, temp.WriteFile(Guid.NewGuid().ToString("N"), ""))).ToList();
        foreach (PackFile file in packFiles)
        {
            File.WriteAllBytes(file.SourcePath, files[file.EntryPath]);
        }

        string archive = temp.Combine("patch2.xp3");
        await Xp3Writer.WriteAsync(archive, packFiles, CancellationToken.None);

        using Xp3Reader reader = Xp3Reader.Open(archive);
        Assert.AreEqual(1, reader.HeaderVersion);
        Assert.IsFalse(reader.IndexCompressed);
        CollectionAssert.AreEqual(files.Keys.ToList(), reader.Xp3Entries.Select(e => e.Path).ToList());
        foreach ((string path, byte[] content) in files)
        {
            Xp3Entry entry = reader.Xp3Entries.Single(e => e.Path == path);
            Assert.AreEqual(content.Length, entry.Size);
            Assert.AreEqual(0u, entry.Checksum, "Like Xp3Pack, checksums are 0 so version.dll skips decryption.");
            Assert.AreEqual(0u, entry.Flags);
            CollectionAssert.AreEqual(content, await ExtractAsync(reader, path), path);
        }

        Assert.IsFalse(reader.Xp3Entries.Single(e => e.Path == "voice.ogg").Segments[0].IsCompressed, "Media is stored as-is.");
        Assert.IsTrue(reader.Xp3Entries.Single(e => e.Path == "1_01.ks.scn").Segments[0].IsCompressed);
        Assert.IsFalse(File.Exists(archive + ".tmp"));
    }

    [TestMethod]
    public async Task Writer_UsesBackslashFreeNames()
    {
        using var temp = new TempDirectory();
        string source = temp.WriteFile("source.ks", "text");
        string archive = temp.Combine("out.xp3");

        await Xp3Writer.WriteAsync(archive, [new PackFile(@"folder\file.ks", source)], CancellationToken.None);

        using Xp3Reader reader = Xp3Reader.Open(archive);
        Assert.AreEqual("folder/file.ks", reader.Xp3Entries.Single().Path);
    }

    [TestMethod]
    public async Task Reader_HandlesVersion2HeadersCompressedIndexesAndSplitFiles()
    {
        using var temp = new TempDirectory();
        byte[] split = Bytes(50_000, 3);
        var builder = new Xp3TestBuilder { HeaderVersion = 2, CompressIndex = true }
            .Add("scn/a.ks.scn", split, segments: "rzr", flags: 0x80000000, extraChunks: "time")
            .Add("b.tjs", Encoding.UTF8.GetBytes("var x = 1;"), segments: "z");
        builder.TopLevelChunks.Add("eliF");

        using Xp3Reader reader = Xp3Reader.Open(WriteArchive(temp, builder));

        Assert.AreEqual(2, reader.HeaderVersion);
        Assert.IsTrue(reader.IndexCompressed);
        Xp3Entry entry = reader.Xp3Entries[0];
        Assert.AreEqual(3, entry.Segments.Count);
        Assert.IsTrue(entry.IsProtected);
        CollectionAssert.AreEqual(new[] { "time" }, entry.ExtraChunks.ToList());
        Assert.AreEqual(1, reader.OtherChunks["eliF"]);
        CollectionAssert.AreEqual(split, await ExtractAsync(reader, "scn/a.ks.scn"));
        Assert.AreEqual("var x = 1;", Encoding.UTF8.GetString(await ExtractAsync(reader, "b.tjs")));
    }

    [TestMethod]
    public async Task Reader_HandlesVersion1HeadersAndPlainIndexes()
    {
        using var temp = new TempDirectory();
        var builder = new Xp3TestBuilder { HeaderVersion = 1, CompressIndex = false }.Add("a.ks", [1, 2, 3]);

        using Xp3Reader reader = Xp3Reader.Open(WriteArchive(temp, builder));

        Assert.AreEqual(1, reader.HeaderVersion);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, await ExtractAsync(reader, "a.ks"));
    }

    [TestMethod]
    public async Task Reader_RejectsWrongChecksumsButSkipsZeroChecksums()
    {
        using var temp = new TempDirectory();
        var builder = new Xp3TestBuilder()
            .Add("wrong.ks", [1, 2, 3], checksum: 12345)
            .Add("unset.ks", [4, 5, 6], checksum: 0);

        using Xp3Reader reader = Xp3Reader.Open(WriteArchive(temp, builder));

        VntException error = await Assert.ThrowsExactlyAsync<VntException>(() => ExtractAsync(reader, "wrong.ks"));
        StringAssert.Contains(error.Message, "failed its checksum");
        CollectionAssert.AreEqual(new byte[] { 4, 5, 6 }, await ExtractAsync(reader, "unset.ks"));
    }

    [TestMethod]
    public void Reader_RejectsFilesThatArentXp3()
    {
        using var temp = new TempDirectory();
        string path = temp.WriteFile("fake.xp3", "This is just text, not an archive.");

        VntException error = Assert.ThrowsExactly<VntException>(() => Xp3Reader.Open(path));

        StringAssert.Contains(error.Message, "isn't an XP3 archive");
    }

    [TestMethod]
    public void Reader_RejectsTruncatedArchives()
    {
        using var temp = new TempDirectory();
        byte[] archive = new Xp3TestBuilder { CompressIndex = false }.Add("a.ks", Bytes(1000, 4)).Build();
        string path = temp.Combine("truncated.xp3");
        File.WriteAllBytes(path, archive[..^40]);

        VntException error = Assert.ThrowsExactly<VntException>(() => Xp3Reader.Open(path));

        StringAssert.Contains(error.Message, "damaged");
    }

    [TestMethod]
    public async Task Reader_ReportsUndecompressableData()
    {
        using var temp = new TempDirectory();
        byte[] archive = new Xp3TestBuilder().Add("a.ks", Bytes(1000, 5), segments: "z").Build();
        int dataStart = 0x17 + 17;
        for (int i = dataStart + 2; i < dataStart + 40; i++)
        {
            archive[i] ^= 0x5A; // Scramble the compressed data, like an encrypted archive.
        }

        string path = temp.Combine("scrambled.xp3");
        File.WriteAllBytes(path, archive);
        using Xp3Reader reader = Xp3Reader.Open(path);

        VntException error = await Assert.ThrowsExactlyAsync<VntException>(() => ExtractAsync(reader, "a.ks"));

        Assert.IsTrue(
            error.Message.Contains("can't be decompressed", StringComparison.Ordinal)
            || error.Message.Contains("failed its checksum", StringComparison.Ordinal),
            error.Message);
    }

    [TestMethod]
    public void Adler32_MatchesKnownValues()
    {
        Assert.AreEqual(0x00000001u, Adler32.Compute([]));
        Assert.AreEqual(0x11E60398u, Adler32.Compute("Wikipedia"u8));
        byte[] large = Bytes(100_000, 6);
        Assert.AreEqual(Adler32.Compute(large), Adler32.Update(Adler32.Update(Adler32.Initial, large.AsSpan(0, 33_333)), large.AsSpan(33_333)));
    }

    [TestMethod]
    public void WrittenHeader_PointsAtAPlainIndex()
    {
        using var temp = new TempDirectory();
        string source = temp.WriteFile("a.ks", "a");
        string archive = temp.Combine("a.xp3");
        Xp3Writer.WriteAsync(archive, [new PackFile("a.ks", source)], CancellationToken.None).GetAwaiter().GetResult();

        byte[] bytes = File.ReadAllBytes(archive);
        long indexOffset = BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(11));
        Assert.AreEqual(0, bytes[indexOffset], "Index flag 0: stored without compression, like Xp3Pack.");
        Assert.AreEqual(bytes.Length, indexOffset + 9 + BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan((int)indexOffset + 1)));
    }
}
