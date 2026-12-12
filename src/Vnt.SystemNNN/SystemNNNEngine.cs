using System.Text.Json.Nodes;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Pipeline;
using Vnt.Core.Text;
using Vnt.SystemNNN.Spt;

namespace Vnt.SystemNNN;

/// <summary>
/// SystemNNN, Black Cyc's engine (dev-docs/PHASE-10-SYSTEMNNN.md): its scripts (<c>spt\*.spt</c>), settings
/// (<c>init2\*.fxf</c>) and lists are loose files in the game folder (<see cref="NnnFiles"/>). A patch replaces each
/// changed file, with the original renamed to <c>.BAK</c>, and always carries the text mode for English
/// (<see cref="PatchSettings"/>).
/// </summary>
public sealed class SystemNNNEngine : IEngine
{
    /// <summary>
    /// The text mode patches set (<c>codeByte</c> in <c>game</c>) unless the project's profile names another: single
    /// bytes, which the engine draws as narrow letters. In the game's own mode (2) it draws every character in a
    /// full-width cell, which loses periods when squeezed (dev-docs/games/mindead-blood.md).
    /// </summary>
    public const int SingleByteMode = 1;

    /// <summary>
    /// The letter spacing patches set in the message window (<c>space</c> in <c>printmessage</c>) when the profile
    /// chooses the game's own text mode (<c>codeByte 2</c>) and names no spacing: English in full-width cells then has
    /// normal spacing in 12-pixel cells, though a period after a letter isn't drawn.
    /// </summary>
    public const int EnglishSpace = -10;

    /// <summary>
    /// The message window's text width in pixels: MinDeaD BlooD's 800×600 window showed 48 columns of 12-pixel cells
    /// (and 52 of 11 pixels).
    /// </summary>
    public const int RowPixels = 576;

    /// <summary>The scripts' folder.</summary>
    internal const string ScriptFolder = "spt";

    public string Id => "systemnnn";

    public string DisplayName => "SystemNNN";

    public IArchiveFormat? Archive { get; } = new NnnFiles();

    public IReadOnlyList<IScriptFormat> ScriptFormats { get; } = [new SptScriptFormat(), new NnnSettingsTextFormat(), new NnnMusicListFormat()];

    public PatchKind Patch => PatchKind.ReplacesArchive;

    public double Detect(string gameDirectory) => IsGame(gameDirectory) ? 0.9 : 0;

