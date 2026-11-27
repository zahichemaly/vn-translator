using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.KiriKiri.Xp3;
using Vnt.Testing;

namespace Vnt.KiriKiri.Tests;

/// <summary>
/// cxdec (Xp3/Cxdec.cs), its key search (Xp3/CxdecKeySearch.cs) and how the engine uses them, on made-up games. The
/// real game is SINCLIENT (Games/SinclientTests.cs).
/// </summary>
[TestClass]
public sealed class CxdecTests
{
    /// <summary>SINCLIENT's orders, with a made-up mask and offset.</summary>
    private static readonly CxdecScheme Sinclient = new(0x19F, 0x111, [2, 1, 0], [1, 5, 0, 2, 4, 3], [0, 6, 3, 1, 5, 4, 7, 2]);

    /// <summary>Other orders, a mask that isn't all low bits, and an offset above the small files' sizes.</summary>
    private static readonly CxdecScheme Other = new(0xF5, 0x150, [1, 0, 2], [3, 0, 5, 1, 2, 4], [6, 2, 7, 0, 4, 1, 3, 5]);

    private static readonly KiriKiriEngine Engine = new();

    /// <summary>A made-up control block: byte i is (i × 37 + 11), after the plugin's warning.</summary>
    private static byte[] Block()
    {
        byte[] block = new byte[CxdecPlugin.ControlBlockSize];
        for (int i = 0; i < block.Length; i++)
        {
            block[i] = (byte)((i * 37) + 11);
        }

        Encoding.ASCII.GetBytes(" Encryption control block -- made up for tests").CopyTo(block, 0);
        return block;
    }

    private static CxdecPlugin Plugin(byte[]? block = null) => new("plugin/test.tpm", block ?? Block());

    /// <summary>A plugin file: other bytes, then the control block at <paramref name="offset"/>, then more bytes.</summary>
    private static byte[] PluginFile(byte[] block, int offset)
    {
        byte[] file = new byte[offset + block.Length + 300];
        new Random(5).NextBytes(file);
        block.CopyTo(file, offset);
        return file;
    }

