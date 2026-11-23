using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Vnt.Core;
using Vnt.Core.Engines;

namespace Vnt.KiriKiri.Xp3;

/// <summary>
/// Writes XP3 archives in the same layout as KirikiriTools' Xp3Pack: the original header, one segment per file, an
/// uncompressed index and file flags of 0.
/// <list type="bullet">
/// <item>Unencrypted (the default): every Adler-32 is 0, which also tells KirikiriTools' version.dll to skip the
/// game's decryption for these files.</item>
/// <item>With an <see cref="Xp3PatchKey"/>: every file is XORed with the key stream and gets the key's hash as its
/// Adler-32, so a game that decrypts every archive reads the plain files.</item>
/// </list>
/// </summary>
public static class Xp3Writer
{
    /// <summary>Already-compressed media is stored as-is; everything else is zlib-compressed.</summary>
    private static readonly HashSet<string> StoredExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mpg", ".mpeg", ".wmv", ".avi", ".mp4", ".ogv", ".ogg", ".opus", ".wav", ".png", ".jpg", ".jpeg", ".tlg",
    };

    public static Task WriteAsync(string outputPath, IReadOnlyList<PackFile> files, CancellationToken cancellationToken) =>
        WriteAsync(outputPath, files, key: null, cancellationToken);

    public static async Task WriteAsync(
        string outputPath, IReadOnlyList<PackFile> files, Xp3PatchKey? key, CancellationToken cancellationToken)
    {
        string? directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string temporary = outputPath + ".tmp";
        try
        {
            await using (var output = new FileStream(temporary, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920))
            using (var index = new MemoryStream())
            {
                output.Write(Xp3Format.Magic);
                WriteInt64(output, 0); // Index offset, filled in at the end.

                foreach (PackFile file in files)
                {
                    long offset = output.Position;
                    bool compress = !StoredExtensions.Contains(Path.GetExtension(file.EntryPath));
                    long original;
                    await using (Stream input = await OpenAsync(file, key, cancellationToken))
                    {
                        original = input.Length;
                        if (compress)
                        {
                            await using var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true);
                            await input.CopyToAsync(zlib, cancellationToken);
                        }
                        else
                        {
                            await input.CopyToAsync(output, cancellationToken);
                        }
                    }

                    WriteFileEntry(index, file.EntryPath, original, output.Position - offset, offset, compress, key?.Hash ?? 0);
                }

                long indexOffset = output.Position;
                output.WriteByte(Xp3Format.MethodRaw);
                WriteInt64(output, index.Length);
                index.Position = 0;
                await index.CopyToAsync(output, cancellationToken);

                output.Position = Xp3Format.Magic.Length;
                WriteInt64(output, indexOffset);
            }

            File.Move(temporary, outputPath, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    /// <summary>The file's contents, encrypted with the key if there is one (the game decrypts after decompressing).</summary>
    private static async Task<Stream> OpenAsync(PackFile file, Xp3PatchKey? key, CancellationToken cancellationToken)
    {
        if (key is null)
        {
            return File.OpenRead(file.SourcePath);
        }

        byte[] data = await File.ReadAllBytesAsync(file.SourcePath, cancellationToken);
        key.Apply(data, file.EntryPath);
        return new MemoryStream(data, writable: false);
    }

    private static void WriteFileEntry(
        Stream index, string entryPath, long original, long packed, long offset, bool compressed, uint checksumValue)
    {
        string name = entryPath.Replace('\\', '/');
        if (name.Length > ushort.MaxValue)
        {
            throw new VntException($"The file name '{name[..50]}…' is too long for an XP3 archive.");
        }

        byte[] nameBytes = Encoding.Unicode.GetBytes(name);
        byte[] info = new byte[22 + nameBytes.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(info, 0); // Flags: not protected.
        BinaryPrimitives.WriteInt64LittleEndian(info.AsSpan(4), original);
        BinaryPrimitives.WriteInt64LittleEndian(info.AsSpan(12), packed);
        BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(20), (ushort)name.Length);
        nameBytes.CopyTo(info, 22);

        byte[] segment = new byte[28];
        BinaryPrimitives.WriteUInt32LittleEndian(segment, compressed ? (uint)Xp3Format.MethodZlib : Xp3Format.MethodRaw);
        BinaryPrimitives.WriteInt64LittleEndian(segment.AsSpan(4), offset);
        BinaryPrimitives.WriteInt64LittleEndian(segment.AsSpan(12), original);
        BinaryPrimitives.WriteInt64LittleEndian(segment.AsSpan(20), packed);

        byte[] checksum = new byte[4]; // 0, or the patch key's hash: see the class summary.
        BinaryPrimitives.WriteUInt32LittleEndian(checksum, checksumValue);

        WriteChunkHeader(index, "File", (3 * 12) + info.Length + segment.Length + checksum.Length);
        WriteChunk(index, "info", info);
        WriteChunk(index, "segm", segment);
        WriteChunk(index, "adlr", checksum);
    }

    private static void WriteChunk(Stream stream, string tag, byte[] body)
    {
        WriteChunkHeader(stream, tag, body.Length);
        stream.Write(body);
    }

    private static void WriteChunkHeader(Stream stream, string tag, long length)
    {
        stream.Write(Encoding.ASCII.GetBytes(tag));
        WriteInt64(stream, length);
    }

    private static void WriteInt64(Stream stream, long value)
    {
        Span<byte> bytes = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
        stream.Write(bytes);
    }
}

/// <summary>The XP3 format for the pipeline.</summary>
public sealed class Xp3ArchiveFormat : IArchiveFormat
{
    public IArchiveReader Open(string archivePath) => Xp3Reader.Open(archivePath);

    /// <summary>Encrypts the patch when the project has learned the game's key (<see cref="Xp3PatchKey"/>).</summary>
    public async Task<ArchiveBuildResult> BuildAsync(
        string outputPath, IReadOnlyList<PackFile> files, string? originalArchive, string projectDirectory, CancellationToken cancellationToken)
    {
        Xp3PatchKey? key = Xp3PatchKey.Load(projectDirectory);
        await Xp3Writer.WriteAsync(outputPath, files, key, cancellationToken);
        return new ArchiveBuildResult(key is null ? null : $"encrypted to match the game's archives, with the key of {key.Donor}");
    }
}
