using System.Buffers.Binary;
using Vnt.Core;
using Vnt.Core.Text;

namespace Vnt.KiriKiri.Text;

/// <summary>
/// A KiriKiri pre-rendered font (.tft), loaded by games with <c>Font.mapPrerenderedFont</c>. Layout:
/// <list type="bullet">
/// <item>the signature <c>TVP pre-rendered font\x1A</c>, a version byte and the character size (2 = UTF-16)</item>
/// <item>the glyph count, the offset of the sorted character list and the offset of the glyph records</item>
/// <item>20-byte glyph records: bitmap offset, width, height, origin x/y, advance x/y, advance, reserved</item>
/// </list>
/// The glyphs are drawn at one fixed size, so advances are already in pixels.
/// </summary>
public sealed class PrerenderedFont : IFontMetrics
{
    private static ReadOnlySpan<byte> Signature => "TVP pre-rendered font\x1A"u8;

    private readonly Dictionary<int, int> _advances;
    private readonly int _fallback;

    private PrerenderedFont(Dictionary<int, int> advances)
    {
        _advances = advances;
        _fallback = advances.GetValueOrDefault('?', advances.Count > 0 ? (int)advances.Values.Average() : 0);
    }

    public int GlyphCount => _advances.Count;

    public static bool IsPrerenderedFont(ReadOnlySpan<byte> data) => data.StartsWith(Signature);

    public static PrerenderedFont Load(byte[] data)
    {
        ReadOnlySpan<byte> span = data;
        if (!IsPrerenderedFont(span) || span.Length < Signature.Length + 14)
        {
            throw new VntException("The file isn't a KiriKiri pre-rendered font (.tft).");
        }

        int position = Signature.Length;
        int characterSize = span[position + 1];
        if (characterSize is not (2 or 4))
        {
            throw new VntException($"The pre-rendered font uses an unknown character size ({characterSize}).");
        }

        uint count = BinaryPrimitives.ReadUInt32LittleEndian(span[(position + 2)..]);
        uint charactersAt = BinaryPrimitives.ReadUInt32LittleEndian(span[(position + 6)..]);
        uint recordsAt = BinaryPrimitives.ReadUInt32LittleEndian(span[(position + 10)..]);
        if (charactersAt + ((ulong)count * (uint)characterSize) > (ulong)span.Length || recordsAt + ((ulong)count * 20) > (ulong)span.Length)
        {
            throw new VntException("The pre-rendered font is damaged.");
        }

        var advances = new Dictionary<int, int>((int)count);
        for (int i = 0; i < count; i++)
        {
            int character = characterSize == 2
                ? BinaryPrimitives.ReadUInt16LittleEndian(span[((int)charactersAt + (i * 2))..])
                : (int)BinaryPrimitives.ReadUInt32LittleEndian(span[((int)charactersAt + (i * 4))..]);
            int record = (int)recordsAt + (i * 20);
            advances[character] = BinaryPrimitives.ReadInt16LittleEndian(span[(record + 12)..]);
        }

        return new PrerenderedFont(advances);
    }

    public bool HasGlyph(int codePoint) => _advances.ContainsKey(codePoint);

    /// <summary>The pixel advance; the font size is ignored because the glyphs were rendered at a fixed size.</summary>
    public double AdvancePixels(int codePoint, double fontSize) => _advances.GetValueOrDefault(codePoint, _fallback);
}
