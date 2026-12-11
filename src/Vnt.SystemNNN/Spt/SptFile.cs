using System.Buffers.Binary;

namespace Vnt.SystemNNN.Spt;

/// <summary>A command of a script that shows text: a message, or a choice.</summary>
internal abstract record SptCommand;

/// <summary>Shows the text <paramref name="Text"/> (an index into <see cref="SptFile.Texts"/>).</summary>
internal sealed record SptMessage(int Text) : SptCommand;

/// <summary>
/// A choice: its options, and the question shown above them when it has one, as indexes into
/// <see cref="SptFile.Symbols"/>.
/// </summary>
internal sealed record SptChoice(int? Prompt, IReadOnlyList<int> Options) : SptCommand;

/// <summary>
/// A compiled SystemNNN script (<c>.spt</c>), described in dev-docs/games/mindead-blood.md. On disk every byte is
/// XORed with 0xFF. Unscrambled, the file is a chain of records, each <c>[size in 32-bit words][tag words…]</c>, the
/// first being the header.
/// <para>
/// The text and the symbols (labels, file names, variables and the choices' options) are two data sections, each a
/// table of absolute word addresses followed by NUL-terminated Shift-JIS strings padded to 4 bytes. The code names
/// them by index only, so <see cref="Build"/> rewrites the two sections and moves only the header's addresses past
/// them. Unchanged strings keep their original bytes: the compiler left garbage in the padding after each NUL.
/// </para>
/// </summary>
internal sealed class SptFile
{
    /// <summary>The tags that open a data section, before its type.</summary>
    private const uint DataTag = 0x66660001, DataSubTag = 0x55550002;

    /// <summary>The data sections' types: the text, and the symbols.</summary>
    private const uint TextType = 0x44440002, SymbolType = 0x44440001;

    /// <summary>The tag of the commands that show text and choices.</summary>
    private const uint CommandTag = 0x66660006;

    /// <summary>Commands that show one text, named by index: messages, and two other kinds of the same form.</summary>
    private static readonly uint[] MessageCommands = [0x22220001, 0x22220002, 0x22220003];

    private const uint ChoiceCommand = 0x22220006;

    /// <summary>The header's size in words in scripts with text, which have <c>SPTHEADER0</c> at byte 0x30.</summary>
    private const int FullHeader = 0x20;

    /// <summary>
    /// The header's words that hold addresses past the text: the text and symbol tables (0x14, 0x1C), the type-3 table
    /// (0x24), the later sections (0x40–0x58) and the file's end (0x5C). Scripts without text have a shorter header,
    /// with only the first three.
    /// </summary>
    private static readonly int[] AddressFields = [0x14 / 4, 0x1C / 4, 0x24 / 4, 0x40 / 4, 0x44 / 4, 0x48 / 4, 0x50 / 4, 0x54 / 4, 0x58 / 4, 0x5C / 4];

    private static readonly int[] ShortHeaderAddressFields = [0x14 / 4, 0x1C / 4, 0x24 / 4];

    private readonly byte[] _data;
    private readonly (int Start, int Size)? _text;
    private readonly (int Start, int Size)? _symbols;
    private readonly List<byte[]> _textSegments = [];
    private readonly List<byte[]> _symbolSegments = [];

    private SptFile(byte[] data)
    {
        if (data.Length < 8 * 4 || data.Length % 4 != 0)
        {
            throw new InvalidDataException("its size isn't a whole number of 32-bit words");
        }

        _data = data;
        int words = data.Length / 4;
        var records = new List<(int, int)>();
        for (int position = 0; position < words;)
        {
            uint size = Word(position);
            if (size == 0 || size > words - position)
            {
                throw new InvalidDataException($"its chain of records breaks at word 0x{position:X}");
            }

            records.Add((position, (int)size));
            position += (int)size;
        }

        Records = records;
        HeaderSize = (int)Word(0);
        if (HeaderSize < 8)
        {
            throw new InvalidDataException("its header is too short");
        }

        if (HeaderSize == FullHeader && !data.AsSpan(0x30, 10).SequenceEqual("SPTHEADER0"u8))
        {
            throw new InvalidDataException("its header has no SPTHEADER0");
        }

        foreach ((int start, int size) in records)
        {
            if (size >= 4 && Word(start + 1) == DataTag && Word(start + 2) == DataSubTag && Word(start + 3) is TextType or SymbolType)
            {
                bool text = Word(start + 3) == TextType;
                if ((text ? _text : _symbols) is not null)
                {
                    throw new InvalidDataException($"it has two {(text ? "text" : "symbol")} sections");
                }

                if (text)
                {
                    _text = (start, size);
                }
                else
                {
                    _symbols = (start, size);
                }
            }
        }

        Texts = ReadStrings(_text, (int)Word(5), Word(4), _textSegments, "text");
        Symbols = ReadStrings(_symbols, (int)Word(7), Word(6), _symbolSegments, "symbol");
        Commands = ReadCommands();
    }

