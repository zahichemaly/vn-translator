namespace Vnt.ShiinaRio.Warc;

/// <summary>
/// A game's own keys for the contents of its WARC entries, found in its executable (<see cref="ExecutableKeys"/>).
/// None of these keys ship with vnt: they're read from the user's own game. What its executable doesn't hold, vnt's
/// list of known games may add (<see cref="Known"/>).
/// </summary>
/// <param name="Version">The engine version as one number (2.48 → 2480), from RIO.INI; some steps depend on it.</param>
/// <param name="Image">The engine's picture as the executable holds it; one byte of it seeds each entry's key.</param>
/// <param name="Region">A 48×48 image, 4 bytes a pixel (blue, green, red, alpha), whose checksum goes into the key.</param>
/// <param name="Helper">Five numbers that start the SHA-1-like step.</param>
/// <param name="Executable">The file the keys came from, for messages.</param>
public sealed record WarcScheme(int Version, byte[] Image, byte[] Region, uint[] Helper, string Executable)
{
    /// <summary>What vnt's list of known games adds: extra steps and a decode table (see <see cref="KnownSchemes"/>).</summary>
    internal KnownScheme? Known { get; init; }

    public const int RegionSide = 48;

    public const int RegionBytes = RegionSide * RegionSide * 4;
}
