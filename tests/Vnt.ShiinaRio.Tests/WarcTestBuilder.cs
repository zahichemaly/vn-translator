using System.Buffers.Binary;
using Vnt.ShiinaRio.Warc;

namespace Vnt.ShiinaRio.Tests;

/// <summary>Builds small WARC 1.7 archives for tests: entries in order, then the protected index.</summary>
internal sealed class WarcTestBuilder
{
    /// <summary>Arbitrary header bytes; the engine keeps them as they are.</summary>
    public static readonly byte[] IndexHeader = [0x9C, 0x92, 0xFA, 0xC1, 0x4D, 0xD4, 0xB1, 0xC0];

    private readonly List<(byte[] Name, byte[] Stored, uint Unpacked, uint Flags)> _entries = [];

    public WarcTestBuilder Add(string name, byte[] stored, uint unpacked, uint flags) =>
        AddRaw(RioText.ShiftJis.GetBytes(name), stored, unpacked, flags);

    public WarcTestBuilder AddRaw(byte[] name, byte[] stored, uint unpacked, uint flags)
    {
        _entries.Add((name, stored, unpacked, flags));
        return this;
    }

    /// <summary>An unencrypted file stored as it is (flags 0x2, like the test game's small route files).</summary>
    public WarcTestBuilder AddStored(string name, byte[] contents) => Add(name, contents, (uint)contents.Length, 0x2);

    public WarcTestBuilder AddYpk(string name, byte[] contents, bool masked) =>
        Add(name, Ypk.Pack(contents, masked), (uint)contents.Length, 0x3);

    public void Write(string path, WarcIndexLayout? layout = null, string magic = "WARC 1.7")
    {
        layout ??= WarcIndexLayout.Candidates[0];
        using var output = new MemoryStream();
        output.Write(new byte[WarcFormat.HeaderSize]);
        var rows = new List<WarcRow>();
        foreach ((byte[] name, byte[] stored, uint unpacked, uint flags) in _entries)
        {
            rows.Add(new WarcRow(name, RioText.LenientShiftJis.GetString(name), (uint)output.Position, (uint)stored.Length, unpacked, 0x01CB_0000_0000_0000, flags));
            output.Write(stored);
        }

        uint indexOffset = (uint)output.Position;
        byte[] plain = new WarcIndex(layout, IndexHeader, rows).ToPlain();
        output.Write(WarcIndex.Protect(plain, indexOffset, 170, layout));

        byte[] archive = output.ToArray();
        System.Text.Encoding.ASCII.GetBytes(magic).CopyTo(archive, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(archive.AsSpan(8), indexOffset ^ WarcFormat.IndexOffsetKey);
        File.WriteAllBytes(path, archive);
    }
}
