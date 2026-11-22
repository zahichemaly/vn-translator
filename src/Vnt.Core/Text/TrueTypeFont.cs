using System.Buffers.Binary;

namespace Vnt.Core.Text;

/// <summary>Character widths from a font file, for word wrap.</summary>
public interface IFontMetrics
{
    /// <summary>How far the pen moves after drawing the character, in pixels, at the given font size.</summary>
    double AdvancePixels(int codePoint, double fontSize);
}

/// <summary>
/// Reads what word wrap needs from a TrueType or OpenType font (.ttf, .otf, or the first font of a .ttc):
/// the character-to-glyph map (cmap formats 4 and 12) and glyph advance widths (hhea, hmtx, head).
/// </summary>
public sealed class TrueTypeFont : IFontMetrics
{
    private readonly Dictionary<int, int> _glyphs;
    private readonly ushort[] _advances;

    private TrueTypeFont(int unitsPerEm, Dictionary<int, int> glyphs, ushort[] advances)
    {
        UnitsPerEm = unitsPerEm;
        _glyphs = glyphs;
        _advances = advances;
    }

    public int UnitsPerEm { get; }

    public int GlyphCount => _advances.Length;

    public static TrueTypeFont Load(byte[] data)
    {
        try
        {
            return Parse(data);
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or ArgumentException)
        {
            throw new VntException("The font file is damaged or isn't a TrueType/OpenType font.", ex);
        }
    }

    public bool HasGlyph(int codePoint) => _glyphs.ContainsKey(codePoint);

    public double AdvancePixels(int codePoint, double fontSize) => AdvanceWidth(codePoint) * fontSize / UnitsPerEm;

    /// <summary>The advance width in font units; characters the font lacks use the "missing glyph" width.</summary>
    public int AdvanceWidth(int codePoint)
    {
        int glyph = _glyphs.GetValueOrDefault(codePoint);
        return _advances.Length == 0 ? 0 : _advances[Math.Min(glyph, _advances.Length - 1)];
    }

    private static TrueTypeFont Parse(byte[] data)
    {
        ReadOnlySpan<byte> span = data;
        int fontStart = 0;
        if (span.StartsWith("ttcf"u8))
        {
            fontStart = (int)U32(span, 12);
        }

        uint version = U32(span, fontStart);
        if (version is not (0x00010000 or 0x4F54544F /* OTTO */ or 0x74727565 /* true */))
        {
            throw new VntException("The font file isn't a TrueType/OpenType font.");
        }

        int tableCount = U16(span, fontStart + 4);
        var tables = new Dictionary<string, (int Offset, int Length)>(StringComparer.Ordinal);
        for (int i = 0; i < tableCount; i++)
        {
            int record = fontStart + 12 + (i * 16);
            string tag = System.Text.Encoding.ASCII.GetString(data, record, 4);
            tables[tag] = ((int)U32(span, record + 8), (int)U32(span, record + 12));
        }

        (int Offset, int Length) Table(string tag) =>
            tables.TryGetValue(tag, out var table) ? table : throw new VntException($"The font has no '{tag}' table.");

        int unitsPerEm = U16(span, Table("head").Offset + 18);
        int metricCount = U16(span, Table("hhea").Offset + 34);
        int hmtx = Table("hmtx").Offset;
        var advances = new ushort[metricCount];
        for (int i = 0; i < metricCount; i++)
        {
            advances[i] = U16(span, hmtx + (i * 4));
        }

        return new TrueTypeFont(unitsPerEm == 0 ? 1000 : unitsPerEm, ReadCmap(span, Table("cmap").Offset), advances);
    }

    private static Dictionary<int, int> ReadCmap(ReadOnlySpan<byte> span, int cmap)
    {
        int count = U16(span, cmap + 2);
        int best = -1, bestRank = int.MaxValue;
        for (int i = 0; i < count; i++)
        {
            int record = cmap + 4 + (i * 8);
            int platform = U16(span, record);
            int encoding = U16(span, record + 2);
            int offset = cmap + (int)U32(span, record + 4);
            int format = U16(span, offset);
            int rank = (platform, encoding, format) switch
            {
                (3, 10, 12) => 0,
                (0, _, 12) => 1,
                (3, 1, 4) => 2,
                (0, _, 4) => 3,
                _ => int.MaxValue,
            };
            if (rank < bestRank)
            {
                best = offset;
                bestRank = rank;
            }
        }

        if (best < 0)
        {
            throw new VntException("The font has no Unicode character map.");
        }

        return U16(span, best) == 12 ? ReadFormat12(span, best) : ReadFormat4(span, best);
    }

    private static Dictionary<int, int> ReadFormat4(ReadOnlySpan<byte> span, int table)
    {
        var glyphs = new Dictionary<int, int>();
        int segments = U16(span, table + 6) / 2;
        int ends = table + 14;
        int starts = ends + (segments * 2) + 2;
        int deltas = starts + (segments * 2);
        int rangeOffsets = deltas + (segments * 2);
        for (int s = 0; s < segments; s++)
        {
            int end = U16(span, ends + (s * 2));
            int start = U16(span, starts + (s * 2));
            int delta = (short)U16(span, deltas + (s * 2));
            int rangeOffset = U16(span, rangeOffsets + (s * 2));
            for (int c = start; c <= end && c != 0xFFFF; c++)
            {
                int glyph;
                if (rangeOffset == 0)
                {
                    glyph = (c + delta) & 0xFFFF;
                }
                else
                {
                    int address = rangeOffsets + (s * 2) + rangeOffset + ((c - start) * 2);
                    glyph = U16(span, address);
                    if (glyph != 0)
                    {
                        glyph = (glyph + delta) & 0xFFFF;
                    }
                }

                if (glyph != 0)
                {
                    glyphs[c] = glyph;
                }
            }
        }

        return glyphs;
    }

    private static Dictionary<int, int> ReadFormat12(ReadOnlySpan<byte> span, int table)
    {
        var glyphs = new Dictionary<int, int>();
        uint groups = U32(span, table + 12);
        for (uint g = 0; g < groups; g++)
        {
            int group = table + 16 + (int)(g * 12);
            uint start = U32(span, group);
            uint end = U32(span, group + 4);
            uint glyph = U32(span, group + 8);
            for (uint c = start; c <= end && c <= 0x10FFFF; c++)
            {
                glyphs[(int)c] = (int)(glyph + (c - start));
            }
        }

        return glyphs;
    }

    private static ushort U16(ReadOnlySpan<byte> span, int offset) => BinaryPrimitives.ReadUInt16BigEndian(span[offset..]);

    private static uint U32(ReadOnlySpan<byte> span, int offset) => BinaryPrimitives.ReadUInt32BigEndian(span[offset..]);
}