    /// <summary>A game folder with compiled scripts in <c>spt\</c> and a settings folder (<c>init2\</c> or <c>init\</c>).</summary>
    internal static bool IsGame(string gameDirectory)
    {
        string scripts = Path.Combine(gameDirectory, ScriptFolder);
        return Directory.Exists(scripts)
            && (Directory.Exists(Path.Combine(gameDirectory, "init2")) || Directory.Exists(Path.Combine(gameDirectory, "init")))
            && Directory.EnumerateFiles(scripts).Any(f =>
                f.EndsWith(".spt", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".spt" + Installer.BakSuffix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The game folder itself, which holds the loose files (<see cref="NnnFiles"/>).</summary>
    public IReadOnlyList<string> FindArchives(string gameDirectory, string? ownPatchFileName) =>
        IsGame(gameDirectory) ? [Path.GetFullPath(gameDirectory)] : [];

    /// <summary>The scripts' folder: a patch replaces each file it changes (<see cref="AssignPatchArchives"/>).</summary>
    public string ChoosePatchFileName(string gameDirectory) => ScriptFolder;

    /// <summary>
    /// Each patched file replaces the game's file of the same path, and each edited picture its pack
    /// (<c>dwq/sys0.gpk/ta_md7_title01.png</c> → <c>dwq/sys0.gpk</c>), whose index the build replaces with it.
    /// </summary>
    public IReadOnlyDictionary<string, string> AssignPatchArchives(string gameDirectory, IReadOnlyCollection<string> entryPaths) =>
        entryPaths.Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(path => path, path => NnnPictures.PackOf(path) ?? path, StringComparer.OrdinalIgnoreCase);

    public string GetOverrideKey(string entryPath) => entryPath.ToLowerInvariant();

    public bool IsReplaceable(string archivePath, string entryPath) => true;

    /// <summary>
    /// The pictures of the game's interface in its packs (<see cref="NnnPictures.IsInterface"/>): every picture of the
    /// system pack, and those the interface names in the others. Only the pictures vnt can read are offered: a PNG or
    /// JPEG file, or a BMP or an entry with a mask (<see cref="DwqPictures"/>).
    /// </summary>
    public bool IsUiImage(string? archivePath, string entryPath) =>
        archivePath is not null
        && NnnPictures.PackOf(entryPath) is { } pack
        && (Core.Images.ImageInfo.HasImageExtension(entryPath) || DwqPictures.CanHandle(entryPath))
        && NnnPictures.IsInterface(pack, Path.GetFileNameWithoutExtension(entryPath), NamedByTheInterface(archivePath));

    /// <summary>The BMPs and the pictures stored with a mask, each offered as a PNG as the engine reads it, a mask as its alpha.</summary>
    internal static readonly Gpk.DwqPictureFormat DwqPictures = new();

    public IReadOnlyList<Core.Images.IImageContainerFormat> ImageContainers { get; } = [DwqPictures];

    /// <summary>The picture names each game folder's interface uses (<see cref="NnnPictures.NamedByTheInterface"/>), read once per folder.</summary>
    internal IReadOnlySet<string> NamedByTheInterface(string gameDirectory) =>
        _interfaceNames.GetOrAdd(Path.GetFullPath(gameDirectory), NnnPictures.NamedByTheInterface);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlySet<string>> _interfaceNames =
        new(StringComparer.OrdinalIgnoreCase);

    public string GetPatchEntryPath(string scriptPath) => scriptPath;

    /// <summary>
    /// The settings that make the game draw English well: the text mode (<c>codeByte</c> in <c>game</c>), and the
    /// message window's letter spacing (<c>space</c> in <c>printmessage</c>) when one is set (<see cref="TextSettings"/>).
    /// Only settings whose value changes are written.
    /// </summary>
    public IReadOnlyList<PatchSetting> PatchSettings(string gameDirectory, GameProfile profile)
    {
        var settings = new List<PatchSetting>();
        (int codeByte, int? space) = TextSettings(profile);
        if (space is int letterSpace && Edit(gameDirectory, "printmessage", "space", letterSpace, missing: 1) is { } message)
        {
            settings.Add(message);
        }

        if (Edit(gameDirectory, "game", "codeByte", codeByte, missing: 2) is { } game)
        {
            settings.Add(game);
        }

        return settings;
    }

    /// <summary>
    /// The text mode and letter spacing for a project: <c>codeByte</c> and <c>space</c> in its profile. The mode is
    /// <see cref="SingleByteMode"/> unless the profile names another. In single-byte mode the game's spacing is kept
    /// unless the profile gives one; in the game's own mode (full-width cells) it's <see cref="EnglishSpace"/> unless
    /// the profile gives one.
    /// </summary>
    internal static (int CodeByte, int? Space) TextSettings(GameProfile profile)
    {
        int codeByte = Number(profile, "codeByte") ?? SingleByteMode;
        int? space = Number(profile, "space");
        return (codeByte, codeByte == SingleByteMode ? space : space ?? EnglishSpace);
    }

    /// <summary>Whether a project's patch puts the game in single-byte mode (<see cref="TextSettings"/>), as it does unless its profile says otherwise.</summary>
    internal static bool IsSingleByte(GameProfile profile) => TextSettings(profile).CodeByte == SingleByteMode;

    /// <summary>
    /// The scripts in the order <c>spt/project.xtx</c> lists them, which is the order the game plays them: a new game
    /// opens with the first that has text (<c>op</c> in MinDeaD BlooD, after <c>sys</c>).
    /// </summary>
    public IReadOnlyList<string> PlayOrder(string gameDirectory)
    {
        string list = Path.Combine(gameDirectory, ScriptFolder, "project.xtx");
        if (!File.Exists(list))
        {
            return [];
        }

        return [.. NnnText.Decode(File.ReadAllBytes(list)).Split('\n')
            .Select(line => line.Trim())
            .Where(name => name.Length > 0 && !name.StartsWith("//", StringComparison.Ordinal))
            .Select(name => $"{ScriptFolder}/{(name.EndsWith(".spt", StringComparison.OrdinalIgnoreCase) ? name : name + ".spt")}")];
    }

    public Task<InspectionReport> InspectAsync(string gameDirectory, string? ownPatchFileName, CancellationToken cancellationToken) =>
        Task.FromResult(SystemNNNInspector.Inspect(gameDirectory, cancellationToken));

    /// <summary>
    /// Rows of <see cref="RowPixels"/> in single-byte cells, half the message font's size plus its letter spacing (48
    /// columns for MinDeaD BlooD's 22-pixel font and spacing 1), and the window's rows less the first, which shows the
    /// speaker's name.
    /// </summary>
    public Task<WrapSettings?> SuggestWrapAsync(
        string gameDirectory, string projectDirectory, string? extractedFolder, CancellationToken cancellationToken)
    {
        NnnSettings? message = ReadSettings(gameDirectory, "printmessage");
        int fontSize = message?.GetNumber("fontSize") ?? 22;
        int rows = message?.GetNumber("windowMessageNumber") ?? 5;
        int cell = Math.Max(1, fontSize / 2 + (message?.GetNumber("space") ?? 1));
        return Task.FromResult<WrapSettings?>(new WrapSettings
        {
            Mode = WrapMode.Fixed,
            Width = RowPixels / cell,
            FontSize = fontSize,
            MaxLines = Math.Max(1, rows - 1),
        });
    }

    public IFontMetrics? LoadFont(string fileName, byte[] data) => null;

    /// <summary>Nothing to learn: the files aren't encrypted, only scrambled the same way in every game.</summary>
    public Task<PatchEncryptionResult?> LearnPatchEncryptionAsync(
        string gameDirectory, string? ownPatchFileName, string? extractedFolder, string projectDirectory, CancellationToken cancellationToken) =>
        Task.FromResult<PatchEncryptionResult?>(null);

    /// <summary>
    /// The path of a settings file in the game folder: <c>init2/NAME.fxf</c>, or <c>init/NAME.xtx</c> in games without an
    /// <c>init2</c> folder, which the engine then reads.
    /// </summary>
    internal static string SettingsPath(string gameDirectory, string name) =>
        Directory.Exists(Path.Combine(gameDirectory, "init2")) ? $"init2/{name}.fxf" : $"init/{name}.xtx";

    /// <summary>The original of a settings file, or null when the game has none.</summary>
    internal static NnnSettings? ReadSettings(string gameDirectory, string name)
    {
        string path = SettingsPath(gameDirectory, name);
        string file = Path.Combine(gameDirectory, path + Installer.BakSuffix);
        if (!File.Exists(file))
        {
            file = Path.Combine(gameDirectory, path);
        }

        return File.Exists(file) ? NnnSettings.Read(File.ReadAllBytes(file), NnnSettings.IsScrambled(path)) : null;
    }

    /// <summary>
    /// The settings file with one value changed, or null when it already has that value (<paramref name="missing"/>,
    /// the engine's default, when the file doesn't set it).
    /// </summary>
    private static PatchSetting? Edit(string gameDirectory, string name, string key, int value, int missing)
    {
        string path = SettingsPath(gameDirectory, name);
        NnnSettings settings = ReadSettings(gameDirectory, name)
            ?? throw new VntException($"{path} isn't in {gameDirectory}, so the patch can't set {key} in it.");
        if ((settings.GetNumber(key) ?? missing) == value)
        {
            return null;
        }

        settings.Set(key, value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return new PatchSetting(path, settings.ToBytes());
    }

    private static int? Number(GameProfile profile, string key) =>
        profile.Values[key] is JsonValue value && value.TryGetValue(out int number) ? number : null;
}
