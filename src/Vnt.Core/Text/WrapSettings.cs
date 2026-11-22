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

    /// <summary>Which kinds of lines are wrapped. Choices and names are usually short and left alone.</summary>
    public IReadOnlyList<TextKind> Kinds { get; init; } = [TextKind.Dialogue];

    public bool Applies(TextKind kind) => Mode != WrapMode.Off && Kinds.Contains(kind);

    /// <summary>
    /// The measurer for these settings, loading the font file from the project folder if needed.
    /// <paramref name="loadFont"/> can read engine-specific font formats; TrueType/OpenType is the fallback.
    /// </summary>
    public ITextMeasurer CreateMeasurer(string projectRoot, Func<string, byte[], IFontMetrics?>? loadFont = null)
    {
        if (Mode != WrapMode.Proportional)
        {
            return new FixedWidthMeasurer();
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
        IFontMetrics font = loadFont?.Invoke(Path.GetFileName(path), data) ?? TrueTypeFont.Load(data);
        return new FontMeasurer(font, FontSize, Pitch);
    }

    public string Describe() => Mode switch
    {
        WrapMode.Off => "off",
        WrapMode.Fixed => $"{Width:0.#} columns, up to {MaxLines} lines",
        _ => $"{Width:0.#} px with {Font} at {FontSize:0.#} px (pitch {Pitch:0.#}), up to {MaxLines} lines",
    };
}
