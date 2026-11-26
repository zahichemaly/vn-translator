using System.Buffers.Binary;
using System.Text;

namespace Vnt.ShiinaRio.Scn;

/// <summary>Where a piece of interface text is used, shown to translators.</summary>
internal enum ScnTextUse
{
    /// <summary>The text of a Windows message box.</summary>
    MessageBox,

    /// <summary>A message box's title.</summary>
    MessageBoxTitle,

    /// <summary>An item of the window's menu bar.</summary>
    MenuItem,

    /// <summary>Text the script puts together for a message or a menu item.</summary>
    Text,

    /// <summary><c>《選択肢》</c>, the label of the choices the player made, in the text history.</summary>
    ChoiceLabel,
}

/// <summary>One place a piece of interface text is stored in a compiled script: its bytes, without the zero after them.</summary>
internal sealed record ScnString(int Offset, int Length, string Text, ScnTextUse Use);

/// <summary>
/// Finds the Japanese interface text in a Shiina Rio compiled script (<c>.SCN</c>), in the instructions known to show
/// it (dev-docs/games/nukitashi.md, "Interface text"):
/// <list type="bullet">
/// <item><c>80 07</c>, a message box: the text and its title, each a string operand (<c>10</c>, the bytes, a zero).</item>
/// <item><c>AC 08</c>, an item added to the window's menu bar: the text is the fourth operand.</item>
/// <item><c>D1 02</c> and <c>D3 02</c>, text copied or added to a buffer that becomes a menu item or a message: the
/// second operand.</item>
/// <item><c>《選択肢》</c>, the label of choices in the text history: a string in the data after a function, between
/// zeros, in all three test games.</item>
/// </list>
/// Strings are stored inline and every address in the file is absolute, so a translation replaces the Japanese in
/// place: it may take as many bytes as the Japanese did, and is padded with spaces to that length. Text that names
/// something rather than showing it is left out: the engine's own name (the settings section of <c>RIO.INI</c>),
/// registry paths, font names, and the engine's tables that start with <c>_</c>. So are the error messages only
/// developers see, about the scripts' own commands and limits (<see cref="IsForDevelopers"/>).
/// </summary>
internal static partial class ScnStrings
{
    private const byte StringOperand = 0x10;

