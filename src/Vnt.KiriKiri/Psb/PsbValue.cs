namespace Vnt.KiriKiri.Psb;

/// <summary>A value in a PSB file (E-mote / M2 binary JSON-like format, used by KiriKiri's .scn scenarios).</summary>
public abstract class PsbValue
{
    /// <summary>Compares two values deeply. Floats are compared bit for bit.</summary>
    public static bool StructuralEquals(PsbValue? a, PsbValue? b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if (a is null || b is null || a.GetType() != b.GetType())
        {
            return false;
        }

        return (a, b) switch
        {
            (PsbNull, PsbNull) => true,
            (PsbBool x, PsbBool y) => x.Value == y.Value,
            (PsbInt x, PsbInt y) => x.Value == y.Value,
            (PsbFloat x, PsbFloat y) => BitConverter.SingleToInt32Bits(x.Value) == BitConverter.SingleToInt32Bits(y.Value),
            (PsbDouble x, PsbDouble y) => BitConverter.DoubleToInt64Bits(x.Value) == BitConverter.DoubleToInt64Bits(y.Value),
            (PsbString x, PsbString y) => string.Equals(x.Value, y.Value, StringComparison.Ordinal),
            (PsbIntArray x, PsbIntArray y) => x.Values.SequenceEqual(y.Values),
            (PsbResource x, PsbResource y) => x.Index == y.Index && x.IsExtra == y.IsExtra,
            (PsbCompilerMarker x, PsbCompilerMarker y) => x.Type == y.Type,
            (PsbList x, PsbList y) => x.Items.Count == y.Items.Count
                && x.Items.Zip(y.Items).All(p => StructuralEquals(p.First, p.Second)),
            (PsbObject x, PsbObject y) => x.Entries.Count == y.Entries.Count
                && x.Entries.Zip(y.Entries).All(p =>
                    string.Equals(p.First.Key, p.Second.Key, StringComparison.Ordinal)
                    && StructuralEquals(p.First.Value, p.Second.Value)),
            _ => false,
        };
    }
}

public sealed class PsbNull : PsbValue
{
    public static PsbNull Instance { get; } = new();

    private PsbNull()
    {
    }
}

public sealed class PsbBool(bool value) : PsbValue
{
    public bool Value { get; } = value;
}

public sealed class PsbInt(long value) : PsbValue
{
    public long Value { get; } = value;
}

public sealed class PsbFloat(float value) : PsbValue
{
    public float Value { get; } = value;
}

public sealed class PsbDouble(double value) : PsbValue
{
    public double Value { get; } = value;
}

public sealed class PsbString(string value) : PsbValue
{
    public string Value { get; } = value;
}

/// <summary>A packed array of unsigned integers.</summary>
public sealed class PsbIntArray(IReadOnlyList<long> values) : PsbValue
{
    public IReadOnlyList<long> Values { get; } = values;
}

/// <summary>A reference to an embedded binary resource (or, in version 4, an extra resource).</summary>
public sealed class PsbResource(int index, bool isExtra = false) : PsbValue
{
    public int Index { get; } = index;

    public bool IsExtra { get; } = isExtra;
}

/// <summary>A compiler placeholder (types 0x80–0x86), kept as-is.</summary>
public sealed class PsbCompilerMarker(byte type) : PsbValue
{
    public byte Type { get; } = type;
}

public sealed class PsbList(List<PsbValue> items) : PsbValue
{
    public List<PsbValue> Items { get; } = items;
}

/// <summary>An object. Entries keep the order they had in the file.</summary>
public sealed class PsbObject(List<KeyValuePair<string, PsbValue>> entries) : PsbValue
{
    public List<KeyValuePair<string, PsbValue>> Entries { get; } = entries;

    public PsbValue? this[string key]
    {
        get
        {
            foreach (KeyValuePair<string, PsbValue> entry in Entries)
            {
                if (string.Equals(entry.Key, key, StringComparison.Ordinal))
                {
                    return entry.Value;
                }
            }

            return null;
        }
    }

    /// <summary>Replaces the value of an existing key.</summary>
    public void Set(string key, PsbValue value)
    {
        int index = Entries.FindIndex(e => string.Equals(e.Key, key, StringComparison.Ordinal));
        if (index < 0)
        {
            throw new KeyNotFoundException($"The object has no key '{key}'.");
        }

        Entries[index] = new KeyValuePair<string, PsbValue>(key, value);
    }
}
