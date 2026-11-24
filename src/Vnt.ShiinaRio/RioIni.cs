using System.Globalization;

namespace Vnt.ShiinaRio;

/// <summary>
/// The game's <c>RIO.INI</c>. Its first section names the engine and its version, such as <c>[椎名里緒 v2.48]</c>;
/// its keys include <c>Reg</c> (the game's registry key), <c>Arc</c> (the archive the game starts from) and the
/// window size.
/// </summary>
public sealed class RioIni
{
    public const string FileName = "RIO.INI";

    /// <summary>The engine's name as RIO.INI writes it: "Shiina Rio" in Japanese.</summary>
    public const string EngineName = "椎名里緒";

    /// <summary>The engine's name in the RIO.INI of English releases, such as <c>[Rio Shiina v2.50]</c>.</summary>
    public const string EnglishEngineName = "Rio Shiina";

    private readonly Dictionary<string, string> _values;

    private RioIni(string section, Dictionary<string, string> values)
    {
        Section = section;
        _values = values;

        int v = section.LastIndexOf(" v", StringComparison.Ordinal);
        if (v > 0 && TryParseVersion(section[(v + 2)..], out int scheme))
        {
            Version = section[(v + 2)..];
            SchemeVersion = scheme;
        }
    }

    /// <summary>The first section's name, such as <c>椎名里緒 v2.48</c>.</summary>
    public string Section { get; }

    /// <summary>Whether the first section names the Shiina Rio engine, in Japanese or in English.</summary>
    public bool IsShiinaRio =>
        Section.StartsWith(EngineName, StringComparison.Ordinal)
        || Section.StartsWith(EnglishEngineName, StringComparison.OrdinalIgnoreCase);

    /// <summary>The engine version as written, such as <c>2.48</c>; null when the section has none.</summary>
    public string? Version { get; }

    /// <summary>The version as one number, as archive tools count it: 2.48 is 2480 and 2.5 is 2500.</summary>
    public int? SchemeVersion { get; }

    /// <summary>The registry key under HKEY_CURRENT_USER that holds the install path, such as <c>software\3rdEye\GAME</c>.</summary>
    public string? RegistryKey => Get("Reg");

    /// <summary>The archive the game starts from, such as <c>BR_S.WAR</c>.</summary>
    public string? StartArchive => Get("Arc");

    public int? WindowWidth => GetInt("WindowWidth");

    public int? WindowHeight => GetInt("WindowHeight");

    public string? Get(string key) => _values.TryGetValue(key, out string? value) ? value : null;

    /// <summary>The game folder's RIO.INI, or null when there is none.</summary>
    public static RioIni? Load(string gameDirectory)
    {
        string path = Path.Combine(gameDirectory, FileName);
        return File.Exists(path) ? Parse(File.ReadAllBytes(path)) : null;
    }

    /// <summary>Reads RIO.INI's bytes (Shift-JIS). Keys of the first section only; <c>;</c> starts a comment.</summary>
    public static RioIni Parse(byte[] data)
    {
        string text = RioText.LenientShiftJis.GetString(data);
        string? section = null;
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == ';')
            {
                continue;
            }

            if (line[0] == '[')
            {
                if (section is not null)
                {
                    break;
                }

                int end = line.IndexOf(']', StringComparison.Ordinal);
                section = end > 0 ? line[1..end] : line[1..];
                continue;
            }

            int equals = line.IndexOf('=', StringComparison.Ordinal);
            if (section is not null && equals > 0)
            {
                values.TryAdd(line[..equals].Trim(), line[(equals + 1)..].Trim());
            }
        }

        return new RioIni(section ?? "", values);
    }

    private int? GetInt(string key) =>
        int.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : null;

    /// <summary>"2.48" → 2480, "2.5" → 2500: the major version in thousands, two digits of minor in tens.</summary>
    private static bool TryParseVersion(string text, out int scheme)
    {
        scheme = 0;
        string[] parts = text.Split('.');
        if (parts.Length != 2 || parts[1].Length is 0 or > 2
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int major)
            || !int.TryParse(parts[1].PadRight(2, '0'), NumberStyles.None, CultureInfo.InvariantCulture, out int minor))
        {
            return false;
        }

        scheme = major * 1000 + minor * 10;
        return true;
    }
}