    public static IReadOnlyList<ScnString> Find(byte[] data)
    {
        var found = new List<ScnString>();
        for (int at = 0; at + 3 <= data.Length; at++)
        {
            ushort opcode = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at));
            switch (opcode)
            {
                case 0x0780:
                    // The title of a message for developers isn't offered either.
                    if (ReadString(data, at + 2) is { } text && ReadString(data, text.Offset + text.Length + 1) is { } title
                        && !(Decode(data.AsSpan(text.Offset, text.Length)) is { } message && IsForDevelopers(message)))
                    {
                        Add(found, data, text, ScnTextUse.MessageBox);
                        Add(found, data, title, ScnTextUse.MessageBoxTitle);
                    }

                    break;
                case 0x08AC:
                    if (SkipOperands(data, at + 2, 3) is { } item && ReadString(data, item) is { } menu)
                    {
                        Add(found, data, menu, ScnTextUse.MenuItem);
                    }

                    break;
                case 0x02D1 or 0x02D3:
                    if (SkipOperands(data, at + 2, 1) is { } second && ReadString(data, second) is { } part)
                    {
                        Add(found, data, part, ScnTextUse.Text);
                    }

                    break;
            }
        }

        int label = data.AsSpan().IndexOf(ChoiceLabel);
        while (label >= 0)
        {
            found.Add(new ScnString(label + 1, ChoiceLabel.Length - 2, ChoiceLabelText, ScnTextUse.ChoiceLabel));
            int next = data.AsSpan(label + 1).IndexOf(ChoiceLabel);
            label = next < 0 ? -1 : label + 1 + next;
        }

        return [.. found.DistinctBy(s => s.Offset).OrderBy(s => s.Offset)];
    }

    private const string ChoiceLabelText = "《選択肢》";

    /// <summary><c>《選択肢》</c> in Shift-JIS, between zeros.</summary>
    private static ReadOnlySpan<byte> ChoiceLabel => [0x00, 0x81, 0x73, 0x91, 0x49, 0x91, 0xF0, 0x8E, 0x88, 0x81, 0x74, 0x00];

    /// <summary>
    /// The <c>.S25</c> pictures the script loads, by file name: string operands such as <c>d\title2.s25</c>, where
    /// the part before the backslash names the archive (<c>d</c> the data archive, <c>u1</c> an update). Tables of
    /// event CGs for the gallery are data, not operands, so they aren't found (dev-docs/games/libra.md,
    /// "Interface pictures").
    /// </summary>
    public static IReadOnlySet<string> PictureNames(byte[] data)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ReadOnlySpan<byte> extension = ".s25"u8;
        for (int at = 0; at + 1 < data.Length; at++)
        {
            if (data[at] != StringOperand)
            {
                continue;
            }

            int zero = Array.IndexOf(data, (byte)0, at + 1);
            int length = zero - at - 1;
            if (zero < 0 || length <= extension.Length || length > 260)
            {
                continue;
            }

            ReadOnlySpan<byte> text = data.AsSpan(at + 1, length);
            if (Ascii.EqualsIgnoreCase(text[^extension.Length..], extension) && !text.ContainsAnyExceptInRange((byte)0x21, (byte)0x7E))
            {
                string path = Encoding.ASCII.GetString(text);
                names.Add(path[(path.LastIndexOf('\\') + 1)..]);
            }
        }

        return names;
    }

    /// <summary>A string operand at <paramref name="at"/>: its bytes' offset and length.</summary>
    private static (int Offset, int Length)? ReadString(byte[] data, int at)
    {
        if (at >= data.Length || data[at] != StringOperand)
        {
            return null;
        }

        int zero = Array.IndexOf(data, (byte)0, at + 1);
        return zero < 0 ? null : (at + 1, zero - at - 1);
    }

    /// <summary>Where the operand after <paramref name="count"/> operands from <paramref name="at"/> starts, or null.</summary>
    private static int? SkipOperands(byte[] data, int at, int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (at >= data.Length)
            {
                return null;
            }

            switch (data[at])
            {
                case 0x04 or 0x84:
                    at += 5;
                    break;
                case 0x08 or 0x0A or 0x0C or 0x0E or 0x88 or 0x8A or 0x8C or 0x8E:
                    at += 3;
                    break;
                case 0x10 or 0x11 or 0x12 or 0x92:
                    int zero = Array.IndexOf(data, (byte)0, at + 1);
                    if (zero < 0)
                    {
                        return null;
                    }

                    at = zero + 1;
                    break;
                default:
                    return null; // An operand type we don't know: the instruction is left alone.
            }
        }

        return at;
    }

    private static void Add(List<ScnString> found, byte[] data, (int Offset, int Length) text, ScnTextUse use)
    {
        if (text.Length > 0 && Decode(data.AsSpan(text.Offset, text.Length)) is { } decoded && IsInterfaceText(decoded) && !IsForDevelopers(decoded))
        {
            found.Add(new ScnString(text.Offset, text.Length, decoded, use));
        }
    }

    /// <summary>The text, or null when it isn't printable Shift-JIS.</summary>
    internal static string? Decode(ReadOnlySpan<byte> bytes)
    {
        try
        {
            string text = RioText.ShiftJis.GetString(bytes);
            return text.Length > 0 && text.All(c => c >= ' ') ? text : null;
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>
    /// An error message about the scripts themselves, which players don't see: it names a script command (<c>$EX,8:…</c>),
    /// says <c>ERROR</c>, or ends with エラー (error) or オーバー (over the limit), maybe numbered, such as
    /// <c>emotionコマンドエラー</c> or <c>アクションキューバッファオーバー(1)</c>. Messages for players say what to do
    /// instead, such as inserting the disc.
    /// </summary>
    internal static bool IsForDevelopers(string text) =>
        text.StartsWith('$')
        || text.Contains("ERROR", StringComparison.Ordinal)
        || DeveloperEnding().IsMatch(text);

    [System.Text.RegularExpressions.GeneratedRegex(@"(エラー|オーバー)\s*(\(\d+\)|:\d+)?$")]
    private static partial System.Text.RegularExpressions.Regex DeveloperEnding();

    /// <summary>Japanese the player sees: kana or kanji, and not one of the names the engine uses as keys.</summary>
    private static bool IsInterfaceText(string text) =>
        text.Any(c => c is (>= '぀' and <= 'ヿ') or (>= '一' and <= '鿿'))
        && !text.StartsWith('_')
        && !text.Contains('\\', StringComparison.Ordinal)
        && !text.Contains("椎名里緒", StringComparison.Ordinal)
        && !text.EndsWith("ゴシック", StringComparison.Ordinal)
        && !text.EndsWith("明朝", StringComparison.Ordinal);
}
