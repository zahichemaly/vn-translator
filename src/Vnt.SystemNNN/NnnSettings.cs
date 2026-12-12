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
    /// Sets the value of the first line with this key, keeping its indent, or adds a line at the end. The value is
    /// ASCII, like the keys.
    /// </summary>
    public void Set(string key, string value)
    {
        byte[] line = Encoding.ASCII.GetBytes($"{key} {value}");
        if (Find(key) is int index)
        {
            byte[] old = _lines[index];
            (int keyStart, _, _, int valueEnd) = Split(old)!.Value;
            _lines[index] = [.. old.AsSpan(0, keyStart), .. line, .. old.AsSpan(valueEnd)];
            return;
        }

        if (_lines.Count > 0 && _lines[^1] is { Length: > 0 } last && last[^1] != (byte)'\n')
        {
            _lines[^1] = [.. last, (byte)'\r', (byte)'\n'];
        }

        _lines.Add([.. line, (byte)'\r', (byte)'\n']);
    }

    /// <summary>
    /// Every line's key and value. Lines may be indented. A value is the text after the key and the spaces or tabs that
    /// follow it, to the end of the line: unlike <see cref="Get"/>, full-width spaces at either end stay.
    /// </summary>
    public IEnumerable<(string Key, string Value)> Entries()
    {
        foreach (byte[] line in _lines)
        {
            if (Split(line) is (int keyStart, int keyEnd, int valueStart, int valueEnd))
            {
                yield return (
                    NnnText.Decode(line.AsSpan(keyStart, keyEnd - keyStart)),
                    NnnText.Decode(line.AsSpan(valueStart, valueEnd - valueStart)));
            }
        }
    }

    /// <summary>
    /// Replaces the value of every line with this key (see <see cref="Entries"/>) with Shift-JIS text, keeping the
    /// indent, the key, the spaces or tabs after it, and the line's end. MinDeaD BlooD's settings screen gives one
    /// label twice.
    /// </summary>
    public void SetText(string key, byte[] value)
    {
        bool found = false;
        for (int i = 0; i < _lines.Count; i++)
        {
            byte[] line = _lines[i];
            if (Split(line) is (int keyStart, int keyEnd, int valueStart, int valueEnd) && IsKey(line, keyStart, keyEnd, key))
            {
                _lines[i] = [.. line.AsSpan(0, valueStart), .. value, .. line.AsSpan(valueEnd)];
                found = true;
            }
        }

        if (!found)
        {
            throw new ArgumentException($"No line has the key {key}.", nameof(key));
        }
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

    /// <summary>
    /// Where a line's key starts and ends after the line's indent, and where its value starts and ends before the line
    /// break; null for a line without a key and a space or tab after it.
    /// </summary>
    private static (int KeyStart, int KeyEnd, int ValueStart, int ValueEnd)? Split(byte[] line)
    {
        static bool IsSpace(byte b) => b is (byte)' ' or (byte)'\t';
        static bool IsBreak(byte b) => b is (byte)'\r' or (byte)'\n';

        int keyStart = 0;
        while (keyStart < line.Length && IsSpace(line[keyStart]))
        {
            keyStart++;
        }

        int keyEnd = keyStart;
        while (keyEnd < line.Length && !IsSpace(line[keyEnd]) && !IsBreak(line[keyEnd]))
        {
            keyEnd++;
        }

        if (keyEnd == keyStart || keyEnd == line.Length || !IsSpace(line[keyEnd]))
        {
            return null;
        }

        int valueStart = keyEnd;
        while (valueStart < line.Length && IsSpace(line[valueStart]))
        {
            valueStart++;
        }

        int valueEnd = line.Length;
        while (valueEnd > valueStart && IsBreak(line[valueEnd - 1]))
        {
            valueEnd--;
        }

        return (keyStart, keyEnd, valueStart, valueEnd);
    }

    /// <summary>Whether the line's key (from <see cref="Split"/>) is <paramref name="key"/>, case ignored.</summary>
    private static bool IsKey(byte[] line, int keyStart, int keyEnd, string key)
    {
        if (keyEnd - keyStart != key.Length)
        {
            return false;
        }

        for (int i = 0; i < key.Length; i++)
        {
            if (char.ToLowerInvariant((char)line[keyStart + i]) != char.ToLowerInvariant(key[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The value after <paramref name="key"/> on this line, trimmed, or null when the line has another key.</summary>
    private static string? Value(byte[] line, string key) =>
        Split(line) is (int keyStart, int keyEnd, int valueStart, int valueEnd) && IsKey(line, keyStart, keyEnd, key)
            ? NnnText.Decode(line.AsSpan(valueStart, valueEnd - valueStart)).Trim()
            : null;
}
