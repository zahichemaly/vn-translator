using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.ShiinaRio.Warc;
using Vnt.Testing;

namespace Vnt.ShiinaRio.Tests;

/// <summary>
/// vnt's list of known games (imported from GARbro's database), the extra steps of engine 2.49 and later, and the
/// decode table. The real thing is checked on Libra and NUKITASHI by <see cref="LibraTests"/> and
/// <see cref="NukitashiTests"/>.
/// </summary>
[TestClass]
public sealed class KnownSchemesTests
{
    private const uint Seed = 0xB22133D9;

    private static byte[] Data() => [.. Enumerable.Range(0, 0x500).Select(i => (byte)(i * 7 + 3))];

    private static byte[] Table() => [.. Enumerable.Range(0, 3266).Select(i => (byte)(i * 31 + 5))];

    private static byte[] DecodeTable() => [.. Enumerable.Range(0, 0x2000).Select(i => (byte)(i * 13 + 1))];

    private static WarcExtraStep Step(string variant, int encryptedSize) =>
        new(variant, Seed, Table(), encryptedSize, WarcExtraStep.DefaultMinLength, 0x204);

    /// <summary>
    /// Known answers from an independent Python implementation of GARbro's description
    /// (.claude/skills/new-game-bringup/scripts/warc_extra_vectors.py), on the same synthetic inputs.
    /// </summary>
    [TestMethod]
    [DataRow("ShojoMamaCrypt", 0xFF, "7a8232bbe84e1fbc8711293ac73f814b0bf01b0012666d66f3feed6e98345acf")]
    [DataRow("YuruPlusCrypt", 0x100, "5ce7e64b456f4c271fa61b224e418e1d5dff7dbd0cd3b4a6729f4588b6d86ac5")]
    [DataRow("TestamentCrypt", 0xFF, "fdbf5bd4f354af775be41961d58821c17972ef17e9c7f7671610ebe431173d0c")]
    [DataRow("MakiFesCrypt", 0x100, "c0e52d45093a556cac06eea212b3773446cb0fd0aca26f9afa8566ade6b706be")]
    [DataRow("KeyAdlerCrypt", 0x100, "3af2272f0567f046da1578199bcdd9de61feff2700a34cc26af433b47af053b7")]
    public void ExtraSteps_MatchTheProbe(string variant, int encryptedSize, string sha256)
    {
        WarcExtraStep step = Step(variant, encryptedSize);
        byte[] data = Data();

        step.BeforeUnpacking(data);

        Assert.IsTrue(step.IsSupported);
        Assert.AreEqual(sha256, Convert.ToHexStringLower(SHA256.HashData(data)));
        step.BeforeUnpacking(data);
        CollectionAssert.AreEqual(Data(), data, "Each step is its own inverse.");
    }

    [TestMethod]
    public void SeedAfterUnpacking_AndTheDecodeTable_MatchTheProbe()
    {
        byte[] afterUnpacking = Data();
        byte[] decoded = Data();
        byte[] small = Data()[..0x3FF];

        Step("YuruPlusCrypt", 0x100).AfterUnpacking(afterUnpacking);
        WarcDecodeTable.Apply(decoded, DecodeTable());
        Step("YuruPlusCrypt", 0x100).AfterUnpacking(small);
        WarcDecodeTable.Apply(small, DecodeTable());

        Assert.AreEqual("c682888ff90add283d1bcf5dbeca4873e8ff4b4ba95f536e25a6e26f32842294", Convert.ToHexStringLower(SHA256.HashData(afterUnpacking)));
        Assert.AreEqual("f9e881a81aabcd30e5838176a0235a02430a57703711a7168b52ccc66b1eba00", Convert.ToHexStringLower(SHA256.HashData(decoded)));
        CollectionAssert.AreEqual(Data()[..0x3FF], small, "Files under 0x400 bytes are left alone.");
    }

