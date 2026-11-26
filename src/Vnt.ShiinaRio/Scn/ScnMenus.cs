using System.Buffers.Binary;
using System.Text;

namespace Vnt.ShiinaRio.Scn;

/// <summary>One option of a choice menu: its text and, in engine 2.50, the value byte stored before it.</summary>
internal sealed record ScnOption(byte? Value, string Text);

/// <summary>
/// A choice menu in a compiled <c>.SCN</c> script: a data block the code jumps over, from <see cref="Start"/> to
/// <see cref="End"/>, and the places that point at it (<see cref="References"/>, each the offset of an address
/// operand: <c>0x84</c> and 4 bytes).
/// </summary>
internal sealed record ScnMenu(int Start, int End, IReadOnlyList<ScnOption> Options, IReadOnlyList<int> References);

/// <summary>
/// Finds the choice menus of a Shiina Rio compiled script (dev-docs/games/bloody-rondo.md and dev-docs/games/libra.md, "Choices"). The
/// bytecode keeps a menu's options as data inline, jumped over:
/// <code>
/// 58 02 84 [end]                 goto end (absolute offset in the file)
/// 02 実は彼女なんだ 00 ただの従妹だ 00    the block: a count, then the options (2.48)
/// 03 00 Go with Mari. 00 01 …    in 2.50 each option has a value byte first
/// 8E 03 84 [block] 92 p 00       p := the block's address; the menu instruction (83 02) reads it
/// </code>
/// Every address in the file is absolute, so making a block longer would move everything after it. The block is
/// found only through its address, though, so a translated one goes at the end of the file and the address is
/// repointed: nothing moves (<see cref="RioScnScriptFormat"/>).
/// </summary>
internal static class ScnMenus
{
    private const int GotoLength = 7;
    private const byte Address = 0x84;
    private const int MostOptions = 9;

    private static ReadOnlySpan<byte> Goto => [0x58, 0x02, Address];

    public static IReadOnlyList<ScnMenu> Find(byte[] data)
    {
        var menus = new List<ScnMenu>();
        int at = data.AsSpan().IndexOf(Goto);
        while (at >= 0)
        {
            if (Read(data, at) is { } menu)
            {
                menus.Add(menu);
            }

            int next = data.AsSpan(at + 1).IndexOf(Goto);
            at = next < 0 ? -1 : at + 1 + next;
        }

        return menus;
    }

    /// <summary>The block after a goto at <paramref name="at"/>, when it holds a menu that something points at.</summary>
    private static ScnMenu? Read(byte[] data, int at)
    {
        if (at + GotoLength > data.Length)
        {
            return null;
        }

        int start = at + GotoLength;
        uint end = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at + 3));
        if (end <= start || end > data.Length || data[start] is 0 or > MostOptions)
        {
            return null;
        }

        IReadOnlyList<ScnOption>? options = Options(data, start, (int)end, valued: false) ?? Options(data, start, (int)end, valued: true);
        if (options is null)
        {
            return null;
        }

        List<int> references = FindAddress(data, start);
        return references.Count == 0 ? null : new ScnMenu(start, (int)end, options, references);
    }

    /// <summary>The options of a block in one of the two layouts, or null when the block isn't one.</summary>
    private static IReadOnlyList<ScnOption>? Options(byte[] data, int start, int end, bool valued)
    {
        var options = new List<ScnOption>();
        int pos = start + 1;
        for (int i = 0; i < data[start]; i++)
        {
            byte? value = null;
            if (valued)
            {
                if (pos >= end)
                {
                    return null;
                }

                value = data[pos++];
            }

            int zero = Array.IndexOf(data, (byte)0, pos, end - pos);
            if (zero <= pos || Decode(data.AsSpan(pos, zero - pos)) is not { } text)
            {
                return null;
            }

            options.Add(new ScnOption(value, text));
            pos = zero + 1;
        }

        return pos == end ? options : null;
    }

    private static string? Decode(ReadOnlySpan<byte> bytes)
    {
        try
        {
            string text = RioText.ShiftJis.GetString(bytes);
            return text.Any(c => c < ' ') ? null : text;
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>Every address operand (<c>0x84</c> and 4 bytes) holding <paramref name="address"/>.</summary>
    private static List<int> FindAddress(byte[] data, int address)
    {
        Span<byte> needle = stackalloc byte[5];
        needle[0] = Address;
        BinaryPrimitives.WriteInt32LittleEndian(needle[1..], address);
        var found = new List<int>();
        int at = data.AsSpan().IndexOf(needle);
        while (at >= 0)
        {
            found.Add(at);
            int next = data.AsSpan(at + 1).IndexOf(needle);
            at = next < 0 ? -1 : at + 1 + next;
        }

        return found;
    }

    /// <summary>
    /// The script with <paramref name="replacements"/> (menu → its new options) appended as new blocks at the end and
    /// every reference to each old block repointed at its new one. The old blocks stay as unused data, so no other
    /// address changes. Without replacements the bytes come back unchanged.
    /// </summary>
    public static byte[] Replace(byte[] data, IReadOnlyList<(ScnMenu Menu, IReadOnlyList<byte[]> Options)> replacements)
    {
        using var output = new MemoryStream(data.Length + 256);
        output.Write(data);
        byte[] result;
        var pointers = new List<(int At, int Address)>();
        foreach ((ScnMenu menu, IReadOnlyList<byte[]> options) in replacements)
        {
            int address = checked((int)output.Length);
            output.WriteByte((byte)options.Count);
            for (int i = 0; i < options.Count; i++)
            {
                if (menu.Options[i].Value is { } value)
                {
                    output.WriteByte(value);
                }

                output.Write(options[i]);
                output.WriteByte(0);
            }

            pointers.AddRange(menu.References.Select(at => (at, address)));
        }

        result = output.ToArray();
        foreach ((int at, int address) in pointers)
        {
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(at + 1), address);
        }

        return result;
    }
}
