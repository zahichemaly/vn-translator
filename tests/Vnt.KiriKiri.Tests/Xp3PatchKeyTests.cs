using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.KiriKiri.Xp3;
using Vnt.Testing;

namespace Vnt.KiriKiri.Tests;

[TestClass]
public sealed class Xp3PatchKeyTests
{
    private readonly KiriKiriEngine _engine = new();

    /// <summary>
    /// A toy decryption shaped like cxdec: the file is split at an offset chosen by its hash, each part is XORed with
    /// one byte, and one byte per part is XORed differently. Like KiriKiri's, it sees only the hash and the position.
    /// </summary>
    private static byte KeyByte(uint hash, long offset)
    {
        long split = (hash & 0xFF) + 100;
        uint key = offset < split ? hash : hash ^ (hash >> 16);
        byte value = (byte)((key * 31) + 7);
        return offset == (key & 0x3FF) ? (byte)(value ^ 0x5A) : value;
    }

    private static byte[] Crypt(byte[] data, uint hash) => data.Select((b, i) => (byte)(b ^ KeyByte(hash, i))).ToArray();

    private static byte[] Content(int length, int seed) => Enumerable.Range(0, length).Select(i => (byte)((i * seed) + (i >> 3))).ToArray();

    /// <summary>A game whose data.xp3 holds the given files, encrypted with the toy scheme unless told otherwise.</summary>
    private static string Game(TempDirectory temp, bool encrypted, params (string Name, byte[] Plain)[] files)
    {
        var builder = new Xp3TestBuilder();
        foreach ((string name, byte[] plain) in files)
        {
            uint hash = Adler32.Compute(plain);
            builder.Add(name, encrypted ? Crypt(plain, hash) : plain, segments: "rz", checksum: hash);
        }

        string game = temp.Combine("game");
        Directory.CreateDirectory(game);
        File.WriteAllBytes(Path.Combine(game, "data.xp3"), builder.Build());
        return game;
    }

    private static void Extract(TempDirectory temp, string relativePath, byte[] data)
    {
        string path = temp.Combine("extracted", relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
    }

    [TestMethod]
    public async Task EncryptedGame_GetsAPatchItsOwnDecryptionTurnsBackIntoThePlainFiles()
    {
        using var temp = new TempDirectory();
        byte[] big = Content(5000, 7), script = Content(900, 13);
        string game = Game(temp, encrypted: true, ("image/big.bin", big), ("scn/a.scn", script));
        Extract(temp, "image/big.bin", big);
        Extract(temp, "scn/a.scn", script);
        Extract(temp, "copies/big.bin", Content(5000, 3)); // Same name and size, but not the original.
        string project = temp.Combine("project");

        PatchEncryptionResult? learned = await _engine.LearnPatchEncryptionAsync(
            game, null, temp.Combine("extracted"), project, CancellationToken.None);

        Assert.IsNotNull(learned);
        Assert.IsTrue(learned.Ready);
        StringAssert.Contains(learned.Message, "image/big.bin", "The largest original is the donor.");
        Xp3PatchKey key = Xp3PatchKey.Load(project)!;
        Assert.AreEqual(Adler32.Compute(big), key.Hash);
        Assert.AreEqual(5000, key.KeyStream.Length);

        // Build a patch with a changed script, then decrypt it the way the game does: with the stored hash.
        byte[] patched = Content(1200, 17);
        string source = temp.WriteFile("build/a.scn", "");
        File.WriteAllBytes(source, patched);
        string patch = temp.Combine("build", "patch.xp3");
        ArchiveBuildResult built = await _engine.Archive!.BuildAsync(patch, [new PackFile("a.scn", source)], null, project, CancellationToken.None);

        StringAssert.Contains(built.Encryption, "image/big.bin");
        using Xp3Reader reader = Xp3Reader.Open(patch);
        Xp3Entry entry = reader.Xp3Entries.Single();
        Assert.AreEqual(key.Hash, entry.Checksum, "Patched files carry the donor's hash.");
        using var stored = new MemoryStream();
        await reader.ExtractUncheckedAsync(entry, stored, CancellationToken.None);
        CollectionAssert.AreEqual(patched, Crypt(stored.ToArray(), entry.Checksum));
    }

    [TestMethod]
    public async Task UnencryptedGame_NeedsNoKey()
    {
        using var temp = new TempDirectory();
        byte[] big = Content(5000, 7);
        string game = Game(temp, encrypted: false, ("image/big.bin", big));
        Extract(temp, "image/big.bin", big);
        string project = temp.Combine("project");
        temp.WriteFile("project/keys/xp3-patch.key", "left from an earlier unpack");

        Assert.IsNull(await _engine.LearnPatchEncryptionAsync(game, null, temp.Combine("extracted"), project, CancellationToken.None));
        Assert.IsNull(Xp3PatchKey.Load(project), "A stale key is removed.");
    }

    [TestMethod]
    public async Task EncryptedGame_WithoutAnExtractedOriginal_SaysSo()
    {
        using var temp = new TempDirectory();
        string game = Game(temp, encrypted: true, ("image/big.bin", Content(5000, 7)), ("scn/a.scn", Content(900, 13)));
        Extract(temp, "scn/a.scn", Content(900, 5)); // A translated copy only.

        PatchEncryptionResult? learned = await _engine.LearnPatchEncryptionAsync(
            game, null, temp.Combine("extracted"), temp.Combine("project"), CancellationToken.None);

        Assert.IsNotNull(learned);
        Assert.IsFalse(learned.Ready);
        StringAssert.Contains(learned.Message, "version.dll");
        Assert.IsNull(Xp3PatchKey.Load(temp.Combine("project")));
    }

    [TestMethod]
    public async Task KeyFile_RoundTripsAndRejectsDamage()
    {
        using var temp = new TempDirectory();
        var key = new Xp3PatchKey(0xE4774874, "sysscn/フォント.otf", Content(70_000, 9));

        await key.SaveAsync(temp.Root, CancellationToken.None);
        Xp3PatchKey loaded = Xp3PatchKey.Load(temp.Root)!;

        Assert.AreEqual(key.Hash, loaded.Hash);
        Assert.AreEqual(key.Donor, loaded.Donor);
        CollectionAssert.AreEqual(key.KeyStream, loaded.KeyStream);

        File.WriteAllText(Xp3PatchKey.PathFor(temp.Root), "VNTK damaged");
        Assert.ThrowsExactly<VntException>(() => Xp3PatchKey.Load(temp.Root));
    }

    [TestMethod]
    public void FilesLargerThanTheKeyStream_AreRefused()
    {
        var key = new Xp3PatchKey(1, "image/small.bin", new byte[10]);

        StringAssert.Contains(Assert.ThrowsExactly<VntException>(() => key.Apply(new byte[11], "a.scn")).Message, "larger than the key stream");
    }
}