    /// <summary>
    /// UshimitsuCrypt (NUKITASHI) has only a step after unpacking: the first 0x40 words XORed with the key, on files of
    /// 0x100 bytes or more. The known answer comes from the probe.
    /// </summary>
    [TestMethod]
    public void Ushimitsu_XorsTheFirstWordsAfterUnpacking_AndNothingBefore()
    {
        var step = new WarcExtraStep("UshimitsuCrypt", Seed, null, WarcExtraStep.DefaultEncryptedSize, WarcExtraStep.DefaultMinLength, WarcExtraStep.DefaultPostOffset);
        byte[] before = Data();
        byte[] after = Data();
        byte[] small = Data()[..0xFF];

        step.BeforeUnpacking(before);
        step.AfterUnpacking(after);
        step.AfterUnpacking(small);

        Assert.IsTrue(step.IsSupported);
        CollectionAssert.AreEqual(Data(), before, "No step before unpacking.");
        Assert.AreEqual("fbaf209da1249443bc3fe6c1da97a5f631b0fd61681bc9485be1ec8e120d20c4", Convert.ToHexStringLower(SHA256.HashData(after)));
        CollectionAssert.AreEqual(Data()[..0xFF], small, "Files under 0x100 bytes are left alone.");
        step.AfterUnpacking(after);
        CollectionAssert.AreEqual(Data(), after, "The step is its own inverse.");
    }

    /// <summary>The counts come from garbro_schemes.py's output, which read GARbro's database on its own.</summary>
    [TestMethod]
    public void TheList_HoldsGarbrosGames_AndFindsThemByHelperOrExecutable()
    {
        IReadOnlyList<KnownScheme> all = KnownSchemes.All;
        uint[] libraHelper = [0xFEFE08F9, 0xBEF022E7, 0x07F1F8F1, 0x0621FBF1, 0xE61F1317];
        uint[] rondoHelper = [0xFBFBF8F6, 0xFBE6EDF0, 0x00FBF0FA, 0, 0];

        KnownScheme libra = KnownSchemes.Find(libraHelper, "GAME.EXE", 2500)!;
        KnownScheme rondo = KnownSchemes.Find(rondoHelper, "BR.EXE", 2480)!;

        Assert.AreEqual(126, all.Count);
        Assert.AreEqual(35, all.Count(s => s.Extra is not null));
        Assert.AreEqual(17, all.Count(s => s.Extra is { IsSupported: true }), "14, and the 3 games with UshimitsuCrypt.");
        Assert.AreEqual("Libra of the Vampire Princess", libra.Title);
        Assert.AreEqual(new WarcExtraStep("YuruPlusCrypt", Seed, libra.Extra!.Table, 0x100, 0x400, 0x204), libra.Extra);
        Assert.AreEqual(3266, libra.Extra.Table!.Length);
        Assert.AreEqual(0x2000, libra.DecodeTable!.Length, "Added by vnt: GARbro has none for this game.");
        Assert.AreEqual("Bloody Rondo", rondo.Title);
        Assert.IsNull(rondo.Extra);
        CollectionAssert.AreEqual(libra.DecodeTable, rondo.DecodeTable, "The table 49 of GARbro's games share.");
        Assert.AreEqual("Libra of the Vampire Princess", KnownSchemes.Find([0, 0, 0, 0, 0], "libraes.EXE", 2500)?.Title);
        Assert.IsNull(KnownSchemes.Find([1, 2, 3, 4, 5], "GAME.EXE", 2500));
    }

