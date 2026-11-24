using System.Text;

namespace Vnt.ShiinaRio;

/// <summary>Shift-JIS, the only encoding the Shiina Rio engine reads.</summary>
internal static class RioText
{
    static RioText()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        ShiftJis = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        LenientShiftJis = Encoding.GetEncoding(932, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);
    }

    /// <summary>Throws on bytes or characters Shift-JIS can't hold.</summary>
    public static Encoding ShiftJis { get; }

    /// <summary>For names and settings, where a replacement character is better than an error.</summary>
    public static Encoding LenientShiftJis { get; }
}
