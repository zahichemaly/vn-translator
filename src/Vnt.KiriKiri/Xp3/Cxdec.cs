using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using Vnt.Core;

namespace Vnt.KiriKiri.Xp3;

/// <summary>
/// One game's settings for cxdec, the archive encryption many KiriKiri 2 games keep in a <c>.tpm</c> plugin. With the
/// plugin's control block, they shape the small programs cxdec generates. GARbro calls them a CxScheme. vnt works them
/// out from the game's own files (<see cref="CxdecKeySearch"/>).
/// </summary>
/// <param name="Mask">With <paramref name="Offset"/>, where a file's second key takes over: <c>(hash &amp; Mask) + Offset</c>.</param>
/// <param name="PrologOrder">Which of 3 ways a program's innermost step loads its value, for each random choice.</param>
/// <param name="OddBranchOrder">Which of 6 ways two values are combined, for each random choice.</param>
/// <param name="EvenBranchOrder">Which of 8 ways a value is changed, for each random choice.</param>
public sealed record CxdecScheme(uint Mask, uint Offset, byte[] PrologOrder, byte[] OddBranchOrder, byte[] EvenBranchOrder);

/// <summary>A game's <c>.tpm</c> plugin with a cxdec control block.</summary>
/// <param name="Path">The plugin, relative to the game folder.</param>
/// <param name="ControlBlock">Its 4 KB control block, as stored.</param>
public sealed record CxdecPlugin(string Path, byte[] ControlBlock)
{
    /// <summary>The control block's size: 1,024 words.</summary>
    public const int ControlBlockSize = 0x1000;

    private const long MaxPluginSize = 64L * 1024 * 1024;

    /// <summary>The game folder's first <c>.tpm</c> plugin with a control block, or null when none has one.</summary>
    public static CxdecPlugin? Find(string gameDirectory)
    {
        if (!Directory.Exists(gameDirectory))
        {
            return null;
        }

        foreach (string plugin in Directory.EnumerateFiles(gameDirectory, "*.tpm", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (new FileInfo(plugin).Length <= MaxPluginSize && FindControlBlock(File.ReadAllBytes(plugin)) is { } block)
                {
                    return new CxdecPlugin(System.IO.Path.GetRelativePath(gameDirectory, plugin), block);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // An unreadable plugin is skipped like one without a control block.
            }
        }

        return null;
    }

    /// <summary>
    /// The control block in a plugin, or null: 4 KB on a 4-byte boundary that start with the plugin's warning
    /// " Encryption control block -- Statically or dynamically, …".
    /// </summary>
    public static byte[]? FindControlBlock(ReadOnlySpan<byte> plugin)
    {
        ReadOnlySpan<byte> signature = " Encryption control block"u8;
        for (int i = 0; i + ControlBlockSize <= plugin.Length; i += 4)
        {
            if (plugin.Slice(i, signature.Length).SequenceEqual(signature))
            {
                return plugin.Slice(i, ControlBlockSize).ToArray();
            }
        }

        return null;
    }

    /// <summary>The block as the programs read it: 1,024 little-endian words.</summary>
    internal static uint[] Words(byte[] controlBlock)
    {
        uint[] words = MemoryMarshal.Cast<byte, uint>(controlBlock).ToArray();
        if (!BitConverter.IsLittleEndian)
        {
            BinaryPrimitives.ReverseEndianness(words, words);
        }

        return words;
    }
}

/// <summary>
/// cxdec's decryption, which also encrypts: it XORs. Ported from GARbro's CxEncryption
/// (ArcFormats/KiriKiri/KiriKiriCx.cs, MIT; see THIRD-PARTY-NOTICES.md).
/// <para>
/// The game decrypts each file after decompressing it, knowing only the file's hash (its Adler-32 in the archive
/// index) and the position. The hash picks one of 128 generated programs and is its argument; the program's results
/// give one byte that every byte is XORed with, and two positions below 64 KiB that get one more byte each. A second
/// key, <c>(hash &gt;&gt; 16) ^ hash</c>, does the same from <c>(hash &amp; Mask) + Offset</c> on.
/// </para>
/// <para>
/// The control block usually comes from the game's plugin. Some plugins keep the real one hidden and build it while
/// the game runs (Nikuniku); for those, GARbro's database has a copy (<see cref="CxdecKnownBlocks"/>).
/// </para>
/// <para>
/// A project keeps the keys it found in <c>keys/xp3-cxdec.key</c>: the archives are read with them, and our patch is
/// encrypted with them so the game reads it.
/// </para>
/// </summary>
public sealed class CxdecCipher
{
    /// <summary>Version 2 keeps the plugin's own block and the source beside the block the programs read.</summary>
    private const byte FormatVersion = 2;
    private static readonly byte[] Magic = "VNTC"u8.ToArray();