    /// <summary>
    /// A made-up game the list knows: entries go through every step in the engine's order (keys, first extra step,
    /// decode table, unpacking, decode table, second extra step), small and large, flagged and not.
    /// </summary>
    [TestMethod]
    public async Task Reader_UndoesEveryStepOfAKnownGame()
    {
        using var temp = new TempDirectory();
        WarcExtraStep step = Step("YuruPlusCrypt", 0x100);
        WarcScheme scheme = FakeRioExecutable.Scheme(seed: 21, version: 2500) with
        {
            Known = new KnownScheme("Test Game", 2500, [], [], DecodeTable(), step),
        };
        var files = new Dictionary<string, byte[]>();
        var builder = new WarcTestBuilder();
        var random = new Random(3);
        (string Name, int Size, uint Flags)[] entries =
        [
            ("SMALL.TXT", 300, WarcFormat.EncryptedFlag | 0x3),
            ("LARGE.TXT", 3000, WarcFormat.EncryptedFlag | 0x3),
            ("AFTER.TXT", 3000, WarcFormat.EncryptedFlag | WarcFormat.DecodeAfterUnpacking | 0x3),
            ("BEFORE.TXT", 3000, WarcFormat.EncryptedFlag | WarcFormat.DecodeBeforeUnpacking | 0x3),
            ("PLAIN.TXT", 3000, 0x3),
        ];
        foreach ((string name, int size, uint flags) in entries)
        {
            byte[] contents = new byte[size];
            random.NextBytes(contents);
            files[name] = contents;

            // The reverse of the engine's order; every step is an XOR that reads only bytes it doesn't change.
            byte[] unpacked = contents.ToArray();
            step.AfterUnpacking(unpacked);
            if ((flags & WarcFormat.DecodeAfterUnpacking) != 0)
            {
                WarcDecodeTable.Apply(unpacked, scheme.Known!.DecodeTable!);
            }

            byte[] stored = Ypk.Pack(unpacked, masked: false);
            Span<byte> payload = stored.AsSpan(WarcFormat.EntryHeaderSize);
            if ((flags & WarcFormat.DecodeBeforeUnpacking) != 0)
            {
                WarcDecodeTable.Apply(payload, scheme.Known!.DecodeTable!);
            }

            step.BeforeUnpacking(payload);
            if ((flags & WarcFormat.EncryptedFlag) != 0)
            {
                WarcKeyCipher.EncryptEntry(payload, scheme);
            }

            builder.Add(name, stored, (uint)size, flags);
        }

        builder.Write(temp.Combine("G_T.WAR"));
        using WarcReader reader = WarcReader.Open(temp.Combine("G_T.WAR"));
        reader.Scheme = scheme;
        reader.EngineVersion = 2500;

        foreach (WarcEntry entry in reader.WarcEntries)
        {
            using var output = new MemoryStream();
            await reader.ExtractAsync(entry, output, CancellationToken.None);
            CollectionAssert.AreEqual(files[entry.Path], output.ToArray(), entry.Path);
        }
    }

    [TestMethod]
    public async Task Reader_RefusesVariantsWithoutCode_AndDecodeTablesItLacks()
    {
        using var temp = new TempDirectory();
        WarcScheme scheme = FakeRioExecutable.Scheme(seed: 22, version: 2500);
        byte[] contents = new byte[3000];
        new WarcTestBuilder()
            .AddYpk("LARGE.TXT", contents, masked: false)
            .Add("FLAGGED.TXT", Ypk.Pack(new byte[100], masked: false), 100, WarcFormat.DecodeAfterUnpacking | 0x3)
            .Write(temp.Combine("G_T.WAR"));
        using WarcReader reader = WarcReader.Open(temp.Combine("G_T.WAR"));
        reader.Scheme = scheme with { Known = new KnownScheme("Test Game", 2500, [], [], null, new WarcExtraStep("MajimeCrypt", 1, null, 0, 0x400, 0x200)) };

        VntException variant = await Assert.ThrowsExactlyAsync<VntException>(
            () => reader.ExtractAsync(reader.WarcEntries[0], Stream.Null, CancellationToken.None));
        VntException table = await Assert.ThrowsExactlyAsync<VntException>(
            () => reader.ExtractAsync(reader.WarcEntries[1], Stream.Null, CancellationToken.None));

        StringAssert.Contains(variant.Message, "Test Game (MajimeCrypt)");
        StringAssert.Contains(table.Message, "extra encryption step vnt doesn't support");
        Assert.IsTrue(reader.NeedsUnsupportedSteps(reader.WarcEntries[0].Row));
    }

