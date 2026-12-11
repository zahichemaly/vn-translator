using System.Text;

namespace Vnt.SystemNNN;

/// <summary>
/// A SystemNNN settings file: <c>key value</c> lines. In <c>init2\*.fxf</c> its bytes are scrambled like the scripts';
/// older games keep plain <c>init\*.xtx</c> files instead, which the engine reads when there's no <c>init2</c> folder.
/// Editing a value rewrites that one line and keeps every other byte.
/// </summary>
internal sealed class NnnSettings
{
    private readonly List<byte[]> _lines;
    private readonly bool _scrambled;

    private NnnSettings(List<byte[]> lines, bool scrambled)
    {
        _lines = lines;
        _scrambled = scrambled;
    }

    /// <summary>Reads a settings file as stored; <paramref name="scrambled"/> for <c>.fxf</c>.</summary>
    public static NnnSettings Read(byte[] file, bool scrambled)
    {
        byte[] text = scrambled ? NnnText.Scramble(file) : file;
        var lines = new List<byte[]>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == (byte)'\n')
            {
                lines.Add(text[start..(i + 1)]);
                start = i + 1;
            }
        }

        if (start < text.Length)
        {
            lines.Add(text[start..]);
        }

        return new NnnSettings(lines, scrambled);
    }

    /// <summary>Whether a settings file of this name is scrambled: <c>.fxf</c> files are, <c>.xtx</c> files aren't.</summary>
    public static bool IsScrambled(string path) => path.EndsWith(".fxf", StringComparison.OrdinalIgnoreCase);

    /// <summary>The value of the first line with this key (case ignored), or null when there's none.</summary>
    public string? Get(string key) => Find(key) is int line ? Value(_lines[line], key) : null;

    /// <summary>The value as a number, or null when it's missing or isn't one.</summary>
    public int? GetNumber(string key) => int.TryParse(Get(key), out int value) ? value : null;

    /// <summary>
    /// Sets the value of the first line with this key, or adds a line at the end. The value is ASCII, like the keys.
    /// </summary>
    public void Set(string key, string value)
    {
        byte[] line = Encoding.ASCII.GetBytes($"{key} {value}");
        if (Find(key) is int index)
        {
            byte[] old = _lines[index];
            int end = old.Length;
            while (end > 0 && old[end - 1] is (byte)'\r' or (byte)'\n')
            {
                end--;
            }

            _lines[index] = [.. line, .. old.AsSpan(end)];
            return;
        }

        if (_lines.Count > 0 && _lines[^1] is { Length: > 0 } last && last[^1] != (byte)'\n')
        {
            _lines[^1] = [.. last, (byte)'\r', (byte)'\n'];
        }

        _lines.Add([.. line, (byte)'\r', (byte)'\n']);
    }

    /// <summary>The file as stored.</summary>
    public byte[] ToBytes()
    {
        byte[] text = [.. _lines.SelectMany(l => l)];
        return _scrambled ? NnnText.Scramble(text) : text;
    }

    private int? Find(string key)
    {
        for (int i = 0; i < _lines.Count; i++)
        {
            if (Value(_lines[i], key) is not null)
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>The value after <paramref name="key"/> on this line, or null when the line has another key.</summary>
    private static string? Value(byte[] line, string key)
    {
        if (line.Length <= key.Length || !(line[key.Length] is (byte)' ' or (byte)'\t'))
        {
            return null;
        }

        for (int i = 0; i < key.Length; i++)
        {
            if (char.ToLowerInvariant((char)line[i]) != char.ToLowerInvariant(key[i]))
            {
                return null;
            }
        }

        return NnnText.Decode(line.AsSpan(key.Length)).Trim();
    }
}
