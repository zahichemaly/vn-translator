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
/// spacing and line spacing) and its message font. The font is, in order: the pre-rendered font (.tft) the game
/// maps for its message face, the font file it registers for that face (for example in KAGEX's
/// <c>embfontlist.tjs</c>), or the first font file it has. The width is a starting value: games often lay out
/// their window in other files, which <c>vnt repack --wrap-test</c> measures.
/// <para>
/// Files come from the game's archives and, for games whose archives can't be read, from a folder of files
/// extracted by another tool, which wins over the archives.
/// </para>
/// </summary>
internal static partial class KiriKiriWrapDefaults
{
    private static readonly string[] FontExtensions = [".ttf", ".otf", ".ttc"];

    /// <summary>The smallest size for lines too long for the window, with a font drawn at any size.</summary>
    private const int ShrinkableMinScale = 80;

    /// <summary>A game file and how to read it.</summary>
    private sealed record GameFile(string Path, Func<CancellationToken, Task<byte[]>> ReadAsync);

    public static async Task<WrapSettings?> SuggestAsync(
        KiriKiriEngine engine, string gameDirectory, string projectDirectory, string? extractedFolder, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(gameDirectory) && extractedFolder is null)
        {
            return null;
        }

        var readers = new List<Xp3Reader>();
        try
        {
            Dictionary<string, GameFile> files = CollectArchiveFiles(engine, gameDirectory, projectDirectory, readers);
            if (extractedFolder is not null && Directory.Exists(extractedFolder))
            {
                foreach ((string key, GameFile file) in CollectFolderFiles(engine, extractedFolder))
                {
                    files[key] = file;
                }
            }

            string? configText = await TryReadTextAsync(files, "config.tjs", cancellationToken);
            if (configText is null)
            {
                return null;
            }

            Dictionary<string, double> values = ParseSettings(configText);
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

            FontInfo fonts = await ReadFontInfoAsync(files, cancellationToken);
            string? prerendered = await CopyPrerenderedFontAsync(files, fonts, fontSize, projectDirectory, cancellationToken);
            string? font = prerendered
                ?? await CopyRegisteredFontAsync(files, fonts, projectDirectory, cancellationToken)
                ?? await CopyFirstFontAsync(files, projectDirectory, cancellationToken);
            return font is not null
                ? new WrapSettings
                {
                    Mode = WrapMode.Proportional, Width = width, Font = font, FontSize = fontSize, Pitch = pitch,
                    MaxLines = maxLines, Kinds = [TextKind.Dialogue],

                    // A font drawn at any size lets lines too long for the window shrink; pre-rendered fonts come in
                    // fixed sizes, so a smaller size could draw with a different font.
                    MinScale = prerendered is null ? ShrinkableMinScale : 100,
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
    /// The effective file set of the game's archives, keyed like the game finds files, decrypted with the cxdec keys
    /// the project has, if any.
    /// </summary>
    private static Dictionary<string, GameFile> CollectArchiveFiles(
        KiriKiriEngine engine, string gameDirectory, string projectDirectory, List<Xp3Reader> readers)
    {
        var files = new Dictionary<string, GameFile>(StringComparer.Ordinal);
        if (!Directory.Exists(gameDirectory))
        {
            return files;
        }

        var fixedKeys = new HashSet<string>(StringComparer.Ordinal);
        CxdecCipher? cipher = CxdecCipher.ForGame(gameDirectory, projectDirectory);
        foreach (string archive in engine.FindArchives(gameDirectory, null))
        {
            Xp3Reader reader;
            try
            {
                reader = Xp3Reader.Open(archive, cipher);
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

                files[key] = new GameFile(path, ct => ReadAsync(reader, entry, ct));
                if (!engine.IsReplaceable(archive, path))
                {
                    fixedKeys.Add(key);
                }
            }
        }

        return files;
    }

    /// <summary>Files extracted by another tool; for each name, the first path in sorted order wins.</summary>
    private static Dictionary<string, GameFile> CollectFolderFiles(KiriKiriEngine engine, string folder)
    {
        var files = new Dictionary<string, GameFile>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (SafePaths.Normalize(SafePaths.ToRelative(folder, file)) is { } path)
            {
                files.TryAdd(engine.GetOverrideKey(path), new GameFile(path, ct => File.ReadAllBytesAsync(file, ct)));
            }
        }

        return files;
    }

    private static async Task<string?> TryReadTextAsync(Dictionary<string, GameFile> files, string key, CancellationToken cancellationToken)
    {
        if (!files.TryGetValue(key, out GameFile? file))
        {
            return null;
        }

        try
        {
            return KiriKiriText.Decode(await file.ReadAsync(cancellationToken)).Text;
        }
        catch (VntException)
        {
            // Unreadable, for example because the archive is encrypted.
            return null;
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

    /// <param name="Face">The message face: the game's own scripts win over the defaults in Config.tjs.</param>
    /// <param name="PrerenderedBases">Face name → pre-rendered font base name, e.g. <c>"アニト" => "font8"</c>.</param>
    /// <param name="RegisteredFiles">Face name → font file, e.g. <c>"源ノ角ゴシックB"</c> → <c>SourceHanSansJP-Bold.otf</c>.</param>
    private sealed record FontInfo(
        string? Face, IReadOnlyList<(string Face, string Base)> PrerenderedBases, IReadOnlyList<(string Face, string File)> RegisteredFiles);

    private static async Task<FontInfo> ReadFontInfoAsync(Dictionary<string, GameFile> files, CancellationToken cancellationToken)
    {
        string? face = null, configFace = null;
        var prerendered = new List<(string Face, string Base)>();
        var registered = new List<(string Face, string File)>();
        foreach (string key in files.Keys.Where(k => k.EndsWith(".tjs", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            string? text = await TryReadTextAsync(files, key, cancellationToken);
            if (text is null)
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

            prerendered.AddRange(FaceMapping().Matches(text).Select(m => (m.Groups["face"].Value, m.Groups["base"].Value)));
            registered.AddRange(RegisteredFont().Matches(text).Select(m => (m.Groups["face"].Value, m.Groups["file"].Value)));
        }

        return new FontInfo(face ?? configFace, prerendered, registered);
    }

    /// <summary>
    /// Games that draw messages with pre-rendered fonts set <c>MessageDefaultFontFace</c> to a face name and map
    /// face names to files, e.g. <c>"アニト" => "font8"</c> with <c>font8_24.tft</c> for size 24.
    /// </summary>
    private static async Task<string?> CopyPrerenderedFontAsync(
        Dictionary<string, GameFile> files, FontInfo fonts, double fontSize, string projectDirectory, CancellationToken cancellationToken)
    {
        if (fonts.Face is null || !files.Keys.Any(k => k.EndsWith(".tft", StringComparison.Ordinal)))
        {
            return null;
        }

        string? baseName = fonts.PrerenderedBases.FirstOrDefault(m => m.Face == fonts.Face).Base;
        if (baseName is null)
        {
            return null;
        }

        string wanted = $"{baseName}_{fontSize.ToString(CultureInfo.InvariantCulture)}.tft".ToLowerInvariant();
        string? key = files.ContainsKey(wanted)
            ? wanted
            : files.Keys.Where(k => k.StartsWith(baseName.ToLowerInvariant() + "_", StringComparison.Ordinal) && k.EndsWith(".tft", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal).FirstOrDefault();
        return key is null
            ? null
            : await CopyFontAsync(files[key], data => PrerenderedFont.Load(data), projectDirectory, cancellationToken);
    }

    /// <summary>
    /// Games that bundle font files register them under face names, e.g. KAGEX's <c>embfontlist.tjs</c>:
    /// <c>"name"=>"源ノ角ゴシックB", "file"=>"SourceHanSansJP-Bold.otf"</c>.
    /// </summary>
    private static async Task<string?> CopyRegisteredFontAsync(
        Dictionary<string, GameFile> files, FontInfo fonts, string projectDirectory, CancellationToken cancellationToken)
    {
        string? fileName = fonts.Face is null ? null : fonts.RegisteredFiles.FirstOrDefault(m => m.Face == fonts.Face).File;
        return fileName is not null && files.TryGetValue(Path.GetFileName(fileName).ToLowerInvariant(), out GameFile? file)
            ? await CopyFontAsync(file, data => TrueTypeFont.Load(data), projectDirectory, cancellationToken)
            : null;
    }

    private static async Task<string?> CopyFirstFontAsync(
        Dictionary<string, GameFile> files, string projectDirectory, CancellationToken cancellationToken)
    {
        foreach (GameFile file in files.Values
                     .Where(f => FontExtensions.Contains(Path.GetExtension(f.Path), StringComparer.OrdinalIgnoreCase))
                     .OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            if (await CopyFontAsync(file, data => TrueTypeFont.Load(data), projectDirectory, cancellationToken) is { } font)
            {
                return font;
            }
        }

        return null;
    }

    /// <summary>Copies a font that <paramref name="load"/> accepts into the project's fonts/ folder.</summary>
    private static async Task<string?> CopyFontAsync(
        GameFile file, Action<byte[]> load, string projectDirectory, CancellationToken cancellationToken)
    {
        byte[] data;
        try
        {
            data = await file.ReadAsync(cancellationToken);
            load(data);
        }
        catch (VntException)
        {
            return null;
        }

        string fileName = Path.GetFileName(file.Path);
        string target = Path.Combine(projectDirectory, "fonts", fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await File.WriteAllBytesAsync(target, data, cancellationToken);
        return $"fonts/{fileName}";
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

    [GeneratedRegex(@"""name""[ \t]*=>[ \t]*""(?<face>[^""]+)""[ \t]*,[ \t]*""file""[ \t]*=>[ \t]*""(?<file>[^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex RegisteredFont();
}
