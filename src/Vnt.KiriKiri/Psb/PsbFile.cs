namespace Vnt.KiriKiri.Psb;

/// <summary>A whole PSB file: header values, the name table, the value tree and embedded resources.</summary>
public sealed class PsbFile
{
    public PsbFile(PsbValue root, IReadOnlyList<string> names)
    {
        Root = root;
        Names = names;
    }

    public ushort Version { get; init; } = 2;

    /// <summary>Header encryption flag; vnt only handles unencrypted files (0).</summary>
    public ushort HeaderFlags { get; init; }

    /// <summary>
    /// The header-length field as stored. Game files written by the original tool keep 0 here, so it is
    /// preserved instead of recomputed.
    /// </summary>
    public uint HeaderLengthField { get; init; }

    /// <summary>Object key names. Every key used in the value tree must be in this list.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>
    /// The name table exactly as read from the file. When set, the writer copies it instead of rebuilding it,
    /// so files whose keys didn't change keep their name table byte for byte.
    /// </summary>
    public byte[]? NamesSection { get; init; }

    public PsbValue Root { get; set; }

    public IReadOnlyList<byte[]> Resources { get; init; } = [];

    /// <summary>Version 4 extra resources.</summary>
    public IReadOnlyList<byte[]> ExtraResources { get; init; } = [];

    /// <summary>A copy with other resources: the same header values, names and value tree.</summary>
    public PsbFile WithResources(IReadOnlyList<byte[]> resources) => new(Root, Names)
    {
        Version = Version,
        HeaderFlags = HeaderFlags,
        HeaderLengthField = HeaderLengthField,
        NamesSection = NamesSection,
        Resources = resources,
        ExtraResources = ExtraResources,
    };
}
