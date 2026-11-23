namespace Vnt.Core.Text;

/// <summary>A wrapped translation and the size it's drawn at.</summary>
/// <param name="Text">The translation with line breaks added.</param>
/// <param name="Lines">How many lines it takes.</param>
/// <param name="Scale">The text size in percent: 100, unless the line had to be drawn smaller to fit.</param>
public sealed record TextFit(string Text, int Lines, int Scale);

/// <summary>
/// Fits translations into the message window: wraps them at the window's width and, when a line needs more lines
/// than the window shows, finds the largest smaller text size (in steps of 5%, down to
/// <see cref="WrapSettings.MinScale"/>) at which it fits. Games draw extra lines past the window, over its
/// buttons, instead of starting a new page.
/// </summary>
public sealed class TextFitter
{
    public const int ScaleStep = 5;

    /// <summary>The smallest <see cref="WrapSettings.MinScale"/> honoured, so a typo can't make text unreadable.</summary>
    public const int SmallestScale = 50;

    private readonly WrapSettings _settings;
    private readonly IFontMetrics? _font;

    public TextFitter(WrapSettings settings, string projectRoot, Func<string, byte[], IFontMetrics?>? loadFont = null)
    {
        _settings = settings;
        _font = settings.LoadFont(projectRoot, loadFont);
        Measurer = settings.MeasurerAt(_font, 1);
    }

    /// <summary>The measurer at the normal text size.</summary>
    public ITextMeasurer Measurer { get; }

    /// <summary>The normal text size in pixels.</summary>
    public double FontSize => _settings.FontSize;

    /// <summary>The smallest size lines may shrink to, or 100 when shrinking is off.</summary>
    public int MinScale => Math.Clamp(_settings.MinScale, SmallestScale, 100);

    /// <param name="canShrink">The script format can draw the line smaller.</param>
    public TextFit Fit(string text, bool canShrink)
    {
        string wrapped = WordWrapper.Wrap(text, _settings.Width, Measurer);
        int lines = CountLines(wrapped);
        if (lines <= _settings.MaxLines || !canShrink)
        {
            return new TextFit(wrapped, lines, 100);
        }

        for (int scale = 100 - ScaleStep; scale >= MinScale; scale -= ScaleStep)
        {
            string smaller = WordWrapper.Wrap(text, _settings.Width, _settings.MeasurerAt(_font, scale / 100.0));
            int smallerLines = CountLines(smaller);
            if (smallerLines <= _settings.MaxLines)
            {
                return new TextFit(smaller, smallerLines, scale);
            }
        }

        return new TextFit(wrapped, lines, 100);
    }

    private static int CountLines(string wrapped) => wrapped.Count(c => c == '\n') + 1;
}
