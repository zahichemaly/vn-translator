namespace Vnt.Core.Images;

/// <summary>
/// A picture as 8-bit red, green, blue and alpha values, row by row from the top. Alpha is straight, not
/// premultiplied: a pixel's colour is stored as it is, whatever its alpha.
/// </summary>
public sealed class RgbaImage
{
    /// <summary>The most pixels vnt reads into one picture, so a damaged file can't ask for gigabytes.</summary>
    public const long MaxPixels = 1L << 28;

    public RgbaImage(int width, int height, byte[] pixels)
    {
        if (width <= 0 || height <= 0 || (long)width * height > MaxPixels)
        {
            throw new ArgumentOutOfRangeException(nameof(width), $"A picture can't be {width}×{height}.");
        }

        if (pixels.Length != width * height * 4)
        {
            throw new ArgumentException($"A {width}×{height} picture has {width * height * 4} bytes of pixels, not {pixels.Length}.", nameof(pixels));
        }

        Width = width;
        Height = height;
        Pixels = pixels;
    }

    /// <summary>A fully transparent picture.</summary>
    public RgbaImage(int width, int height)
        : this(width, height, new byte[checked(width * height * 4)])
    {
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Four bytes per pixel: red, green, blue, alpha.</summary>
    public byte[] Pixels { get; }

    /// <summary>
    /// Whether the two pictures look the same: the same size, and the same colour and alpha in every pixel that isn't
    /// fully transparent. A fully transparent pixel shows nothing, so its colour doesn't count: image editors and
    /// formats store it differently.
    /// </summary>
    public bool LooksLike(RgbaImage other)
    {
        if (Width != other.Width || Height != other.Height)
        {
            return false;
        }

        ReadOnlySpan<byte> a = Pixels, b = other.Pixels;
        for (int i = 0; i < a.Length; i += 4)
        {
            if (a[i + 3] != b[i + 3] || (a[i + 3] != 0 && !a.Slice(i, 3).SequenceEqual(b.Slice(i, 3))))
            {
                return false;
            }
        }

        return true;
    }
}
