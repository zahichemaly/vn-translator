using Vnt.Core.Engines;

namespace Vnt.KiriKiri.Xp3;

/// <summary>Constants of the XP3 archive format.</summary>
internal static class Xp3Format
{
    /// <summary><c>XP3\r\n \n\x1A\x8B\x67\x01</c> at the start of every archive.</summary>
    public static ReadOnlySpan<byte> Magic => [0x58, 0x50, 0x33, 0x0D, 0x0A, 0x20, 0x0A, 0x1A, 0x8B, 0x67, 0x01];

    /// <summary>An index offset of 0x17 means the newer (version 2) header, whose extra header at 0x17 points to the index.</summary>
    public const long CushionOffset = 0x17;

    public const int MethodMask = 0x07;
    public const int MethodRaw = 0;
    public const int MethodZlib = 1;

    /// <summary>Index flag: another index follows. Only used by the version 2 extra header.</summary>
    public const int IndexContinue = 0x80;

    /// <summary>File flag that only asks tools not to extract the file. It isn't encryption.</summary>
    public const uint ProtectedFlag = 0x80000000;
}

/// <summary>A run of a file's bytes in the archive, stored as-is or zlib-compressed.</summary>
public sealed record Xp3Segment(int Method, long Offset, long OriginalSize, long PackedSize)
{
    public bool IsCompressed => Method == Xp3Format.MethodZlib;
}

/// <summary>A file in an XP3 archive.</summary>
/// <param name="Checksum">Adler-32 of the file's contents; 0 means "not set" (our patches use 0, like KirikiriTools' Xp3Pack).</param>
/// <param name="ExtraChunks">Index chunk types besides info/segm/adlr, such as <c>time</c>.</param>
public sealed record Xp3Entry(
    string Path,
    long Size,
    uint Flags,
    long PackedSize,
    uint Checksum,
    IReadOnlyList<Xp3Segment> Segments,
    IReadOnlyList<string> ExtraChunks) : ArchiveEntry(Path, Size)
{
    public bool IsProtected => (Flags & Xp3Format.ProtectedFlag) != 0;
}