    private readonly CxdecProgram[] _programs = new CxdecProgram[CxdecProgram.Count];

    /// <summary>The keys with the plugin's own control block.</summary>
    public CxdecCipher(CxdecScheme scheme, CxdecPlugin plugin)
        : this(scheme, plugin.ControlBlock, plugin)
    {
    }

    /// <param name="controlBlock">The 4 KB the programs read.</param>
    /// <param name="plugin">The game's plugin with a control block, which tells the game apart; null when it has none.</param>
    /// <param name="source">Where the control block and settings came from, when not the plugin: a game in GARbro's database.</param>
    public CxdecCipher(CxdecScheme scheme, byte[] controlBlock, CxdecPlugin? plugin, string? source = null)
    {
        if (controlBlock.Length != CxdecPlugin.ControlBlockSize)
        {
            throw new ArgumentException($"A control block has {CxdecPlugin.ControlBlockSize} bytes.", nameof(controlBlock));
        }

        Scheme = scheme;
        ControlBlock = controlBlock;
        Plugin = plugin;
        Source = source;
        uint[] words = CxdecPlugin.Words(controlBlock);
        var orders = CxdecOrders.From(scheme);
        var builder = new CxdecProgramBuilder();
        for (uint seed = 0; seed < _programs.Length; seed++)
        {
            if (!builder.Build(seed, orders))
            {
                throw new ArgumentException("The scheme leaves an order open.", nameof(scheme));
            }

            _programs[seed] = new CxdecProgram([.. builder.Code], words);
        }
    }

    public CxdecScheme Scheme { get; }

    /// <summary>The control block the programs read.</summary>
    public byte[] ControlBlock { get; }

    /// <summary>The game's plugin with a control block, which ties the keys to the game; null when it has none.</summary>
    public CxdecPlugin? Plugin { get; }

    /// <summary>The game in GARbro's database the keys came from, or null when they came from the plugin.</summary>
    public string? Source { get; }

    /// <summary>The keys in messages: whose they are.</summary>
    public string Describe() => Source is not null
        ? $"the cxdec keys of {Source} from GARbro's database"
        : $"the cxdec keys of {Plugin?.Path ?? "the game's plugin"}";

    /// <summary>Where a project keeps the game's cxdec keys: <c>keys/xp3-cxdec.key</c>.</summary>
    public static string PathFor(string projectDirectory) => Path.Combine(projectDirectory, "keys", "xp3-cxdec.key");

    /// <summary>
    /// Decrypts or encrypts part of a file: <paramref name="data"/> starts at <paramref name="position"/> in the file
    /// whose hash (Adler-32 in the archive index) is <paramref name="hash"/>.
    /// </summary>
    public void Apply(uint hash, long position, Span<byte> data)
    {
        long boundary = (hash & Scheme.Mask) + Scheme.Offset;
        if (position < boundary)
        {
            int length = (int)Math.Min(boundary - position, data.Length);
            Decode(hash, position, data[..length]);
            position += length;
            data = data[length..];
        }

        if (data.Length > 0)
        {
            Decode((hash >> 16) ^ hash, position, data);
        }
    }

    /// <summary>The two results of the program a key picks: GARbro's ExecuteXCode.</summary>
    internal (uint Ret1, uint Ret2) Run(uint key)
    {
        CxdecProgram program = _programs[key & CxdecProgram.SeedMask];
        uint argument = key >> 7;
        return (program.Execute(argument), program.Execute(~argument));
    }

    private void Decode(uint key, long position, Span<byte> data)
    {
        (uint ret1, uint ret2) = Run(key);
        uint key1 = ret2 >> 16;
        uint key2 = ret2 & 0xffff;
        byte key3 = (byte)ret1;
        if (key1 == key2)
        {
            key2++;
        }

        if (key3 == 0)
        {
            key3 = 1;
        }

        if (key2 >= position && key2 < position + data.Length)
        {
            data[(int)(key2 - position)] ^= (byte)(ret1 >> 16);
        }

        if (key1 >= position && key1 < position + data.Length)
        {
            data[(int)(key1 - position)] ^= (byte)(ret1 >> 8);
        }

        Xor(data, key3);
    }

