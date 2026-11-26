using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.ShiinaRio.Warc;
using Vnt.Testing;

namespace Vnt.ShiinaRio.Tests;

/// <summary>
/// The game's own keys: the entry cipher, and finding the keys in a made-up executable (<see cref="FakeRioExecutable"/>).
/// The real thing is checked on the test game by <see cref="BloodyRondoTests"/>.
/// </summary>
[TestClass]
public sealed class ExecutableKeysTests
{
    private const string Ini = "[椎名里緒 v2.38]\r\nArc=G_S.WAR\r\n";

    [TestMethod]
    [DataRow(2480, 40)]
    [DataRow(2480, 0x80)]
    [DataRow(2480, 0x81)]
    [DataRow(2480, 3000)]
    [DataRow(2380, 3000)]
    [DataRow(2300, 3000)]
    public void EntryCipher_RoundTrips(int version, int length)
    {
        WarcScheme scheme = FakeRioExecutable.Scheme(seed: 7, version);
        byte[] plain = new byte[length];
        new Random(length).NextBytes(plain);
        byte[] data = plain.ToArray();

        WarcKeyCipher.EncryptEntry(data, scheme);
        Assert.IsFalse(data.AsSpan().SequenceEqual(plain));
        WarcKeyCipher.DecryptEntry(data, scheme);

        CollectionAssert.AreEqual(plain, data);
    }

    /// <summary>
    /// Known answers from the independent Python probe used in the research, given this test's scheme (its image, its
    /// region read with the probe's own PNG decoder, and its helper numbers). The probe decrypts the test game's
    /// scripts too, so a change shows here without the game. 2480 and 2380 differ in one step; 2300 skips the step
    /// that uses the helper numbers.
    /// </summary>
    [TestMethod]
    [DataRow(2480, "d1f4f0de232d61a3c30309637c70bc0e07a35d3ca0b8fd56fcab14cf57fcdc2e")]
    [DataRow(2380, "aaf16865ceaffcc69113218e2105fb307f6561ee3438550486897574b672135a")]
    [DataRow(2300, "528c4bfac392563a0754ad1913850880f0353f97a7be9da8443853fea0ba89cf")]
    public void EntryCipher_MatchesTheProbe(int version, string sha256)
    {
        WarcScheme scheme = FakeRioExecutable.Scheme(seed: 7, version);
        byte[] data = Enumerable.Range(0, 1000).Select(i => (byte)(i * 7 + 3)).ToArray();

        WarcKeyCipher.DecryptEntry(data, scheme);

        Assert.AreEqual(sha256, Convert.ToHexStringLower(SHA256.HashData(data)));
    }

    /// <summary>Known answers from the independent Python probe used in the research (the same float steps).</summary>
    [TestMethod]
    public void Spread_MatchesTheProbe()
    {
        uint[] inputs = [0, 1, 0xFF, 0x100, 0x12345678, 0x80000000, 0xFFFFFFFF];

        string answers = string.Join(",", inputs.Select(v => WarcEntryKey.Spread(v).ToString("X8")));

        Assert.AreEqual("CDCCCC3D,CDCCCC3F,CD4CBF43,CDCCCC3F,FF3DBDDF,CDFFCCFF,CD4CC0C1", answers);
    }

    [TestMethod]
    public async Task Keys_AreFoundInTheExecutable_AndDecryptTheArchive()
    {
        using var temp = new TempDirectory();
        string game = temp.CreateDirectory("game");
        WarcScheme scheme = FakeRioExecutable.Scheme(seed: 11);
        FakeRioExecutable.Write(Path.Combine(game, "GAME.EXE"), scheme, helperSkip: 8);
        File.WriteAllBytes(Path.Combine(game, "UNINST.EXE"), FakeRioExecutable.Pe(new byte[0x1000]));
        File.WriteAllBytes(Path.Combine(game, "BROKEN.EXE"), [1, 2, 3]);
        Dictionary<string, byte[]> files = WriteArchive(Path.Combine(game, "G_T.WAR"), scheme);

        using var reader = (WarcReader)Engine().Archive!.Open(Path.Combine(game, "G_T.WAR"));

        WarcScheme found = reader.Scheme ?? throw new AssertFailedException("No keys found.");
        Assert.AreEqual("GAME.EXE", found.Executable);
        Assert.AreEqual(2480, found.Version, "Without RIO.INI, the likeliest version is tried first.");
        CollectionAssert.AreEqual(scheme.Image, found.Image, "The image runs past the JPEG's end marker to the text's end.");
        CollectionAssert.AreEqual(scheme.Region, found.Region, "The PNG decodes to the region's pixels.");
        CollectionAssert.AreEqual(scheme.Helper, found.Helper, "The helper numbers start 8 bytes after the PNG.");
        await AssertExtractsAsync(reader, files);
    }

