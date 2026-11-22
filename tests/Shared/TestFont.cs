using System.Buffers.Binary;

namespace Vnt.Testing;

/// <summary>
/// Builds a minimal TrueType font with head, hhea, hmtx and cmap tables: glyph 1 = 'A' (600 units), glyph 2 = 'i'
/// (250 units), glyph 3 = 'あ' (1000 units), others 500 units; 1000 units per em.
/// </summary>
internal static class TestFont
{
    public static byte[] Build(int cmapFormat = 4)
    {
        byte[] head = new byte[54];
        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(18), 1000);

        byte[] hhea = new byte[36];
        BinaryPrimitives.WriteUInt16BigEndian(hhea.AsSpan(34), 4);

        byte[] hmtx = new byte[16];
        ushort[] advances = [500, 600, 250, 1000];
        for (int i = 0; i < advances.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(hmtx.AsSpan(i * 4), advances[i]);
        }

        (int Char, int Glyph)[] map = [('A', 1), ('i', 2), ('あ', 3)];
        byte[] subtable = cmapFormat == 12 ? Format12(map) : Format4(map);
        byte[] cmap = new byte[12 + subtable.Length];
        BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(4), 3);
        BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(6), (ushort)(cmapFormat == 12 ? 10 : 1));
        BinaryPrimitives.WriteUInt32BigEndian(cmap.AsSpan(8), 12);
        subtable.CopyTo(cmap, 12);

        (string Tag, byte[] Data)[] tables = [("cmap", cmap), ("head", head), ("hhea", hhea), ("hmtx", hmtx)];
        using var output = new MemoryStream();
        byte[] header = new byte[12 + (16 * tables.Length)];
        BinaryPrimitives.WriteUInt32BigEndian(header, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4), (ushort)tables.Length);
        int offset = header.Length;
        for (int i = 0; i < tables.Length; i++)
        {
            System.Text.Encoding.ASCII.GetBytes(tables[i].Tag).CopyTo(header, 12 + (i * 16));
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(12 + (i * 16) + 8), (uint)offset);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(12 + (i * 16) + 12), (uint)tables[i].Data.Length);
            offset += tables[i].Data.Length;
        }

        output.Write(header);
        foreach ((_, byte[] data) in tables)
        {
            output.Write(data);
        }

        return output.ToArray();
    }

    private static byte[] Format4((int Char, int Glyph)[] map)
    {
        // One segment per character (idDelta maps it), plus the closing 0xFFFF segment.
        int segments = map.Length + 1;
        byte[] table = new byte[16 + (segments * 8)];
        BinaryPrimitives.WriteUInt16BigEndian(table, 4);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(2), (ushort)table.Length);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(6), (ushort)(segments * 2));
        int ends = 14, starts = ends + (segments * 2) + 2, deltas = starts + (segments * 2), ranges = deltas + (segments * 2);
        for (int s = 0; s < segments; s++)
        {
            (int c, int glyph) = s < map.Length ? map[s] : (0xFFFF, 0);
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(ends + (s * 2)), (ushort)c);
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(starts + (s * 2)), (ushort)c);
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(deltas + (s * 2)), (ushort)((glyph - c) & 0xFFFF));
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(ranges + (s * 2)), 0);
        }

        return table;
    }

    private static byte[] Format12((int Char, int Glyph)[] map)
    {
        byte[] table = new byte[16 + (map.Length * 12)];
        BinaryPrimitives.WriteUInt16BigEndian(table, 12);
        BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(4), (uint)table.Length);
        BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(12), (uint)map.Length);
        for (int i = 0; i < map.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(16 + (i * 12)), (uint)map[i].Char);
            BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(16 + (i * 12) + 4), (uint)map[i].Char);
            BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(16 + (i * 12) + 8), (uint)map[i].Glyph);
        }

        return table;
    }
}
