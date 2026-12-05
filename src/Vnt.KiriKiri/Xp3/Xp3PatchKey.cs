using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Storage;

namespace Vnt.KiriKiri.Xp3;

/// <summary>
/// Encrypts our patch for games that decrypt every archive they load, ours included; they would otherwise read our
/// files scrambled ("invalid psb file").
/// <para>
/// KiriKiri 2 gives a game's decryption code only a file's hash (its Adler-32 field) and the position in the file.
/// So the key stream for one hash is the encrypted bytes XOR the plain bytes of any original file with that hash
/// (the donor). Every patched file gets the donor's hash and is XORed with its key stream, and the game's own
/// decryption turns it back into the plain file.
/// </para>
/// <para>
/// This needs no knowledge of the game's keys, only one extracted original at least as large as the largest
/// patched file. It holds for any scheme that depends only on the hash and the position, such as cxdec
/// (dev-docs/games/nikuniku.md).
/// </para>
/// </summary>
public sealed class Xp3PatchKey
{
    private const byte FormatVersion = 1;
    private const int SampleSize = 8;
    private static readonly byte[] Magic = "VNTK"u8.ToArray();

    public Xp3PatchKey(uint hash, string donor, byte[] keyStream)
    {
        Hash = hash;
        Donor = donor;
        KeyStream = keyStream;
    }

    /// <summary>The donor's hash, stored as every patched file's Adler-32.</summary>
    public uint Hash { get; }

    /// <summary>The donor's path in the game's archives.</summary>
    public string Donor { get; }

    public byte[] KeyStream { get; }

    /// <summary>Where a project keeps its key: <c>keys/xp3-patch.key</c>.</summary>
    public static string PathFor(string projectDirectory) => Path.Combine(projectDirectory, "keys", "xp3-patch.key");

    /// <summary>XORs a whole file with the key stream, which is its own inverse.</summary>
    public void Apply(Span<byte> data, string fileName)
    {
        if (data.Length > KeyStream.Length)
        {
            throw new VntException(
                $"{fileName} ({data.Length:N0} bytes) is larger than the key stream learned from {Donor} " +
                $"({KeyStream.Length:N0} bytes), so it can't be encrypted for the game. Run 'vnt unpack --from-folder' " +
                "with a folder that also holds a larger original file.");
        }

        for (int i = 0; i < data.Length; i++)
        {
            data[i] ^= KeyStream[i];
        }
    }

