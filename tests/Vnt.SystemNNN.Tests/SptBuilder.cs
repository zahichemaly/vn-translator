using System.Buffers.Binary;

namespace Vnt.SystemNNN.Tests;

/// <summary>
/// Builds small <c>.spt</c> scripts laid out like MinDeaD BlooD's (dev-docs/games/mindead-blood.md): a header of 0x20
/// words with <c>SPTHEADER0</c>, a code record, the text and symbol sections, a choice, the messages, and a last
/// record. The header points past the strings (0x40 at the choice, 0x5C at the file's end), so a rebuild must move
/// those. The padding after each string's NUL is 0xCC, as garbage the compiler left.
/// </summary>
internal sealed class SptBuilder
{
    public List<string> Texts { get; } = [];

    public List<string> Symbols { get; } = [];

    /// <summary>The choice: its question's symbol (or null) and its options' symbols.</summary>
    public (int? Prompt, int[] Options)? Choice { get; set; }

    /// <summary>A script's commands as text, to compare two scripts' code.</summary>
    public static string[] Describe(Spt.SptFile script) =>
    [
        .. script.Commands.Select(c => c switch
        {
            Spt.SptChoice choice => $"choice {choice.Prompt} {string.Join(",", choice.Options)}",
            _ => c.ToString()!,
        }),
    ];

    /// <summary>The scrambled script, as stored on disk.</summary>
    public byte[] Build()
    {
        var words = new List<uint>(new uint[0x20]);
        words[0] = 0x20;
        words.AddRange([3, 0x12345678, 0xABCDEF01]); // A code record before the strings.

        int textStart = words.Count;
        words.AddRange(Section(0x44440002, textStart, Texts));
        int symbolStart = words.Count;
        words.AddRange(Section(0x44440001, symbolStart, Symbols));

        int choiceAt = words.Count;
        if (Choice is { } choice)
        {
            (int? question, int[] options) = choice;
            uint flag = question is null ? 0u : 1u;
            words.AddRange([(uint)(9 + options.Length + flag), 0x66660006, 0x22220006, (uint)options.Length]);
            if (question is int q)
            {
                words.Add((uint)q);
            }

            words.AddRange(options.Select(o => (uint)o));
            words.AddRange([1, 0, 0, 0, flag]);
        }

        for (int i = 0; i < Texts.Count; i++)
        {
            words.AddRange([6, 0x66660006, 0x22220001, (uint)i, (uint)(i + 1), 0]);
        }

        words.AddRange([2, 0x77770001]);

        words[4] = (uint)Texts.Count;
        words[5] = (uint)(textStart + 4);
        words[6] = (uint)Symbols.Count;
        words[7] = (uint)(symbolStart + 4);
        words[0x40 / 4] = (uint)choiceAt;
        words[0x5C / 4] = (uint)words.Count;

        byte[] data = new byte[words.Count * 4];
        for (int i = 0; i < words.Count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(i * 4), words[i]);
        }

        "SPTHEADER0"u8.CopyTo(data.AsSpan(0x30));
        return NnnText.Scramble(data);
    }

    /// <summary>A data section: its tags, the table of word addresses, then the strings padded with 0xCC.</summary>
    private static List<uint> Section(uint type, int start, List<string> strings)
    {
        var body = new List<byte>();
        var table = new List<uint>();
        foreach (string s in strings)
        {
            table.Add((uint)(start + 4 + strings.Count + body.Count / 4));
            body.AddRange(NnnText.ShiftJis.GetBytes(s));
            body.Add(0);
            while (body.Count % 4 != 0)
            {
                body.Add(0xCC);
            }
        }

        var section = new List<uint> { (uint)(4 + strings.Count + body.Count / 4), 0x66660001, 0x55550002, type };
        section.AddRange(table);
        for (int i = 0; i < body.Count; i += 4)
        {
            section.Add(BinaryPrimitives.ReadUInt32LittleEndian(body.ToArray().AsSpan(i)));
        }

        return section;
    }
}
