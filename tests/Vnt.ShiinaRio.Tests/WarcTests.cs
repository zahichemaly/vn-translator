using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.ShiinaRio.Warc;
using Vnt.Testing;

namespace Vnt.ShiinaRio.Tests;

[TestClass]
public sealed class WarcTests
{
    /// <summary>The test game's index buffer: 32-byte names, 16,384 rows.</summary>
    private const uint IndexBuffer = 0x38 * 16384;

    /// <summary>
    /// Known answers from the independent Python probe (.claude/skills/new-game-bringup/scripts/warc_index.py),
    /// whose decryption reads every index of the test game. Two inputs cover both signs of the second byte.
    /// </summary>
    [TestMethod]
    [DataRow(7, 3,
        "030ad37d70770607dc4a9132200be117137c3496b0c69fb491a399c59478478f",
        "743e3178d1e504323a7bc7fb07a707d4575351bf2e49d18c030a11181f262d34",
        "484ffc21c8a5a48c9c934327317188930f1bf3ed57769783ef37ee6c7418cf62")]
    [DataRow(131, 6,
        "0689ec308c676efc5a01e877ad5f1c25eba741dd1e1def3ee4edeca9866d2b9b",
        null,
        "a01e71b44a672cc5601e898fcdc75ec65e47cb8c46c3be66ec8549075a42ab01")]
    public void KeyCipher_MatchesTheProbe(int step, int start, string first32, string? at1000, string sha256)
    {
        byte[] plain = Enumerable.Range(0, 1100).Select(i => (byte)(i * step + start)).ToArray();
        byte[] data = plain.ToArray();

        WarcKeyCipher.Encrypt(data, IndexBuffer);

        Assert.AreEqual(first32, Convert.ToHexStringLower(data, 0, 32));
        if (at1000 is not null)
        {
            Assert.AreEqual(at1000, Convert.ToHexStringLower(data, 1000, 32));
        }

        Assert.AreEqual(sha256, Convert.ToHexStringLower(SHA256.HashData(data)));
        CollectionAssert.AreEqual(plain[1024..], data[1024..], "Only the first 1 KB is encrypted.");
        WarcKeyCipher.Decrypt(data, IndexBuffer);
        CollectionAssert.AreEqual(plain, data);
    }

    [TestMethod]
    [DataRow(3u)]
    [DataRow(100u)]
    [DataRow(1024u)]
    [DataRow(5000u)]
    [DataRow(IndexBuffer)]
    public void KeyCipher_RoundTrips(uint seed)
    {
        var random = new Random((int)seed);
        byte[] plain = new byte[Math.Min(seed, 2000u)];
        random.NextBytes(plain);
        byte[] data = plain.ToArray();

        WarcKeyCipher.Encrypt(data, seed);
        WarcKeyCipher.Decrypt(data, seed);

        CollectionAssert.AreEqual(plain, data);
    }

    [TestMethod]
    public void KeyCipher_DependsOnlyOnEarlierBytes()
    {
        // The engine decrypts its whole index buffer, past the end of the stored index; a shorter span must give
        // the same bytes as the full buffer would.
        byte[] full = new byte[2000];
        new Random(5).NextBytes(full);
        byte[] shortened = full[..300];

        WarcKeyCipher.Decrypt(full, IndexBuffer);
        WarcKeyCipher.Decrypt(shortened, IndexBuffer);

        CollectionAssert.AreEqual(full[..300], shortened);
    }

    [TestMethod]
    [DataRow(0x20, 16384)]
    [DataRow(0x20, 8192)]
    [DataRow(0x10, 8192)]
    public void Index_IsReadInEachLayout(int nameSize, int maxRows)
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("test.war");
        new WarcTestBuilder()
            .AddStored("A.TXT", "abc"u8.ToArray())
            .AddStored("B.BIN", new byte[300])
            .Write(path, new WarcIndexLayout(nameSize, maxRows));

        using WarcReader reader = WarcReader.Open(path);

