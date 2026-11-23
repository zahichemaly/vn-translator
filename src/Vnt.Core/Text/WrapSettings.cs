using System.Text.Json.Serialization;
using Vnt.Core.Models;

namespace Vnt.Core.Text;

[JsonConverter(typeof(JsonStringEnumConverter<WrapMode>))]
public enum WrapMode
{
    [JsonStringEnumMemberName("off")] Off,

    /// <summary>Width counted in columns (full-width characters count as 2).</summary>
    [JsonStringEnumMemberName("fixed")] Fixed,

    /// <summary>Width measured in pixels with a font file.</summary>
    [JsonStringEnumMemberName("proportional")] Proportional,
}

/// <summary>The <c>wrap</c> section of project.json: how translations are broken into lines at repack.</summary>
public sealed record WrapSettings
{
    public WrapMode Mode { get; init; } = WrapMode.Off;

    /// <summary>The message window's text width: columns for <see cref="WrapMode.Fixed"/>, pixels for <see cref="WrapMode.Proportional"/>.</summary>
    public double Width { get; init; }

    /// <summary>The font file used to measure text, relative to the project folder (proportional mode).</summary>
    public string? Font { get; init; }

    public double FontSize { get; init; } = 24;

    /// <summary>Extra space after each character in pixels; negative values bring letters closer, like KiriKiri's pitch.</summary>
    public double Pitch { get; init; }

    /// <summary>How many lines the message window shows; longer translations are reported by <c>vnt validate</c>.</summary>
    public int MaxLines { get; init; } = 3;

    /// <summary>
    /// The smallest text size, in percent, that a line too long for the window may be drawn at to fit in
    /// <see cref="MaxLines"/>. 100 (the default) never shrinks. It needs a script format that can change the text
    /// size, such as <c>%90;</c> in KiriKiri's .scn or <c>[font size=…]</c> in .ks, and a font drawn at any size (not a
    /// pre-rendered one).
    /// </summary>
    public int MinScale { get; init; } = 100;

    /// <summary>
    /// True once the width was checked in the game: <c>vnt config wrap-width</c> sets it. Null for settings that
    /// were only detected, which <c>vnt translate</c> warns about, since the length budget depends on them.
    /// </summary>
    public bool? Calibrated { get; init; }

    /// <summary>Which kinds of lines are wrapped. Choices and names are usually short and left alone.</summary>
    public IReadOnlyList<TextKind> Kinds { get; init; } = [TextKind.Dialogue];

    public bool Applies(TextKind kind) => Mode != WrapMode.Off && Kinds.Contains(kind);

    /// <summary>
    /// The measurer for these settings, loading the font file from the project folder if needed.
    /// <paramref name="loadFont"/> can read engine-specific font formats; TrueType/OpenType is the fallback.
    /// </summary>
    public ITextMeasurer CreateMeasurer(string projectRoot, Func<string, byte[], IFontMetrics?>? loadFont = null) =>
        MeasurerAt(LoadFont(projectRoot, loadFont), 1);

    /// <summary>A measurer for text drawn at <paramref name="scale"/> times the normal size (1 = normal).</summary>
    /// <param name="font">From <see cref="LoadFont"/>; null in fixed mode.</param>
    public ITextMeasurer MeasurerAt(IFontMetrics? font, double scale) =>
        font is null ? new FixedWidthMeasurer(scale) : new FontMeasurer(font, FontSize * scale, Pitch);

    /// <summary>The font file these settings measure with, or null when they count columns.</summary>
    public IFontMetrics? LoadFont(string projectRoot, Func<string, byte[], IFontMetrics?>? loadFont = null)
    {
        if (Mode != WrapMode.Proportional)
        {
            return null;
        }

        if (string.IsNullOrEmpty(Font))
        {
            throw new VntException("Word wrap is set to \"proportional\" but no font file is set in project.json (wrap.font).");
        }

        string path = Path.IsPathRooted(Font) ? Font : Path.Combine(projectRoot, Font);
        if (!File.Exists(path))
        {
            throw new VntException($"The word-wrap font file wasn't found: {path}");
        }

        byte[] data = File.ReadAllBytes(path);
        return loadFont?.Invoke(Path.GetFileName(path), data) ?? TrueTypeFont.Load(data);
    }

    public string Describe() => Mode switch
    {
        WrapMode.Off => "off",
        WrapMode.Fixed => $"{Width:0.#} columns, up to {MaxLines} lines{DescribeShrinking()}",
        _ => $"{Width:0.#} px with {Font} at {FontSize:0.#} px (pitch {Pitch:0.#}), up to {MaxLines} lines{DescribeShrinking()}",
    };

    private string DescribeShrinking() => MinScale < 100 ? $", longer ones drawn down to {MinScale}%" : "";
}
