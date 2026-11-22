using System.Globalization;
using System.Text.RegularExpressions;
using Vnt.Core;
using Vnt.Core.Models;
using Vnt.Core.Storage;
using Vnt.Core.Text;
using Vnt.KiriKiri.Text;
using Vnt.KiriKiri.Xp3;

namespace Vnt.KiriKiri;

/// <summary>
/// Word-wrap defaults from a KAG game's <c>Config.tjs</c> (the message layer's size, margins, font size, letter
/// spacing and line spacing) and its message font: the pre-rendered font (.tft) it maps for its message face if
/// it has one, otherwise the first font file in its archives. The width is a starting value: games often lay out
/// their window in other files, which <c>vnt repack --wrap-test</c> measures.
/// </summary>
internal static partial class KiriKiriWrapDefaults
{
    private static readonly string[] FontExtensions = [".ttf", ".otf", ".ttc"];

    public static async Task<WrapSettings?> SuggestAsync(
        KiriKiriEngine engine, string gameDirectory, string projectDirectory, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(gameDirectory))
        {
            return null;
        }

        var readers = new List<Xp3Reader>();
        try
        {
            var files = new Dictionary<string, (Xp3Reader Reader, Xp3Entry Entry)>(StringComparer.Ordinal);
            var fixedKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (string archive in engine.FindArchives(gameDirectory, null))
            {
                Xp3Reader reader;
                try
                {
                    reader = Xp3Reader.Open(archive);
                }
                catch (VntException)
                {
                    continue;
                }

                readers.Add(reader);
                foreach (Xp3Entry entry in reader.Xp3Entries)
                {
                    if (SafePaths.Normalize(entry.Path) is not { } path || entry.Path.StartsWith("$$$", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string key = engine.GetOverrideKey(path);
                    if (fixedKeys.Contains(key))
                    {
                        continue;
                    }

                    files[key] = (reader, entry);
                    if (!engine.IsReplaceable(archive, path))
                    {
                        fixedKeys.Add(key);
                    }
                }
            }

            if (!files.TryGetValue("config.tjs", out (Xp3Reader Reader, Xp3Entry Entry) config))
            {
                return null;
            }

            string text;
            try
            {
                text = KiriKiriText.Decode(await ReadAsync(config.Reader, config.Entry, cancellationToken)).Text;
            }
            catch (VntException)
            {
                return null;
            }

            Dictionary<string, double> values = ParseSettings(text);
            if (!values.TryGetValue("mw", out double layerWidth))
            {
                return null;
            }

            double fontSize = values.GetValueOrDefault("defaultFontSize", 24);
            double pitch = values.GetValueOrDefault("defaultPitch", 0);
            double width = layerWidth - values.GetValueOrDefault("marginL", 0) - values.GetValueOrDefault("marginR", 0)
                - (values.GetValueOrDefault("marginRCh", 2) * fontSize);
            int maxLines = 3;
            if (values.TryGetValue("mh", out double layerHeight))
            {
                double spacing = values.GetValueOrDefault("defaultLineSpacing", 0);
                double usable = layerHeight - values.GetValueOrDefault("marginT", 0) - values.GetValueOrDefault("marginB", 0);
                maxLines = Math.Max(1, (int)Math.Floor((usable + spacing) / (fontSize + spacing)));
            }

            string? font = await CopyPrerenderedFontAsync(files, fontSize, projectDirectory, cancellationToken)
                ?? await CopyFontAsync(files, projectDirectory, cancellationToken);
            return font is not null
                ? new WrapSettings
                {
                    Mode = WrapMode.Proportional, Width = width, Font = font, FontSize = fontSize, Pitch = pitch,
                    MaxLines = maxLines, Kinds = [TextKind.Dialogue],
                }
                : new WrapSettings
                {
                    // Without a font, count half-width columns: half the font size plus the letter spacing each.
                    Mode = WrapMode.Fixed, Width = Math.Floor(width / ((fontSize / 2) + pitch)), FontSize = fontSize, Pitch = pitch,
                    MaxLines = maxLines, Kinds = [TextKind.Dialogue],
                };
        }
        finally
        {
            foreach (Xp3Reader reader in readers)
            {
                reader.Dispose();
            }
        }
    }

    /// <summary>
    /// The first assignment of each message-layer setting, such as <c>;mw = 860-32;</c> (the leading semicolon is
    /// part of KAG's Config.tjs style). Values may add and subtract whole numbers.
    /// </summary>
    internal static Dictionary<string, double> ParseSettings(string configText)
    {
        var values = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (Match match in SettingPattern().Matches(configText))
        {
            string name = match.Groups["name"].Value;
            if (!values.ContainsKey(name) && TryEvaluate(match.Groups["value"].Value, out double value))
            {
                values[name] = value;
            }
        }

        return values;
    }

    private static bool TryEvaluate(string expression, out double value)
    {
        value = 0;
        string compact = expression.Replace(" ", "", StringComparison.Ordinal);
        foreach (Match term in TermPattern().Matches(compact))
        {
            if (!double.TryParse(term.Groups["number"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out double number))
            {
                return false;
            }

            value += term.Groups["sign"].Value == "-" ? -number : number;
        }

        return compact.Length > 0 && TermPattern().Replace(compact, "").Length == 0;
    }

    /// <summary>
    /// Games that draw messages with pre-rendered fonts set <c>MessageDefaultFontFace</c> to a face name and map
    /// face names to files, e.g. <c>"アニト" => "font8"</c> with <c>font8_24.tft</c> for size 24. The game's own
    /// scripts win over the defaults in Config.tjs.
    /// </summary>
    private static async Task<string?> CopyPrerenderedFontAsync(
        Dictionary<string, (Xp3Reader Reader, Xp3Entry Entry)> files, double fontSize, string projectDirectory, CancellationToken cancellationToken)
    {
        if (!files.Keys.Any(k => k.EndsWith(".tft", StringComparison.Ordinal)))
        {
            return null;
        }

        string? face = null, configFace = null;
        var mappings = new List<(string Face, string Base)>();
        foreach ((string key, (Xp3Reader reader, Xp3Entry entry)) in files.OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            if (!key.EndsWith(".tjs", StringComparison.Ordinal))
            {
                continue;
            }

            string text;
            try
            {
                text = KiriKiriText.Decode(await ReadAsync(reader, entry, cancellationToken)).Text;
            }
            catch (VntException)
            {
                continue;
            }

            foreach (Match match in FaceAssignment().Matches(text))
            {
                if (key == "config.tjs")
                {
                    configFace = match.Groups["face"].Value;
                }
                else
                {
                    face = match.Groups["face"].Value;
                }
            }

            mappings.AddRange(FaceMapping().Matches(text).Select(m => (m.Groups["face"].Value, m.Groups["base"].Value)));
        }

        string? chosenFace = face ?? configFace;
        string? baseName = mappings.FirstOrDefault(m => m.Face == chosenFace).Base;
        if (baseName is null)
        {
            return null;
        }

        string wanted = $"{baseName}_{fontSize.ToString(CultureInfo.InvariantCulture)}.tft".ToLowerInvariant();
        string? key2 = files.ContainsKey(wanted)
            ? wanted
            : files.Keys.Where(k => k.StartsWith(baseName.ToLowerInvariant() + "_", StringComparison.Ordinal) && k.EndsWith(".tft", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal).FirstOrDefault();
        if (key2 is null)
        {
            return null;
        }

        (Xp3Reader fontReader, Xp3Entry fontEntry) = files[key2];
        byte[] data = await ReadAsync(fontReader, fontEntry, cancellationToken);
        try
        {
            PrerenderedFont.Load(data);
        }
        catch (VntException)
        {
            return null;
        }

        string fileName = Path.GetFileName(fontEntry.Path);
        string target = Path.Combine(projectDirectory, "fonts", fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await File.WriteAllBytesAsync(target, data, cancellationToken);
        return $"fonts/{fileName}";
    }

    private static async Task<string?> CopyFontAsync(
        Dictionary<string, (Xp3Reader Reader, Xp3Entry Entry)> files, string projectDirectory, CancellationToken cancellationToken)
    {
        foreach ((Xp3Reader reader, Xp3Entry entry) in files.Values
                     .Where(f => FontExtensions.Contains(Path.GetExtension(f.Entry.Path), StringComparer.OrdinalIgnoreCase))
                     .OrderBy(f => f.Entry.Path, StringComparer.Ordinal))
        {
            byte[] data = await ReadAsync(reader, entry, cancellationToken);
            try
            {
                TrueTypeFont.Load(data);
            }
            catch (VntException)
            {
                continue;
            }

            string fileName = Path.GetFileName(entry.Path);
            string target = Path.Combine(projectDirectory, "fonts", fileName);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllBytesAsync(target, data, cancellationToken);
            return $"fonts/{fileName}";
        }

        return null;
    }

    private static async Task<byte[]> ReadAsync(Xp3Reader reader, Xp3Entry entry, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await reader.ExtractAsync(entry, buffer, cancellationToken);
        return buffer.ToArray();
    }

    [GeneratedRegex(
        @"^[ \t]*;?[ \t]*(?<name>mw|mh|marginL|marginR|marginT|marginB|marginRCh|defaultFontSize|defaultPitch|defaultLineSpacing)[ \t]*=[ \t]*(?<value>[-+0-9 \t]+?)[ \t]*;",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex SettingPattern();

    [GeneratedRegex(@"(?<sign>[-+]?)(?<number>[0-9]+)", RegexOptions.CultureInvariant)]
    private static partial Regex TermPattern();

    [GeneratedRegex(@"^[ \t]*;?[ \t]*(?:global\.)?MessageDefaultFontFace[ \t]*=[ \t]*""(?<face>[^""]+)""", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex FaceAssignment();

    [GeneratedRegex(@"""(?<face>[^""]+)""[ \t]*=>[ \t]*""(?<base>[^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex FaceMapping();
}