        Assert.AreEqual(new WarcIndexLayout(nameSize, maxRows), reader.Index.Layout);
        CollectionAssert.AreEqual(new[] { "A.TXT", "B.BIN" }, reader.Entries.Select(e => e.Path).ToArray());
        CollectionAssert.AreEqual(WarcTestBuilder.IndexHeader, reader.Index.Header);
        Assert.AreEqual(300, reader.Entries[1].Size);
    }

    [TestMethod]
    public async Task Extract_ReadsStoredAndYpkEntries()
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("test.war");
        byte[] text = RioText.ShiftJis.GetBytes(string.Concat(Enumerable.Repeat("【名前】\r\n「テキスト」\r\n", 50)));
        new WarcTestBuilder()
            .AddStored("RAW.TXT", "tiny"u8.ToArray())
            .AddYpk("MASKED.TXT", text, masked: true)
            .AddYpk("PLAIN.TXT", text, masked: false)
            .Write(path);

        using WarcReader reader = WarcReader.Open(path);

        CollectionAssert.AreEqual("tiny"u8.ToArray(), await ExtractAsync(reader, "RAW.TXT"));
        CollectionAssert.AreEqual(text, await ExtractAsync(reader, "MASKED.TXT"));
        CollectionAssert.AreEqual(text, await ExtractAsync(reader, "PLAIN.TXT"));
    }

    [TestMethod]
    public async Task Extract_RefusesEncryptedEntries_PointingToGarbro()
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("test.war");
        new WarcTestBuilder()
            .Add("SECRET.TXT", new byte[64], 64, 0x80000003)
            .Add("TABLE.BIN", new byte[64], 64, 0x40000003)
            .Write(path);

        using WarcReader reader = WarcReader.Open(path);

        foreach (string name in new[] { "SECRET.TXT", "TABLE.BIN" })
        {
            VntException error = await Assert.ThrowsExactlyAsync<VntException>(() => ExtractAsync(reader, name));
            StringAssert.Contains(error.Message, "GARbro");
            StringAssert.Contains(error.Message, "--from-folder");
        }
    }

    [TestMethod]
    public async Task Extract_RefusesCompressionItCantRead()
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("test.war");
        byte[] yh1 = new byte[16];
        uint tag = (WarcFormat.TagYh1 ^ (32u ^ WarcFormat.TagKey)) & 0xFFFFFF;
        BitConverter.TryWriteBytes(yh1, tag);
        BitConverter.TryWriteBytes(yh1.AsSpan(4), 32u);
        new WarcTestBuilder().Add("HUFF.BIN", yh1, 32, 0x2).Write(path);

        using WarcReader reader = WarcReader.Open(path);

        VntException error = await Assert.ThrowsExactlyAsync<VntException>(() => ExtractAsync(reader, "HUFF.BIN"));
        StringAssert.Contains(error.Message, "YH1");
    }

    [TestMethod]
    public void Entries_SkipLeftoverRowsAndRepeatedNames()
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("test.war");
        byte[] leftover = RioText.ShiftJis.GetBytes("OP003.TXT");
        leftover[0] = 0xC3; // a half-width katakana in place of the first letter, as in the test game
        new WarcTestBuilder()
            .AddStored("OP003.TXT", "first"u8.ToArray())
            .AddRaw(leftover, "old"u8.ToArray(), 3, 0x2)
            .AddStored("OP003.TXT", "second"u8.ToArray())
            .Write(path);

        using WarcReader reader = WarcReader.Open(path);

        Assert.AreEqual(3, reader.Index.Rows.Count);
        Assert.IsTrue(reader.Index.Rows[1].IsLeftover);
        Assert.AreEqual(1, reader.Entries.Count);
        Assert.AreEqual(5, reader.Entries[0].Size, "The first row with a name counts.");
    }

    [TestMethod]
    public void Open_ExplainsOtherVersionsAndDamage()
    {
        using var temp = new TempDirectory();
        string older = temp.Combine("older.war");
        new WarcTestBuilder().AddStored("A.TXT", [1, 2, 3]).Write(older, magic: "WARC 1.6");
        string notWarc = temp.WriteFile("other.war", "not an archive");
        string damaged = temp.Combine("damaged.war");
        new WarcTestBuilder().AddStored("A.TXT", [1, 2, 3]).Write(damaged);
        byte[] bytes = File.ReadAllBytes(damaged);
        bytes[^5] ^= 0xFF;
        File.WriteAllBytes(damaged, bytes);

        StringAssert.Contains(Assert.ThrowsExactly<VntException>(() => WarcReader.Open(older)).Message, "WARC 1.6");
        StringAssert.Contains(Assert.ThrowsExactly<VntException>(() => WarcReader.Open(notWarc)).Message, "isn't a WARC archive");
        StringAssert.Contains(Assert.ThrowsExactly<VntException>(() => WarcReader.Open(damaged)).Message, "index can't be read");
        Assert.IsFalse(WarcReader.IsWarc(notWarc));
        Assert.IsTrue(WarcReader.IsWarc(older));
    }

    [TestMethod]
    public async Task Writer_ReplacesTheGivenFiles_AndKeepsEverythingElseAsItWas()
    {
        using var temp = new TempDirectory();
        string original = temp.Combine("G_T.WAR");
        byte[] leftover = RioText.ShiftJis.GetBytes("OP001.TXT");
        leftover[0] = 0xC9;
        new WarcTestBuilder()
            .AddYpk("OP001.TXT", RioText.ShiftJis.GetBytes("【名前】\r\n「古い」\r\n"), masked: true)
            .AddRaw(leftover, "older"u8.ToArray(), 5, 0x80000003)
            .Add("OP002.TXT", new byte[40], 40, 0x80000003)
            .AddStored("OP003.TXT", "x"u8.ToArray())
            .Write(original);
        string replacement = temp.Combine("OP001.TXT");
        byte[] newText = RioText.ShiftJis.GetBytes("【Name】\r\n\"New.\"\r\n");
        File.WriteAllBytes(replacement, newText);
        string patch = temp.Combine("build", "G_T.WAR");

        await new WarcArchiveFormat().BuildAsync(patch, [new PackFile("op001.txt", replacement)], original, temp.Root, CancellationToken.None);

        using WarcReader before = WarcReader.Open(original);
        using WarcReader after = WarcReader.Open(patch);
        CollectionAssert.AreEqual(before.Index.Header, after.Index.Header);
        Assert.AreEqual(before.Index.Layout, after.Index.Layout);
        Assert.AreEqual(4, after.Index.Rows.Count, "Leftover rows stay.");
        for (int i = 1; i < 4; i++)
        {
            await AssertSameEntryAsync(before, after, i);
        }

        WarcRow row = after.Index.Rows[0];
        Assert.AreEqual(0x3u, row.Flags, "Stored with zlib, not encrypted.");
        Assert.AreEqual(before.Index.Rows[0].FileTime, row.FileTime);
        CollectionAssert.AreEqual(newText, await ExtractAsync(after, "OP001.TXT"));
    }

    [TestMethod]
    public async Task Writer_WithNoFiles_KeepsEveryEntry_AndRefusesFilesTheArchiveLacks()
    {
        using var temp = new TempDirectory();
        string original = temp.Combine("G_T.WAR");
        new WarcTestBuilder().AddStored("A.TXT", [1, 2]).Add("B.TXT", new byte[40], 40, 0x80000003).Write(original);
        string copy = temp.Combine("copy.war");
        string extra = temp.WriteFile("NEW.TXT", "new");

        await new WarcArchiveFormat().BuildAsync(copy, [], original, temp.Root, CancellationToken.None);

        using (WarcReader before = WarcReader.Open(original))
        using (WarcReader after = WarcReader.Open(copy))
        {
            await AssertSameEntryAsync(before, after, 0);
            await AssertSameEntryAsync(before, after, 1);
        }

        VntException error = await Assert.ThrowsExactlyAsync<VntException>(() =>
            new WarcArchiveFormat().BuildAsync(temp.Combine("x.war"), [new PackFile("NEW.TXT", extra)], original, temp.Root, CancellationToken.None));
        StringAssert.Contains(error.Message, "NEW.TXT isn't in G_T.WAR");
    }

    /// <summary>Row <paramref name="i"/> is the same in both, and so are its stored bytes.</summary>
    internal static async Task AssertSameEntryAsync(WarcReader before, WarcReader after, int i)
    {
        WarcRow a = before.Index.Rows[i];
        WarcRow b = after.Index.Rows[i];
        CollectionAssert.AreEqual(a.RawName, b.RawName, a.Name);
        Assert.AreEqual((a.Offset, a.StoredSize, a.UnpackedSize, a.FileTime, a.Flags), (b.Offset, b.StoredSize, b.UnpackedSize, b.FileTime, b.Flags), a.Name);
        CollectionAssert.AreEqual(await before.ReadStoredAsync(a, CancellationToken.None), await after.ReadStoredAsync(b, CancellationToken.None), a.Name);
    }

    private static async Task<byte[]> ExtractAsync(WarcReader reader, string name)
    {
        using var output = new MemoryStream();
        await reader.ExtractAsync(reader.Entries.Single(e => e.Path == name), output, CancellationToken.None);
        return output.ToArray();
    }
}
