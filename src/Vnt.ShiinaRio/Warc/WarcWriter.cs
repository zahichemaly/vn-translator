using System.Buffers.Binary;
using Vnt.Core;
using Vnt.Core.Engines;

namespace Vnt.ShiinaRio.Warc;

/// <summary>
/// Builds a patch archive from the game's original: the original's whole data block is copied byte for byte, the
/// replaced files are appended after it, stored with zlib and without the game's encryption, and a new index is
/// written. Only the replaced files' rows change (offset, sizes, flags), so every other entry and every leftover
/// row stays exactly as the game shipped it. No per-game keys are needed: the index is encrypted with the engine's
/// built-in key, and the game reads unencrypted entries (dev-docs/games/bloody-rondo.md). From engine 2.49 the game's extra
/// steps reach unencrypted entries too, so they're applied in reverse (dev-docs/games/libra.md).
/// </summary>
internal static class WarcWriter
{
    /// <summary>The flags of the entries we write: YPK-compressed, not encrypted (checked in the game).</summary>
    public const uint StoredFlags = 0x00000003;

    /// <param name="extra">
    /// The game's extra steps (engine 2.49 and later), applied in reverse so the game's own steps undo them: the
    /// step after unpacking on the file, then the one before unpacking on the stored data. Null for none.
    /// </param>
    public static async Task WriteAsync(
        string originalPath, string outputPath, IReadOnlyList<PackFile> files, CancellationToken cancellationToken,
        WarcExtraStep? extra = null)
    {
        using WarcReader original = WarcReader.Open(originalPath);
        string name = Path.GetFileName(originalPath);
        List<WarcRow> rows = original.Index.Rows.ToList();
        var replaced = new SortedDictionary<int, byte[]>();
        foreach (PackFile file in files)
        {
            int row = rows.FindIndex(r => !r.IsLeftover && string.Equals(r.Name, file.EntryPath, StringComparison.OrdinalIgnoreCase));
            if (row < 0)
            {
                throw new VntException($"{file.EntryPath} isn't in {name}, so the patch can't replace it.");
            }

            replaced[row] = await File.ReadAllBytesAsync(file.SourcePath, cancellationToken);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        string temporary = outputPath + ".tmp";
        try
        {
            await using (var output = new FileStream(temporary, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                output.Write(new byte[WarcFormat.HeaderSize]);
                await original.CopyDataBlockAsync(output, cancellationToken);

                foreach ((int row, byte[] contents) in replaced)
                {
                    byte[] stored = Pack(contents, extra);
                    rows[row] = rows[row] with
                    {
                        Offset = Checked(output.Position, name),
                        StoredSize = (uint)stored.Length,
                        UnpackedSize = (uint)contents.Length,
                        Flags = StoredFlags,
                    };
                    await output.WriteAsync(stored, cancellationToken);
                }

                uint indexOffset = Checked(output.Position, name);
                WarcIndex index = original.Index with { Rows = rows };
                await output.WriteAsync(WarcIndex.Protect(index.ToPlain(), indexOffset, original.Version, index.Layout), cancellationToken);

                var header = new byte[WarcFormat.HeaderSize];
                original.Magic.CopyTo(header, 0);
                BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), indexOffset ^ WarcFormat.IndexOffsetKey);
                output.Position = 0;
                await output.WriteAsync(header, cancellationToken);
            }

            File.Move(temporary, outputPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>
    /// A file as the patch stores it: YPK without the mask and, for a game with extra steps, those steps applied so
    /// the game's reader (keys, first step, unpacking, second step) gives the file back. Both steps are XORs.
    /// </summary>
    internal static byte[] Pack(byte[] contents, WarcExtraStep? extra)
    {
        byte[] unpacked = contents;
        if (extra is not null)
        {
            unpacked = contents.ToArray();
            extra.AfterUnpacking(unpacked);
        }

        byte[] stored = Ypk.Pack(unpacked, masked: false);
        extra?.BeforeUnpacking(stored.AsSpan(WarcFormat.EntryHeaderSize));
        return stored;
    }

    /// <summary>WARC offsets are 32-bit.</summary>
    private static uint Checked(long position, string name) =>
        position <= uint.MaxValue
            ? (uint)position
            : throw new VntException($"The patch built from {name} would be larger than 4 GB, which WARC archives can't hold.");
}