    private static void Xor(Span<byte> data, byte value)
    {
        ulong pattern = value * 0x0101010101010101UL;
        Span<ulong> words = MemoryMarshal.Cast<byte, ulong>(data);
        for (int i = 0; i < words.Length; i++)
        {
            words[i] ^= pattern;
        }

        for (int i = words.Length * sizeof(ulong); i < data.Length; i++)
        {
            data[i] ^= value;
        }
    }

    /// <summary>
    /// The keys a project keeps for this game: null when the project has none, or when they belong to another plugin
    /// than the game folder's (the game moved, or another game was set).
    /// </summary>
    public static CxdecCipher? ForGame(string gameDirectory, string? projectDirectory)
    {
        if (projectDirectory is null || Load(projectDirectory) is not { } saved)
        {
            return null;
        }

        CxdecPlugin? plugin = CxdecPlugin.Find(gameDirectory);
        bool same = (plugin, saved.Plugin) switch
        {
            (null, null) => true,
            ({ } current, { } kept) => current.ControlBlock.AsSpan().SequenceEqual(kept.ControlBlock),
            _ => false,
        };
        return same ? saved : null;
    }

    /// <summary>The project's cxdec keys, or null when it has none.</summary>
    public static CxdecCipher? Load(string projectDirectory)
    {
        string path = PathFor(projectDirectory);
        if (!File.Exists(path))
        {
            return null;
        }

        byte[] data = File.ReadAllBytes(path);
        try
        {
            if (!data.AsSpan(0, Magic.Length).SequenceEqual(Magic) || data[Magic.Length] != FormatVersion)
            {
                throw new InvalidDataException();
            }

            int position = Magic.Length + 1;
            string ReadText()
            {
                int length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(position));
                string text = Encoding.UTF8.GetString(data, position + 2, length);
                position += 2 + length;
                return text;
            }

            byte[] ReadBytes(int count)
            {
                byte[] bytes = data[position..(position + count)];
                position += count;
                return bytes;
            }

            string pluginPath = ReadText();
            byte[]? pluginBlock = data[position++] != 0 ? ReadBytes(CxdecPlugin.ControlBlockSize) : null;
            string source = ReadText();
            uint mask = BinaryPrimitives.ReadUInt32LittleEndian(ReadBytes(4));
            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(ReadBytes(4));
            var scheme = new CxdecScheme(mask, offset, ReadBytes(3), ReadBytes(6), ReadBytes(8));
            byte[] controlBlock = ReadBytes(CxdecPlugin.ControlBlockSize);
            if (position != data.Length)
            {
                throw new InvalidDataException();
            }

            return new CxdecCipher(
                scheme, controlBlock, pluginBlock is null ? null : new CxdecPlugin(pluginPath, pluginBlock), source.Length == 0 ? null : source);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IndexOutOfRangeException)
        {
            throw new VntException($"{path} is damaged. Delete it and run 'vnt unpack' again to work out the game's keys.", ex);
        }
    }

    /// <summary>
    /// Saves the settings and the control block, so <c>repack</c> can encrypt without the game folder, and the game's
    /// plugin, which ties them to the game.
    /// </summary>
    public async Task SaveAsync(string projectDirectory, CancellationToken cancellationToken)
    {
        using var output = new MemoryStream();
        Span<byte> number = stackalloc byte[4];
        void WriteText(string text, Span<byte> buffer)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            BinaryPrimitives.WriteUInt16LittleEndian(buffer, (ushort)bytes.Length);
            output.Write(buffer[..2]);
            output.Write(bytes);
        }

        output.Write(Magic);
        output.WriteByte(FormatVersion);
        WriteText(Plugin?.Path ?? "", number);
        output.WriteByte(Plugin is null ? (byte)0 : (byte)1);
        if (Plugin is not null)
        {
            output.Write(Plugin.ControlBlock);
        }

        WriteText(Source ?? "", number);
        BinaryPrimitives.WriteUInt32LittleEndian(number, Scheme.Mask);
        output.Write(number);
        BinaryPrimitives.WriteUInt32LittleEndian(number, Scheme.Offset);
        output.Write(number);
        output.Write(Scheme.PrologOrder);
        output.Write(Scheme.OddBranchOrder);
        output.Write(Scheme.EvenBranchOrder);
        output.Write(ControlBlock);