    /// <summary>The project's key, or null when it has none (the game's archives aren't encrypted, or nothing was learned).</summary>
    public static Xp3PatchKey? Load(string projectDirectory)
    {
        string path = PathFor(projectDirectory);
        if (!File.Exists(path))
        {
            return null;
        }

        byte[] data = File.ReadAllBytes(path);
        try
        {
            if (!data.AsSpan(0, Magic.Length).SequenceEqual(Magic) || data[Magic.Length] != FormatVersion)
            {
                throw new InvalidDataException();
            }

            int position = Magic.Length + 1;
            uint hash = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(position));
            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(position + 4));
            string donor = Encoding.UTF8.GetString(data, position + 6, nameLength);
            position += 6 + nameLength;
            int keyLength = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(position));
            position += 4;

            byte[] keyStream = new byte[keyLength];
            using var zlib = new ZLibStream(new MemoryStream(data, position, data.Length - position), CompressionMode.Decompress);
            zlib.ReadExactly(keyStream);
            return new Xp3PatchKey(hash, donor, keyStream);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or EndOfStreamException or IndexOutOfRangeException)
        {
            throw new VntException(
                $"{path} is damaged.",
                new VntFix(VntFixAction.UnpackFromFolder, "Run 'vnt unpack --from-folder' again to learn the game's key."),
                ex);
        }
    }

    public async Task SaveAsync(string projectDirectory, CancellationToken cancellationToken)
    {
        byte[] name = Encoding.UTF8.GetBytes(Donor);
        using var output = new MemoryStream();
        output.Write(Magic);
        output.WriteByte(FormatVersion);
        Span<byte> header = stackalloc byte[6];
        BinaryPrimitives.WriteUInt32LittleEndian(header, Hash);
        BinaryPrimitives.WriteUInt16LittleEndian(header[4..], (ushort)name.Length);
        output.Write(header);
        output.Write(name);
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, KeyStream.Length);
        output.Write(length);
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(KeyStream);
        }

        string path = PathFor(projectDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        await File.WriteAllBytesAsync(temporary, output.ToArray(), cancellationToken);
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>
    /// Compares extracted files with the game's archives. If the archives are encrypted, the largest extracted
    /// original (same name, size and Adler-32 as its archive entry) becomes the donor and its key is saved.
    /// </summary>
    public static async Task<PatchEncryptionResult?> LearnAsync(
        KiriKiriEngine engine, string gameDirectory, string? ownPatchFileName, string extractedFolder, string projectDirectory,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(gameDirectory) || !Directory.Exists(extractedFolder))
        {
            return null;
        }

        var extracted = new Dictionary<(string Key, long Size), List<string>>();
        foreach (string file in Directory.EnumerateFiles(extractedFolder, "*", SearchOption.AllDirectories))
        {
            if (SafePaths.Normalize(SafePaths.ToRelative(extractedFolder, file)) is { } path)
            {
                var key = (engine.GetOverrideKey(path), new FileInfo(file).Length);
                if (!extracted.TryGetValue(key, out List<string>? paths))
                {
                    extracted[key] = paths = [];
                }

                paths.Add(file);
            }
        }

        var readers = new List<Xp3Reader>();
        try
        {
            var candidates = new List<(Xp3Reader Reader, Xp3Entry Entry, string File)>();
            var entries = new List<(Xp3Reader Reader, Xp3Entry Entry)>();
            foreach (string archive in engine.FindArchives(gameDirectory, ownPatchFileName))
            {
                Xp3Reader reader;
                try
                {
                    reader = Xp3Reader.Open(archive);
                }
                catch (VntException)
                {
                    continue;
                }

                readers.Add(reader);
                foreach (Xp3Entry entry in reader.Xp3Entries)
                {
                    if (entry.Checksum == 0 || entry.Size == 0 || entry.Path.StartsWith("$$$", StringComparison.Ordinal)
                        || SafePaths.Normalize(entry.Path) is not { } path)
                    {
                        continue;
                    }

                    entries.Add((reader, entry));
                    if (extracted.TryGetValue((engine.GetOverrideKey(path), entry.Size), out List<string>? files))
                    {
                        candidates.AddRange(files.Select(f => (reader, entry, f)));
                    }
                }
            }

            foreach ((Xp3Reader reader, Xp3Entry entry, string file) in candidates.OrderByDescending(c => c.Entry.Size))
            {
                byte[] plain = await File.ReadAllBytesAsync(file, cancellationToken);
                if (Adler32.Compute(plain) != entry.Checksum)
                {
                    continue; // Not the original, for example a translated copy.
                }

                byte[] stored = await ReadUncheckedAsync(reader, entry, cancellationToken);
                if (stored.Length != plain.Length)
                {
                    continue;
                }

                if (stored.AsSpan().SequenceEqual(plain))
                {
                    // The archives aren't encrypted: our unencrypted patch works as it is.
                    File.Delete(PathFor(projectDirectory));
                    return null;
                }

                for (int i = 0; i < stored.Length; i++)
                {
                    stored[i] ^= plain[i];
                }

                var key = new Xp3PatchKey(entry.Checksum, entry.Path, stored);
                await key.SaveAsync(projectDirectory, cancellationToken);
                return new PatchEncryptionResult(
                    true,
                    $"The game's archives are encrypted, so 'vnt repack' will encrypt the patch to match, using the key of " +
                    $"{entry.Path} ({entry.Size:N0} bytes). The game then needs no version.dll.");
            }

            return await LooksEncryptedAsync(entries, cancellationToken)
                ? new PatchEncryptionResult(
                    false,
                    "The game's archives look encrypted, but none of the extracted files matches its original in the archives, " +
                    "so the patch can't be encrypted to match. The game will probably need KirikiriTools' version.dll to load it.")
                : null;
        }
        finally
        {
            foreach (Xp3Reader reader in readers)
            {
                reader.Dispose();
            }
        }
    }

    /// <summary>Whether most of the archives' smallest files, read as stored, fail their checksums.</summary>
    internal static async Task<bool> ArchivesLookEncryptedAsync(IReadOnlyList<string> archives, CancellationToken cancellationToken)
    {
        var readers = new List<Xp3Reader>();
        try
        {
            var entries = new List<(Xp3Reader Reader, Xp3Entry Entry)>();
            foreach (string archive in archives)
            {
                try
                {
                    readers.Add(Xp3Reader.Open(archive));
                }
                catch (VntException)
                {
                    continue;
                }

                entries.AddRange(readers[^1].Xp3Entries
                    .Where(e => e.Checksum != 0 && e.Size > 0 && !e.Path.StartsWith("$$$", StringComparison.Ordinal))
                    .Select(e => (readers[^1], e)));
            }

            return await LooksEncryptedAsync(entries, cancellationToken);
        }
        finally
        {
            foreach (Xp3Reader reader in readers)
            {
                reader.Dispose();
            }
        }
    }

    private static async Task<bool> LooksEncryptedAsync(List<(Xp3Reader Reader, Xp3Entry Entry)> entries, CancellationToken cancellationToken)
    {
        int failed = 0, sampled = 0;
        foreach ((Xp3Reader reader, Xp3Entry entry) in entries.OrderBy(e => e.Entry.Size).Take(SampleSize))
        {
            sampled++;
            try
            {
                await reader.ExtractAsync(entry, Stream.Null, cancellationToken);
            }
            catch (VntException)
            {
                failed++;
            }
        }

        return sampled > 0 && failed * 2 > sampled;
    }

    private static async Task<byte[]> ReadUncheckedAsync(Xp3Reader reader, Xp3Entry entry, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await reader.ExtractUncheckedAsync(entry, buffer, cancellationToken);
        return buffer.ToArray();
    }
}