    [TestMethod]
    public async Task Keys_UseTheVersionRioIniNames()
    {
        using var temp = new TempDirectory();
        string game = temp.CreateDirectory("game");
        File.WriteAllBytes(Path.Combine(game, RioIni.FileName), RioText.ShiftJis.GetBytes(Ini));
        WarcScheme scheme = FakeRioExecutable.Scheme(seed: 12, version: 2380, notice: null);
        FakeRioExecutable.Write(Path.Combine(game, "GAME.EXE"), scheme);
        Dictionary<string, byte[]> files = WriteArchive(Path.Combine(game, "G_T.WAR"), scheme);

        using var reader = (WarcReader)Engine().Archive!.Open(Path.Combine(game, "G_T.WAR"));

        Assert.AreEqual(2380, reader.Scheme?.Version);
        Assert.AreEqual(scheme.Image.Length, reader.Scheme!.Image.Length, "Without a text, the image is the JPEG alone.");
        await AssertExtractsAsync(reader, files);
    }

    [TestMethod]
    public async Task OtherKeys_AreNotTaken_AndEncryptedEntriesPointToGarbro()
    {
        using var temp = new TempDirectory();
        string game = temp.CreateDirectory("game");
        FakeRioExecutable.Write(Path.Combine(game, "GAME.EXE"), FakeRioExecutable.Scheme(seed: 13));
        WriteArchive(Path.Combine(game, "G_T.WAR"), FakeRioExecutable.Scheme(seed: 14));

        using var reader = (WarcReader)Engine().Archive!.Open(Path.Combine(game, "G_T.WAR"));

        Assert.IsNull(reader.Scheme);
        VntException error = await Assert.ThrowsExactlyAsync<VntException>(
            () => reader.ExtractAsync(reader.WarcEntries.First(e => e.Row.IsEncrypted), Stream.Null, CancellationToken.None));
        StringAssert.Contains(error.Message, "didn't find the game's keys");
        StringAssert.Contains(error.Message, "--from-folder");
    }

    [TestMethod]
    public async Task Inspect_SaysWhereTheKeysAre_OrPointsToGarbro()
    {
        using var temp = new TempDirectory();
        string found = temp.CreateDirectory("found");
        string missing = temp.CreateDirectory("missing");
        WarcScheme scheme = FakeRioExecutable.Scheme(seed: 15);
        FakeRioExecutable.Write(Path.Combine(found, "GAME.EXE"), scheme);
        WriteArchive(Path.Combine(found, "G_T.WAR"), scheme);
        WriteArchive(Path.Combine(missing, "G_T.WAR"), scheme);

        InspectionReport withKeys = await Engine().InspectAsync(found, null, CancellationToken.None);
        InspectionReport withoutKeys = await Engine().InspectAsync(missing, null, CancellationToken.None);

        Assert.AreEqual("found in GAME.EXE", Row(withKeys, "Keys"));
        Assert.IsFalse(withKeys.Findings.Any(f => f.Contains("GARbro", StringComparison.Ordinal)));
        Assert.AreEqual("not found in the game's executables", Row(withoutKeys, "Keys"));
        Assert.IsTrue(withoutKeys.Findings.Any(f => f.Contains("--from-folder", StringComparison.Ordinal)));
    }

    /// <summary>
    /// Version 2.50 (dev-docs/games/libra.md): the picture runs on past the notice's zero byte through an extra block,
    /// more random bytes come before the PNG, and the entries the extra steps change are refused.
    /// </summary>
    [TestMethod]
    public async Task Keys_ForVersion250_IncludeTheExtraBlock_AndEntriesTheExtraStepsChangeAreRefused()
    {
        using var temp = new TempDirectory();
        string game = temp.CreateDirectory("game");
        File.WriteAllBytes(Path.Combine(game, RioIni.FileName), RioText.ShiftJis.GetBytes("[Rio Shiina v2.50]\r\nArc=G_S.WAR\r\n"));
        WarcScheme scheme = FakeRioExecutable.Scheme(seed: 16, version: 2500, extra: 13272);
        FakeRioExecutable.Write(Path.Combine(game, "GAME.EXE"), scheme, helperSkip: 4, filler: 18825);
        // 80 entries short enough to check the keys with (the sixth game has 51), and two the extra steps change.
        int[] sizes = [.. Enumerable.Range(0, 80).Select(i => 40 + 11 * i), 1500, 3000];
        Dictionary<string, byte[]> files = WriteArchive(Path.Combine(game, "G_T.WAR"), scheme, sizes);

        using var reader = (WarcReader)Engine().Archive!.Open(Path.Combine(game, "G_T.WAR"));

        WarcScheme found = reader.Scheme ?? throw new AssertFailedException("No keys found.");
        Assert.AreEqual(2500, found.Version);
        Assert.AreEqual(scheme.Image.Length, found.Image.Length, "The picture includes the extra block.");
        CollectionAssert.AreEqual(scheme.Helper, found.Helper);
        int refused = 0;
        foreach (WarcEntry entry in reader.WarcEntries)
        {
            using var output = new MemoryStream();
            if (entry.Row.UnpackedSize >= WarcFormat.ExtraStepLength)
            {
                VntException error = await Assert.ThrowsExactlyAsync<VntException>(
                    () => reader.ExtractAsync(entry, output, CancellationToken.None));
                StringAssert.Contains(error.Message, "2.49 and later");
                refused++;
                continue;
            }

            await reader.ExtractAsync(entry, output, CancellationToken.None);
            CollectionAssert.AreEqual(files[entry.Path], output.ToArray(), entry.Path);
        }

        Assert.AreEqual(2, refused);
        InspectionReport report = await Engine().InspectAsync(game, null, CancellationToken.None);
        Assert.AreEqual("Shiina Rio 2.50 (from RIO.INI)", report.Engine);
        Assert.AreEqual("found in GAME.EXE", Row(report, "Keys"));
        Assert.IsTrue(report.Findings.Any(f => f.StartsWith("2 of the 83 .TXT scripts", StringComparison.Ordinal)
            && f.Contains("2.49 and later", StringComparison.Ordinal)), string.Join("\n", report.Findings));
    }

