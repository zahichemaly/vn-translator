using System.Text;

namespace Vnt.SystemNNN;

/// <summary>Shift-JIS, the only encoding the SystemNNN engine reads, and the byte scrambling of its files.</summary>
internal static class NnnText
{
    static NnnText()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        ShiftJis = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        LenientShiftJis = Encoding.GetEncoding(932, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);
    }

    /// <summary>Throws on bytes or characters Shift-JIS can't hold.</summary>
    public static Encoding ShiftJis { get; }

    /// <summary>For reading text that may hold bytes Shift-JIS doesn't define, where a replacement character is fine.</summary>
    public static Encoding LenientShiftJis { get; }

    /// <summary>The text of Shift-JIS bytes, with replacement characters for bytes it doesn't define.</summary>
    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return ShiftJis.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return LenientShiftJis.GetString(bytes);
        }
    }

    /// <summary>The Shift-JIS bytes of a line's text for a patch; <paramref name="id"/> names the line when a character can't be written.</summary>
    public static byte[] Encode(string text, string id)
    {
        try
        {
            return ShiftJis.GetBytes(text);
        }
        catch (EncoderFallbackException ex)
        {
            throw new Vnt.Core.VntException($"The translation of {id} has characters Shift-JIS can't hold: '{ex.CharUnknown}'.", ex);
        }
    }

    /// <summary>
    /// <c>.spt</c> scripts and <c>.fxf</c> settings are stored with every byte XORed with 0xFF; the same call scrambles
    /// and unscrambles.
    /// </summary>
    public static byte[] Scramble(ReadOnlySpan<byte> data)
    {
        byte[] result = new byte[data.Length];
        for (int i = 0; i < data.Length; i++)
        {
            result[i] = (byte)(data[i] ^ 0xFF);
        }

        return result;
    }
}
