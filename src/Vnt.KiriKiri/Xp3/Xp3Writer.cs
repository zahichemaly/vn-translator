using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Vnt.Core;
using Vnt.Core.Engines;

namespace Vnt.KiriKiri.Xp3;

/// <summary>
/// Writes unencrypted XP3 archives in the same layout as KirikiriTools' Xp3Pack: the original header, one segment
/// per file, an uncompressed index, file flags of 0 and every Adler-32 set to 0. The zero checksum tells
/// KirikiriTools' version.dll to skip the game's decryption for these files.
/// </summary>
public static class Xp3Writer
{
    /// <summary>Already-compressed media is stored as-is; everything else is zlib-compressed.</summary>
    private static readonly HashSet<string> StoredExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mpg", ".mpeg", ".wmv", ".avi", ".mp4", ".ogv", ".ogg", ".opus", ".wav", ".png", ".jpg", ".jpeg", ".tlg",
    };

    public static async Task WriteAsync(string outputPath, IReadOnlyList<PackFile> files, CancellationToken cancellationToken)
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
                    await using (FileStream input = File.OpenRead(file.SourcePath))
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

                    WriteFileEntry(index, file.EntryPath, original, output.Position - offset, offset, compress);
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

    private static void WriteFileEntry(Stream index, string entryPath, long original, long packed, long offset, bool compressed)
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

        byte[] checksum = new byte[4]; // 0: see the class summary.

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

    public Task BuildAsync(string outputPath, IReadOnlyList<PackFile> files, CancellationToken cancellationToken) =>
        Xp3Writer.WriteAsync(outputPath, files, cancellationToken);
}