    private static byte[] Content(int length, int seed)
    {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    private static byte[] Encrypt(CxdecCipher cipher, byte[] plain)
    {
        byte[] data = (byte[])plain.Clone();
        cipher.Apply(Adler32.Compute(plain), 0, data);
        return data;
    }

    /// <summary>
    /// A game whose plugin holds the control block and whose data.xp3 holds small, medium and large files, encrypted
    /// with the scheme unless it's null; the plain files by name.
    /// </summary>
    private static Dictionary<string, byte[]> Game(TempDirectory temp, CxdecScheme? scheme, Func<byte[], uint, byte[]>? otherCipher = null)
    {
        byte[] block = Block();
        temp.WriteFile("game/plugin/test.tpm", "");
        File.WriteAllBytes(temp.Combine("game", "plugin", "test.tpm"), PluginFile(block, 0x404));
        CxdecCipher? cipher = scheme is null ? null : new CxdecCipher(scheme, Plugin(block));

        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        for (int i = 0; i < 48; i++)
        {
            files[$"system/small{i:00}.tjs"] = Content(16 + (i * 2), i);
        }

        for (int i = 0; i < 60; i++)
        {
            files[$"scenario/medium{i:00}.ks"] = Content(400 + (i * 47), 100 + i);
        }

        files["image/large1.png"] = Content(70_000, 7);
        files["image/large2.png"] = Content(140_000, 8);

        var builder = new Xp3TestBuilder();
        foreach ((string name, byte[] plain) in files)
        {
            uint hash = Adler32.Compute(plain);
            byte[] stored = cipher is not null ? Encrypt(cipher, plain) : otherCipher?.Invoke(plain, hash) ?? plain;
            builder.Add(name, stored, segments: plain.Length > 1000 ? "rz" : "z", checksum: hash);
        }

        File.WriteAllBytes(temp.Combine("game", "data.xp3"), builder.Build());
        return files;
    }

    [TestMethod]
    public void ControlBlock_IsFoundOnAFourByteBoundary()
    {
        byte[] block = Block();

        CollectionAssert.AreEqual(block, CxdecPlugin.FindControlBlock(PluginFile(block, 0x404)));
        Assert.IsNull(CxdecPlugin.FindControlBlock(PluginFile(block, 0x405)), "GARbro looks on 4-byte boundaries only.");
        Assert.IsNull(CxdecPlugin.FindControlBlock(PluginFile(block, 0x404).AsSpan(0, 0x404 + 0xFFF)), "The whole 4 KB must be there.");
    }

    /// <summary>
    /// The programs give what the probe that found SINCLIENT's settings gives: its own port of GARbro's generator, not
    /// vnt's (dev-docs/games/sinclient.md).
    /// </summary>
    [TestMethod]
    [DataRow(0x12345678u, 0xB2B28655u, 0xB2FB57AEu)]
    [DataRow(0x9ABCDEF0u, 0xFEAE3302u, 0xFDAB11BDu)]
    [DataRow(0x00000001u, 0x57575858u, 0x57575858u)]
    [DataRow(0xFFFFFFFFu, 0x003A5FF2u, 0x002F92B2u)]
    [DataRow(0x2D36BA58u, 0x98A97CDAu, 0x995E57C3u)]
    public void Programs_GiveTheProbesAnswers(uint key, uint ret1, uint ret2)
    {
        byte[] block = new byte[CxdecPlugin.ControlBlockSize];
        for (int i = 0; i < block.Length; i++)
        {
            block[i] = (byte)((i * 37) + 11);
        }

        Assert.AreEqual((ret1, ret2), new CxdecCipher(Sinclient, new CxdecPlugin("p.tpm", block)).Run(key));
    }

    /// <summary>
    /// Each part of the file is XORed with its key's low byte, and the switch point is (hash &amp; mask) + offset. Bytes
    /// GARbro's rules give one more XOR to (two positions per key, below 64 KiB) are left out of the check.
    /// </summary>
    [TestMethod]
    public void Apply_UsesTheSecondKeyFromTheSwitchPoint()
    {
        var cipher = new CxdecCipher(Sinclient, Plugin());
        const uint hash = 0x2D36BA58;
        long boundary = (hash & 0x19F) + 0x111;
        byte[] data = new byte[1000];

        cipher.Apply(hash, 0, data);

        (uint first, uint firstPositions) = cipher.Run(hash);
        (uint second, uint secondPositions) = cipher.Run((hash >> 16) ^ hash);
        int[] special = [.. Positions(firstPositions), .. Positions(secondPositions)];
        for (int i = 0; i < data.Length; i++)
        {
            if (!special.Contains(i))
            {
                Assert.AreEqual(Key3(i < boundary ? first : second), data[i], $"byte {i}");
            }
        }

        // The low byte, or 1 instead of 0; the two positions (the second one up if they're equal).
        static byte Key3(uint ret1) => (byte)ret1 == 0 ? (byte)1 : (byte)ret1;
        static int[] Positions(uint ret2) => [(int)(ret2 >> 16), (int)(ret2 & 0xffff), (int)(ret2 & 0xffff) + 1];
    }

    [TestMethod]
    public void Apply_IsItsOwnInverse_InAnyPieces()
    {
        var cipher = new CxdecCipher(Sinclient, Plugin());
        byte[] plain = Content(200_000, 1);
        byte[] data = (byte[])plain.Clone();
        cipher.Apply(0xCAFEBABE, 0, data);
        CollectionAssert.AreNotEqual(plain, data);

        var random = new Random(2);
        for (int position = 0; position < data.Length;)
        {
            int length = Math.Min(random.Next(1, 9000), data.Length - position);
            cipher.Apply(0xCAFEBABE, position, data.AsSpan(position, length));
            position += length;
        }

        CollectionAssert.AreEqual(plain, data, "Decrypting in pieces, as the reader does, gives the file back.");
    }

    [TestMethod]
    public async Task Reader_DecryptsAndChecks_Writer_EncryptsEachFileWithItsOwnChecksum()
    {
        using var temp = new TempDirectory();
        Dictionary<string, byte[]> files = Game(temp, Sinclient);
        var cipher = new CxdecCipher(Sinclient, Plugin());
        string archive = temp.Combine("game", "data.xp3");
        (string name, byte[] plain) = files.First(f => f.Key.StartsWith("image/large2", StringComparison.Ordinal));

        using (Xp3Reader stored = Xp3Reader.Open(archive))
        {
            StringAssert.Contains(
                (await Assert.ThrowsExactlyAsync<VntException>(() => stored.ExtractAsync(stored.Xp3Entries.Single(e => e.Path == name), Stream.Null, CancellationToken.None))).Message,
                "failed its checksum");
        }

        using (Xp3Reader reader = Xp3Reader.Open(archive, cipher))
        {
            using var output = new MemoryStream();
            await reader.ExtractAsync(reader.Xp3Entries.Single(e => e.Path == name), output, CancellationToken.None);
            CollectionAssert.AreEqual(plain, output.ToArray(), "Decrypted across both segments, then checked.");
        }

        string source = temp.Combine("build", "a.ks");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        byte[] script = Content(5000, 9);
        File.WriteAllBytes(source, script);
        string patch = temp.Combine("build", "patch.xp3");
        await Xp3Writer.WriteAsync(patch, [new PackFile("a.ks", source)], cipher, CancellationToken.None);

        using Xp3Reader written = Xp3Reader.Open(patch, cipher);
        Assert.AreEqual(Adler32.Compute(script), written.Xp3Entries.Single().Checksum, "Each file keeps its own Adler-32, like the game's.");
        using var read = new MemoryStream();
        await written.ExtractAsync(written.Xp3Entries.Single(), read, CancellationToken.None);
        CollectionAssert.AreEqual(script, read.ToArray());
    }

    [TestMethod]
    public async Task KeyFile_RoundTrips_AndBelongsToItsGame()
    {
        using var temp = new TempDirectory();
        Game(temp, Sinclient);
        string project = temp.Combine("project");
        var cipher = new CxdecCipher(Sinclient, new CxdecPlugin(Path.Combine("plugin", "test.tpm"), Block()));

        await cipher.SaveAsync(project, CancellationToken.None);
        CxdecCipher loaded = CxdecCipher.Load(project)!;

        Assert.AreEqual(Path.Combine("plugin", "test.tpm"), loaded.Plugin?.Path);
        Assert.IsNull(loaded.Source, "Worked out from the plugin, not taken from GARbro's database.");
        Assert.AreEqual((Sinclient.Mask, Sinclient.Offset), (loaded.Scheme.Mask, loaded.Scheme.Offset));
        CollectionAssert.AreEqual(Sinclient.EvenBranchOrder, loaded.Scheme.EvenBranchOrder);
        Assert.AreEqual(cipher.Run(0x12345678), loaded.Run(0x12345678));
        Assert.IsNotNull(CxdecCipher.ForGame(temp.Combine("game"), project), "Its control block is the game's.");

        byte[] other = Block();
        other[100] ^= 1;
        File.WriteAllBytes(temp.Combine("game", "plugin", "test.tpm"), PluginFile(other, 0x404));
        Assert.IsNull(CxdecCipher.ForGame(temp.Combine("game"), project), "Keys of another plugin are no use.");

        File.WriteAllText(CxdecCipher.PathFor(project), "VNTC damaged");
        Assert.ThrowsExactly<VntException>(() => CxdecCipher.Load(project));
    }

    /// <summary>
    /// The search finds the mask, the offset and the orders from the archive alone. The prolog and odd orders are given,
    /// so the test searches the 8! even orders; SinclientTests searches all of them on the real game.
    /// </summary>
    [TestMethod]
    public async Task KeySearch_WorksOutTheSchemeFromTheChecksums()
    {
        using var temp = new TempDirectory();
        Game(temp, Other);
        CxdecPlugin plugin = CxdecPlugin.Find(temp.Combine("game"))!;
        var start = new CxdecOrders();
        Other.PrologOrder.Select(v => (int)v).ToArray().CopyTo(start.Prolog, 0);
        Other.OddBranchOrder.Select(v => (int)v).ToArray().CopyTo(start.Odd, 0);

        CxdecSearchResult result = await CxdecKeySearch.FindAsync(plugin, [temp.Combine("game", "data.xp3")], start, CancellationToken.None);

        Assert.IsNotNull(result.Cipher);
        Assert.AreEqual((Other.Mask, Other.Offset), (result.Cipher.Scheme.Mask, result.Cipher.Scheme.Offset));
        CollectionAssert.AreEqual(Other.EvenBranchOrder, result.Cipher.Scheme.EvenBranchOrder);
        Assert.AreEqual(110, result.CheckedFiles, "Every file was checked.");
    }

    [TestMethod]
    public async Task KeySearch_GivesUp_OnAnotherCipher()
    {
        using var temp = new TempDirectory();
        Game(temp, null, (plain, hash) => [.. plain.Select((b, i) => (byte)(b ^ (byte)(hash + (uint)(i * 7))))]);
        CxdecPlugin plugin = CxdecPlugin.Find(temp.Combine("game"))!;
        var start = new CxdecOrders();
        Other.PrologOrder.Select(v => (int)v).ToArray().CopyTo(start.Prolog, 0);
        Other.OddBranchOrder.Select(v => (int)v).ToArray().CopyTo(start.Odd, 0);

        CxdecSearchResult result = await CxdecKeySearch.FindAsync(plugin, [temp.Combine("game", "data.xp3")], start, CancellationToken.None);

        Assert.IsNull(result.Cipher);
    }

    [TestMethod]
    public async Task CheckArchiveKeys_AsksOnlyForAnEncryptedGameWithoutKeys()
    {
        using var temp = new TempDirectory();
        Game(temp, Sinclient);
        string game = temp.Combine("game");
        string project = temp.Combine("project");

        string? asked = await Engine.CheckArchiveKeysAsync(game, null, project, CancellationToken.None);
        StringAssert.Contains(asked, $"encrypted with cxdec, by {Path.Combine("plugin", "test.tpm")}");

        await new CxdecCipher(Sinclient, CxdecPlugin.Find(game)!).SaveAsync(project, CancellationToken.None);
        Assert.IsNull(await Engine.CheckArchiveKeysAsync(game, null, project, CancellationToken.None), "The project has the keys.");

        using var plain = new TempDirectory();
        Game(plain, null);
        Assert.IsNull(await Engine.CheckArchiveKeysAsync(plain.Combine("game"), null, plain.Combine("project"), CancellationToken.None), "Not encrypted.");
    }

    [TestMethod]
    public void KnownBlocks_AreGARbrosStoredOnes()
    {
        IReadOnlyList<CxdecKnownBlock> known = CxdecKnownBlocks.All;

        Assert.AreEqual(46, known.Count, "Sets of keys.");
        Assert.AreEqual(63, known.Sum(k => k.Games.Count), "Games: one developer's titles may share keys.");
        Assert.IsTrue(known.All(k => k.ControlBlock.Length == CxdecPlugin.ControlBlockSize));
        Assert.IsTrue(known.All(k => new CxdecCipher(k.Scheme, k.ControlBlock, null).Run(1) is var _), "Every scheme builds its programs.");
        CxdecKnownBlock nikuniku = known.Single(k => k.Games.Any(g => g.Title == "Shiniyuku Kimi, Yakata ni Mebuku Zouo"));
        CollectionAssert.Contains(nikuniku.Games.Single().Executables, "bug02_yakata.exe");
        Assert.AreEqual((0x17Bu, 0x35Au), (nikuniku.Scheme.Mask, nikuniku.Scheme.Offset));
    }

    /// <summary>Keys several games share are named after the game whose executable is in the folder.</summary>
    [TestMethod]
    public void SharedKeys_AreNamedAfterTheFoldersGame()
    {
        CxdecKnownBlock shared = CxdecKnownBlocks.All.First(k => k.Games.Count > 2 && k.Games.Skip(1).Any(g => g.Executables.Length > 0));
        CxdecKnownGame game = shared.Games.Skip(1).First(g => g.Executables.Length > 0);

        Assert.AreEqual(game.Title, shared.Name(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { game.Executables[0].ToUpperInvariant() }));
        Assert.AreEqual($"{shared.Games[0].Title} and {shared.Games.Count - 1} other games with the same keys", shared.Name([]));
    }

    /// <summary>
    /// A game whose plugin shows a block that isn't the real one, like Nikuniku: the keys come from GARbro's database,
    /// and the plugin's block still ties them to the game.
    /// </summary>
    [TestMethod]
    public async Task HiddenBlock_KeysComeFromGARbrosDatabase()
    {
        using var temp = new TempDirectory();
        CxdecKnownBlock known = CxdecKnownBlocks.All.Where(k => k.Games.Count == 1).Skip(3).First();
        Dictionary<string, byte[]> files = Game(temp, null, (plain, hash) =>
        {
            byte[] data = (byte[])plain.Clone();
            new CxdecCipher(known.Scheme, known.ControlBlock, null).Apply(hash, 0, data);
            return data;
        });
        string game = temp.Combine("game");
        string project = temp.Combine("project");

        StringAssert.Contains(await Engine.CheckArchiveKeysAsync(game, null, project, CancellationToken.None), "encrypted with cxdec");
        string found = await Engine.FindArchiveKeysAsync(game, null, project, CancellationToken.None);

        StringAssert.Contains(found, $"Found the keys in GARbro's database ({known.Games[0].Title}) and checked them on 110 files");
        CxdecCipher cipher = CxdecCipher.ForGame(game, project)!;
        Assert.AreEqual(known.Games[0].Title, cipher.Source);
        CollectionAssert.AreEqual(Block(), cipher.Plugin!.ControlBlock, "The plugin's own block is kept, to tell the game apart.");
        using IArchiveReader reader = Engine.Archive!.Open(Path.Combine(game, "data.xp3"), project);
        using var output = new MemoryStream();
        await reader.ExtractAsync(reader.Entries.Single(e => e.Path == "image/large2.png"), output, CancellationToken.None);
        CollectionAssert.AreEqual(files["image/large2.png"], output.ToArray());
    }

    /// <summary>A game whose plugin has no control block at all is recognized by the database's keys.</summary>
    [TestMethod]
    public async Task NoBlockInThePlugin_KnownGame_IsStillAskedAbout()
    {
        using var temp = new TempDirectory();
        CxdecKnownBlock known = CxdecKnownBlocks.All[0];
        Game(temp, null, (plain, hash) =>
        {
            byte[] data = (byte[])plain.Clone();
            new CxdecCipher(known.Scheme, known.ControlBlock, null).Apply(hash, 0, data);
            return data;
        });
        File.Delete(temp.Combine("game", "plugin", "test.tpm"));
        string game = temp.Combine("game");
        string project = temp.Combine("project");

        StringAssert.Contains(await Engine.CheckArchiveKeysAsync(game, null, project, CancellationToken.None), "The game's archives are encrypted with cxdec. ");
        await Engine.FindArchiveKeysAsync(game, null, project, CancellationToken.None);
        CxdecCipher cipher = CxdecCipher.ForGame(game, project)!;
        Assert.IsNull(cipher.Plugin);
        Assert.AreEqual(known.Name([]), CxdecCipher.Load(project)!.Source, "Saved and read back without a plugin.");
    }

    /// <summary>With the project's keys, the archives are read decrypted and the patch is encrypted to match.</summary>
    [TestMethod]
    public async Task ProjectWithKeys_ReadsTheGame_AndEncryptsThePatch()
    {
        using var temp = new TempDirectory();
        Dictionary<string, byte[]> files = Game(temp, Sinclient);
        string game = temp.Combine("game");
        string project = temp.Combine("project");
        CxdecCipher cipher = new(Sinclient, CxdecPlugin.Find(game)!);
        await cipher.SaveAsync(project, CancellationToken.None);
        temp.WriteFile("project/keys/xp3-patch.key", "a key learned from extracted files earlier");

        using (IArchiveReader reader = Engine.Archive!.Open(Path.Combine(game, "data.xp3"), project))
        {
            ArchiveEntry entry = reader.Entries.Single(e => e.Path == "scenario/medium00.ks");
            using var output = new MemoryStream();
            await reader.ExtractAsync(entry, output, CancellationToken.None);
            CollectionAssert.AreEqual(files["scenario/medium00.ks"], output.ToArray());
        }

        PatchEncryptionResult? learned = await Engine.LearnPatchEncryptionAsync(game, null, null, project, CancellationToken.None);
        Assert.IsTrue(learned?.Ready);
        Assert.IsFalse(File.Exists(Xp3PatchKey.PathFor(project)), "The cxdec keys replace a learned key.");

        string source = temp.WriteFile("build/a.ks", "translated");
        ArchiveBuildResult built = await Engine.Archive!.BuildAsync(
            temp.Combine("build", "patch.xp3"), [new PackFile("a.ks", source)], null, project, CancellationToken.None);
        StringAssert.Contains(built.Encryption, $"the cxdec keys of {Path.Combine("plugin", "test.tpm")}");
        using Xp3Reader patch = Xp3Reader.Open(temp.Combine("build", "patch.xp3"), cipher);
        using var read = new MemoryStream();
        await patch.ExtractAsync(patch.Xp3Entries.Single(), read, CancellationToken.None);
        Assert.AreEqual("translated", Encoding.UTF8.GetString(read.ToArray()));
    }
}