    [TestMethod]
    public async Task Patches_ForUnknown249Games_AndUnsupportedVariants_AreRefused()
    {
        using var temp = new TempDirectory();
        string original = temp.Combine("G_T.WAR");
        new WarcTestBuilder().AddStored("OP001.TXT", [1, 2, 3]).Write(original);
        string translated = temp.WriteFile("OP001.TXT", "translated");
        WarcScheme majime = FakeRioExecutable.Scheme(seed: 23, version: 2500) with
        {
            Known = new KnownScheme("Test Game", 2500, [], [], null, new WarcExtraStep("MajimeCrypt", 1, null, 0, 0x400, 0x200)),
        };

        VntException unknown = await Assert.ThrowsExactlyAsync<VntException>(() => new WarcArchiveFormat(engineVersion: _ => 2500).BuildAsync(
            temp.Combine("patch.war"), [new Vnt.Core.Engines.PackFile("OP001.TXT", translated)], original, temp.Root, CancellationToken.None));
        VntException variant = await Assert.ThrowsExactlyAsync<VntException>(() => new WarcArchiveFormat((_, _) => majime, _ => 2500).BuildAsync(
            temp.Combine("patch.war"), [new Vnt.Core.Engines.PackFile("OP001.TXT", translated)], original, temp.Root, CancellationToken.None));

        StringAssert.Contains(unknown.Message, "2.49 and later");
        StringAssert.Contains(variant.Message, "Test Game");
        StringAssert.Contains(variant.Message, "MajimeCrypt");
    }

    /// <summary>
    /// The game applies its extra steps to a patch's unencrypted files too (checked in the sixth test game), so a
    /// patch applies them in reverse: read back with the game's steps, every file is as written; without them, the
    /// large one isn't.
    /// </summary>
    [TestMethod]
    public async Task Patches_ForAKnownGame_ApplyItsStepsInReverse()
    {
        using var temp = new TempDirectory();
        string original = temp.Combine("G_T.WAR");
        new WarcTestBuilder().AddStored("SMALL.TXT", [1, 2, 3]).AddStored("LARGE.TXT", new byte[10]).Write(original);
        var random = new Random(4);
        byte[] large = new byte[3000];
        random.NextBytes(large);
        var files = new Dictionary<string, byte[]> { ["SMALL.TXT"] = "short"u8.ToArray(), ["LARGE.TXT"] = large };
        List<Vnt.Core.Engines.PackFile> packFiles = [.. files.Select(f => new Vnt.Core.Engines.PackFile(f.Key, temp.Combine(f.Key)))];
        foreach ((string name, byte[] contents) in files)
        {
            File.WriteAllBytes(temp.Combine(name), contents);
        }

        WarcScheme scheme = FakeRioExecutable.Scheme(seed: 24, version: 2500) with
        {
            Known = new KnownScheme("Test Game", 2500, [], [], DecodeTable(), Step("YuruPlusCrypt", 0x100)),
        };
        await new WarcArchiveFormat((_, _) => scheme, _ => 2500).BuildAsync(temp.Combine("patch.war"), packFiles, original, temp.Root, CancellationToken.None);

        using WarcReader patch = WarcReader.Open(temp.Combine("patch.war"));
        patch.Scheme = scheme;
        patch.EngineVersion = 2500;
        foreach ((string name, byte[] contents) in files)
        {
            using var output = new MemoryStream();
            await patch.ExtractAsync(patch.WarcEntries.Single(e => e.Path == name), output, CancellationToken.None);
            CollectionAssert.AreEqual(contents, output.ToArray(), name);
        }

        using WarcReader plain = WarcReader.Open(temp.Combine("patch.war"));
        await Assert.ThrowsExactlyAsync<VntException>(
            () => plain.ExtractAsync(plain.WarcEntries.Single(e => e.Path == "LARGE.TXT"), Stream.Null, CancellationToken.None),
            "Without the game's steps, the stored data isn't plain zlib.");
    }
}