        string path = PathFor(projectDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        await File.WriteAllBytesAsync(temporary, output.ToArray(), cancellationToken);
        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>One of cxdec's 128 programs, ready to run: GARbro's CxProgram.</summary>
internal sealed class CxdecProgram(uint[] code, uint[] controlBlock)
{
    /// <summary>How many programs there are; a key's low 7 bits pick one.</summary>
    public const int Count = 0x80;

    public const uint SeedMask = Count - 1;

    public uint Execute(uint argument) => Execute(code, controlBlock, argument);

    /// <summary>Runs a program's instructions (<see cref="CxdecProgramBuilder"/>) on one argument.</summary>
    public static uint Execute(ReadOnlySpan<uint> code, uint[] controlBlock, uint argument)
    {
        uint eax = 0, ebx = 0, ecx = 0, edi = 0, operand = 0;
        Span<uint> stack = stackalloc uint[32];
        int depth = 0;
        for (int i = 0; i < code.Length; i++)
        {
            uint instruction = code[i];
            if ((instruction & CxdecProgramBuilder.Immediate) != 0)
            {
                operand = code[++i];
            }

            switch (instruction)
            {
                case CxdecProgramBuilder.MovEdiArg: edi = argument; break;
                case CxdecProgramBuilder.PushEbx: stack[depth++] = ebx; break;
                case CxdecProgramBuilder.PopEbx: ebx = stack[--depth]; break;
                case CxdecProgramBuilder.PushEcx: stack[depth++] = ecx; break;
                case CxdecProgramBuilder.PopEcx: ecx = stack[--depth]; break;
                case CxdecProgramBuilder.MovEbxEax: ebx = eax; break;
                case CxdecProgramBuilder.MovEaxEdi: eax = edi; break;
                case CxdecProgramBuilder.MovEcxEbx: ecx = ebx; break;
                case CxdecProgramBuilder.AndEcx0F: ecx &= 0x0f; break;
                case CxdecProgramBuilder.ShrEbx1: ebx >>= 1; break;
                case CxdecProgramBuilder.ShlEax1: eax <<= 1; break;
                case CxdecProgramBuilder.ShrEaxCl: eax >>= (int)ecx; break;
                case CxdecProgramBuilder.ShlEaxCl: eax <<= (int)ecx; break;
                case CxdecProgramBuilder.OrEaxEbx: eax |= ebx; break;
                case CxdecProgramBuilder.NotEax: eax = ~eax; break;
                case CxdecProgramBuilder.NegEax: eax = 0 - eax; break;
                case CxdecProgramBuilder.DecEax: eax--; break;
                case CxdecProgramBuilder.IncEax: eax++; break;
                case CxdecProgramBuilder.AddEaxEbx: eax += ebx; break;
                case CxdecProgramBuilder.SubEaxEbx: eax -= ebx; break;
                case CxdecProgramBuilder.ImulEaxEbx: eax *= ebx; break;
                case CxdecProgramBuilder.AddEaxImmediate: eax += operand; break;
                case CxdecProgramBuilder.SubEaxImmediate: eax -= operand; break;
                case CxdecProgramBuilder.AndEbxImmediate: ebx &= operand; break;
                case CxdecProgramBuilder.AndEaxImmediate: eax &= operand; break;
                case CxdecProgramBuilder.XorEaxImmediate: eax ^= operand; break;
                case CxdecProgramBuilder.MovEaxImmediate: eax = operand; break;

                // GARbro inverts the block when it reads it and again here; vnt keeps it as stored.
                case CxdecProgramBuilder.MovEaxIndirect: eax = controlBlock[eax]; break;
                case CxdecProgramBuilder.Retn: return eax;
                default: throw new InvalidOperationException($"Unknown cxdec instruction {instruction}.");
            }
        }

        throw new InvalidOperationException("A cxdec program has no return.");
    }
}

/// <summary>
/// A scheme's three orders, each slot a choice or -1 while <see cref="CxdecKeySearch"/> hasn't chosen it.
/// </summary>
internal sealed class CxdecOrders
{
    public int[] Prolog { get; } = [-1, -1, -1];

    public int[] Odd { get; } = [-1, -1, -1, -1, -1, -1];

    public int[] Even { get; } = [-1, -1, -1, -1, -1, -1, -1, -1];

    /// <summary>The slots of one kind: 0 prolog, 1 odd branch, 2 even branch.</summary>
    public int[] Slots(int kind) => kind switch { 0 => Prolog, 1 => Odd, _ => Even };

    public static CxdecOrders From(CxdecScheme scheme)
    {
        var orders = new CxdecOrders();
        for (int i = 0; i < 3; i++)
        {
            orders.Prolog[i] = scheme.PrologOrder[i];
        }

        for (int i = 0; i < 6; i++)
        {
            orders.Odd[i] = scheme.OddBranchOrder[i];
        }

        for (int i = 0; i < 8; i++)
        {
            orders.Even[i] = scheme.EvenBranchOrder[i];
        }

        return orders;
    }

    public CxdecOrders Clone()
    {
        var copy = new CxdecOrders();
        Prolog.CopyTo(copy.Prolog, 0);
        Odd.CopyTo(copy.Odd, 0);
        Even.CopyTo(copy.Even, 0);
        return copy;
    }

    /// <summary>A scheme of these orders, or null while a slot is open.</summary>
    public CxdecScheme? ToScheme(uint mask, uint offset) =>
        Prolog.Concat(Odd).Concat(Even).Any(v => v < 0)
            ? null
            : new CxdecScheme(mask, offset, [.. Prolog.Select(v => (byte)v)], [.. Odd.Select(v => (byte)v)], [.. Even.Select(v => (byte)v)]);
}

/// <summary>
/// GARbro's code generator for cxdec (CxEncryption's EmitCode and the methods it calls). It writes x86 code of at
/// most 128 bytes from a pseudo-random sequence seeded with the program's number; the scheme's orders map its random
/// choices to instructions. A program too long for five levels of nesting is tried again with fewer, continuing the
/// same random sequence. vnt keeps the instructions and runs them itself (<see cref="CxdecProgram"/>).
/// </summary>
internal sealed class CxdecProgramBuilder
{
    public const uint Immediate = 0x100;

    // Instructions, numbered as GARbro numbers them; those at 0x100 and above take the next word as their operand.
    public const uint Retn = 1, MovEdiArg = 2, PushEbx = 3, PopEbx = 4, PushEcx = 5, PopEcx = 6, MovEbxEax = 8,
        MovEcxEbx = 9, MovEaxEdi = 11, MovEaxIndirect = 12, AddEaxEbx = 13, SubEaxEbx = 14, ImulEaxEbx = 15,
        AndEcx0F = 16, ShrEbx1 = 17, ShlEax1 = 18, ShrEaxCl = 19, ShlEaxCl = 20, OrEaxEbx = 21, NotEax = 22, NegEax = 23,
        DecEax = 24, IncEax = 25, MovEaxImmediate = 0x101, AndEbxImmediate = 0x102, AndEaxImmediate = 0x103,
        XorEaxImmediate = 0x104, AddEaxImmediate = 0x105, SubEaxImmediate = 0x106;

    private const int LengthLimit = 0x80;

    private CxdecOrders _orders = new();
    private uint _seed;
    private int _length;

    /// <summary>The instructions of the last program built.</summary>
    public List<uint> Code { get; } = new(LengthLimit);

    /// <summary>When <see cref="Build"/> stopped at an open slot: its kind (see <see cref="CxdecOrders.Slots"/>) and index.</summary>
    public (int Kind, int Index) OpenSlot { get; private set; }

    /// <summary>Builds program <paramref name="seed"/>; false when it needs a slot the orders leave open (<see cref="OpenSlot"/>).</summary>
    public bool Build(uint seed, CxdecOrders orders)
    {
        _orders = orders;
        _seed = seed;
        OpenSlot = (-1, -1);
        for (int stage = 5; stage > 0; stage--)
        {
            _length = 0;
            Code.Clear();
            if (EmitCode(stage))
            {
                return true;
            }

            if (OpenSlot.Kind >= 0)
            {
                return false;
            }
        }

        throw new InvalidOperationException($"cxdec program {seed} doesn't fit in {LengthLimit} bytes.");
    }

    // Push the registers, read the argument, the body, pop the registers, return.
    private bool EmitCode(int stage) => EmitNop(5) && Emit(MovEdiArg, 4) && EmitBody(stage) && EmitNop(5) && Emit(Retn);

    private uint NextRandom()
    {
        uint previous = _seed;
        _seed = (1103515245 * previous) + 12345;
        return _seed ^ (previous << 16) ^ (previous >> 16);
    }

    /// <summary>The choice in a slot, or -1 after recording it as the open slot.</summary>
    private int Choose(int kind, uint index)
    {
        int choice = _orders.Slots(kind)[index];
        if (choice < 0)
        {
            OpenSlot = (kind, (int)index);
        }

        return choice;
    }

    private bool EmitNop(int length)
    {
        if (_length + length > LengthLimit)
        {
            return false;
        }

        _length += length;
        return true;
    }

    private bool Emit(uint instruction, int length = 1)
    {
        if (_length + length > LengthLimit)
        {
            return false;
        }

        _length += length;
        Code.Add(instruction);
        return true;
    }

    private bool EmitWord(uint value)
    {
        if (_length + 4 > LengthLimit)
        {
            return false;
        }

        _length += 4;
        Code.Add(value);
        return true;
    }

    private bool EmitRandom() => EmitWord(NextRandom());

    private bool EmitBody(int stage)
    {
        if (stage == 1)
        {
            return EmitProlog();
        }

        if (!Emit(PushEbx))
        {
            return false;
        }

        if (!((NextRandom() & 1) != 0 ? EmitBody(stage - 1) : EmitBody2(stage - 1)))
        {
            return false;
        }

        if (!Emit(MovEbxEax, 2))
        {
            return false;
        }

        if (!((NextRandom() & 1) != 0 ? EmitBody(stage - 1) : EmitBody2(stage - 1)))
        {
            return false;
        }

        return EmitOddBranch() && Emit(PopEbx);
    }

    private bool EmitBody2(int stage)
    {
        if (stage == 1)
        {
            return EmitProlog();
        }

        bool written = (NextRandom() & 1) != 0 ? EmitBody(stage - 1) : EmitBody2(stage - 1);
        return written && EmitEvenBranch();
    }

    private bool EmitProlog() => Choose(0, NextRandom() % 3) switch
    {
        < 0 => false,

        // mov esi, controlBlock; mov eax, [esi + (random & 0x3ff) * 4]
        2 => EmitNop(5) && Emit(MovEaxImmediate, 2) && EmitWord(NextRandom() & 0x3ff) && Emit(MovEaxIndirect, 0),
        1 => Emit(MovEaxEdi, 2),
        _ => Emit(MovEaxImmediate) && EmitRandom(),
    };

    private bool EmitEvenBranch()
    {
        switch (Choose(2, NextRandom() & 7))
        {
            case < 0:
                return false;
            case 0:
                return Emit(NotEax, 2);
            case 1:
                return Emit(DecEax);
            case 2:
                return Emit(NegEax, 2);
            case 3:
                return Emit(IncEax);
            case 4:
                return EmitNop(5) && Emit(AndEaxImmediate) && EmitWord(0x3ff) && Emit(MovEaxIndirect, 3);
            case 5:
                return Emit(PushEbx) && Emit(MovEbxEax, 2) && Emit(AndEbxImmediate, 2) && EmitWord(0xaaaaaaaa)
                    && Emit(AndEaxImmediate) && EmitWord(0x55555555) && Emit(ShrEbx1, 2) && Emit(ShlEax1, 2)
                    && Emit(OrEaxEbx, 2) && Emit(PopEbx);
            case 6:
                return Emit(XorEaxImmediate) && EmitRandom();
            default:
                bool written = (NextRandom() & 1) != 0 ? Emit(AddEaxImmediate) : Emit(SubEaxImmediate);
                return written && EmitRandom();
        }
    }

    private bool EmitOddBranch() => Choose(1, NextRandom() % 6) switch
    {
        < 0 => false,
        0 => Emit(PushEcx) && Emit(MovEcxEbx, 2) && Emit(AndEcx0F, 3) && Emit(ShrEaxCl, 2) && Emit(PopEcx),
        1 => Emit(PushEcx) && Emit(MovEcxEbx, 2) && Emit(AndEcx0F, 3) && Emit(ShlEaxCl, 2) && Emit(PopEcx),
        2 => Emit(AddEaxEbx, 2),
        3 => Emit(NegEax, 2) && Emit(AddEaxEbx, 2),
        4 => Emit(ImulEaxEbx, 3),
        _ => Emit(SubEaxEbx, 2),
    };
}