    /// <summary>
    /// All of a game's archives share its keys, so the archive being opened needn't have entries to check them with:
    /// here it holds one encrypted file, stored without compression, which zlib can't check.
    /// </summary>
    [TestMethod]
    public async Task Keys_AreCheckedWithTheEntriesOfEveryArchive()
    {
        using var temp = new TempDirectory();
        string game = temp.CreateDirectory("game");
        WarcScheme scheme = FakeRioExecutable.Scheme(seed: 17);
        FakeRioExecutable.Write(Path.Combine(game, "GAME.EXE"), scheme);
        WriteArchive(Path.Combine(game, "G_D.WAR"), scheme);
        byte[] dummy = "A script stored as it is."u8.ToArray();
        byte[] stored = dummy.ToArray();
        WarcKeyCipher.EncryptEntry(stored.AsSpan(WarcFormat.EntryHeaderSize), scheme);
        new WarcTestBuilder().Add("DUMMY.TXT", stored, (uint)dummy.Length, WarcFormat.EncryptedFlag | 0x2).Write(Path.Combine(game, "G_T.WAR"));

        using var reader = (WarcReader)Engine().Archive!.Open(Path.Combine(game, "G_T.WAR"));
        using var output = new MemoryStream();
        await reader.ExtractAsync(reader.WarcEntries.Single(), output, CancellationToken.None);

        CollectionAssert.AreEqual(scheme.Image, reader.Scheme?.Image);
        CollectionAssert.AreEqual(dummy, output.ToArray());
    }

    private static ShiinaRioEngine Engine() => new(_ => null);

    private static string Row(InspectionReport report, string label) =>
        report.Sections.Single(s => s.Title == "Scripts").Rows.Single(r => r.Label == label).Value;

    /// <summary>
    /// An archive of encrypted scripts of the given sizes (by default twelve, short and long: the step with the
    /// helper numbers starts past 0x80 bytes), masked and not, plus one unencrypted file.
    /// </summary>
    private static Dictionary<string, byte[]> WriteArchive(string path, WarcScheme scheme, int[]? sizes = null)
    {
        var files = new Dictionary<string, byte[]>();
        var builder = new WarcTestBuilder();
        sizes ??= [20, 60, 100, 150, 200, 300, 500, 800, 1200, 2000, 3000, 5000];
        var random = new Random(sizes.Length);
        for (int i = 0; i < sizes.Length; i++)
        {
            byte[] contents = new byte[sizes[i]];
            random.NextBytes(contents);
            byte[] stored = Ypk.Pack(contents, masked: i % 2 == 0);
            WarcKeyCipher.EncryptEntry(stored.AsSpan(WarcFormat.EntryHeaderSize), scheme);
            string name = $"S{i:D3}.TXT";
            builder.Add(name, stored, (uint)contents.Length, WarcFormat.EncryptedFlag | 0x3);
            files[name] = contents;
        }

        byte[] plain = "plain"u8.ToArray();
        builder.AddStored("PLAIN.TXT", plain);
        files["PLAIN.TXT"] = plain;
        builder.Write(path);
        return files;
    }

    private static async Task AssertExtractsAsync(WarcReader reader, Dictionary<string, byte[]> files)
    {
        Assert.AreEqual(files.Count, reader.WarcEntries.Count);
        foreach (WarcEntry entry in reader.WarcEntries)
        {
            using var output = new MemoryStream();
            await reader.ExtractAsync(entry, output, CancellationToken.None);
            CollectionAssert.AreEqual(files[entry.Path], output.ToArray(), entry.Path);
        }
    }
}