    /// <summary>The header's size in words.</summary>
    public int HeaderSize { get; }

    /// <summary>Every record: its first word and its size, in words.</summary>
    public IReadOnlyList<(int Start, int Size)> Records { get; }

    /// <summary>The text section's strings, in Shift-JIS, without their NUL.</summary>
    public IReadOnlyList<byte[]> Texts { get; }

    /// <summary>The symbol section's strings, in Shift-JIS, without their NUL.</summary>
    public IReadOnlyList<byte[]> Symbols { get; }

    /// <summary>The commands that show text and choices, in the order of the code.</summary>
    public IReadOnlyList<SptCommand> Commands { get; }

    /// <summary>Reads a script as stored on disk.</summary>
    /// <exception cref="InvalidDataException">It isn't a script this reader understands; the message says why.</exception>
    public static SptFile Read(ReadOnlySpan<byte> file) => new(NnnText.Scramble(file));

    /// <summary>
    /// The script as stored on disk, with these strings in place of its own. Their number can't change. When nothing
    /// changed, it's the original byte for byte.
    /// </summary>
    public byte[] Build(IReadOnlyList<byte[]> texts, IReadOnlyList<byte[]> symbols)
    {
        if (texts.Count != Texts.Count || symbols.Count != Symbols.Count)
        {
            throw new ArgumentException("The number of strings can't change.");
        }

        if (Same(texts, Texts) && Same(symbols, Symbols))
        {
            return NnnText.Scramble(_data);
        }

        if (_text is not (int textStart, int textSize) || _symbols is not (int symbolStart, int symbolSize))
        {
            throw new InvalidDataException("it has no text or no symbol section");
        }

        if (symbolStart != textStart + textSize)
        {
            throw new InvalidDataException("its symbols don't follow its text");
        }

        int oldEnd = symbolStart + symbolSize;
        byte[] newText = Section(TextType, textStart, texts, Texts, _textSegments);
        int newSymbolStart = textStart + newText.Length / 4;
        byte[] newSymbols = Section(SymbolType, newSymbolStart, symbols, Symbols, _symbolSegments);
        int newEnd = newSymbolStart + newSymbols.Length / 4;
        int delta = newEnd - oldEnd;

        byte[] output = new byte[_data.Length + delta * 4];
        _data.AsSpan(0, textStart * 4).CopyTo(output);
        newText.CopyTo(output, textStart * 4);
        newSymbols.CopyTo(output, newSymbolStart * 4);
        _data.AsSpan(oldEnd * 4).CopyTo(output.AsSpan(newEnd * 4));

        uint Move(uint address)
        {
            if (address <= textStart + 4)
            {
                return address; // Before the strings: the text section and its table start where they did.
            }

            if (address == symbolStart || address == symbolStart + 4)
            {
                return (uint)(address - symbolStart + newSymbolStart);
            }

            if (address >= oldEnd)
            {
                return (uint)(address + delta);
            }

            throw new InvalidDataException($"its header points inside the text or the symbols (word 0x{address:X})");
        }

        foreach (int field in HeaderSize >= FullHeader ? AddressFields : ShortHeaderAddressFields)
        {
            if (field < HeaderSize && Word(field) is uint address and not 0)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(field * 4), Move(address));
            }
        }

        return NnnText.Scramble(output);
    }

    private uint Word(int index) => BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(index * 4));

    private List<byte[]> ReadStrings((int Start, int Size)? section, int table, uint count, List<byte[]> segments, string name)
    {
        var strings = new List<byte[]>();
        if (section is not (int start, int size))
        {
            return count == 0 ? strings : throw new InvalidDataException($"it counts {count} {name} strings but has no {name} section");
        }

        if (count > (uint)size || (count > 0 && table != start + 4))
        {
            throw new InvalidDataException($"its {name} table isn't where the header says");
        }

        var addresses = new List<int>((int)count + 1);
        for (int i = 0; i < count; i++)
        {
            addresses.Add((int)Word(table + i));
        }

        addresses.Add(start + size);
        for (int i = 0; i < count; i++)
        {
            if (addresses[i] > addresses[i + 1] || (i == 0 && addresses[0] != table + count))
            {
                throw new InvalidDataException($"its {name} strings aren't stored in the order of their table");
            }

            int from = addresses[i] * 4;
            int to = addresses[i + 1] * 4;
            int end = _data.AsSpan(from, to - from).IndexOf((byte)0);
            if (end < 0)
            {
                throw new InvalidDataException($"its {name} string {i} runs into the next");
            }

            strings.Add(_data[from..(from + end)]);
            segments.Add(_data[from..to]);
        }

        return strings;
    }

    private List<SptCommand> ReadCommands()
    {
        var commands = new List<SptCommand>();
        foreach ((int start, int size) in Records)
        {
            if (size < 4 || Word(start + 1) != CommandTag)
            {
                continue;
            }

            uint command = Word(start + 2);
            if (MessageCommands.Contains(command))
            {
                if (Word(start + 3) < (uint)Texts.Count)
                {
                    commands.Add(new SptMessage((int)Word(start + 3)));
                }
            }
            else if (command == ChoiceCommand)
            {
                // [size][tag][command][count][question, when the last word is 1][options…][choice number][0][0][0][flag]
                uint count = Word(start + 3);
                uint flag = Word(start + size - 1);
                if (flag > 1 || count > (uint)size || size != 9 + count + flag)
                {
                    continue; // Another layout: not one this reader knows.
                }

                int? prompt = flag == 1 ? (int)Word(start + 4) : null;
                var options = new List<int>((int)count);
                for (int i = 0; i < count; i++)
                {
                    options.Add((int)Word(start + 4 + (int)flag + i));
                }

                if (options.All(o => o < Symbols.Count) && (prompt ?? 0) < Symbols.Count)
                {
                    commands.Add(new SptChoice(prompt, options));
                }
            }
        }

        return commands;
    }

    private static byte[] Section(uint type, int start, IReadOnlyList<byte[]> strings, IReadOnlyList<byte[]> originals, List<byte[]> segments)
    {
        int count = strings.Count;
        using var body = new MemoryStream();
        uint[] table = new uint[count];
        for (int i = 0; i < count; i++)
        {
            table[i] = (uint)(start + 4 + count + body.Length / 4);
            if (strings[i].AsSpan().SequenceEqual(originals[i]))
            {
                body.Write(segments[i]); // Its original bytes, padding included.
                continue;
            }

            body.Write(strings[i]);
            body.WriteByte(0);
            while (body.Length % 4 != 0)
            {
                body.WriteByte(0);
            }
        }

        int size = 4 + count + (int)(body.Length / 4);
        byte[] section = new byte[size * 4];
        Span<byte> span = section;
        BinaryPrimitives.WriteUInt32LittleEndian(span, (uint)size);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], DataTag);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], DataSubTag);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], type);
        for (int i = 0; i < count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[(16 + i * 4)..], table[i]);
        }

        body.ToArray().CopyTo(section, 16 + count * 4);
        return section;
    }

    private static bool Same(IReadOnlyList<byte[]> a, IReadOnlyList<byte[]> b)
    {
        for (int i = 0; i < a.Count; i++)
        {
            if (!a[i].AsSpan().SequenceEqual(b[i]))
            {
                return false;
            }
        }

        return true;
    }
}
