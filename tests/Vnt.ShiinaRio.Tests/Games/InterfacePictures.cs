using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Images;
using Vnt.Core.Pipeline;
using Vnt.ShiinaRio.S25;
using Vnt.ShiinaRio.Warc;

namespace Vnt.ShiinaRio.Tests;

/// <summary>Checks on a test game's interface pictures, the .S25 files of its data archive.</summary>
internal static class InterfacePictures
{
    /// <summary>An .S25 file of the game's data archive, decrypted with the game's own keys.</summary>
    public static async Task<S25Image> OpenAsync(string game, string archive, string file)
    {
        var engine = new ShiinaRioEngine();
        using var reader = (WarcReader)engine.Archive!.Open(Installer.FindOriginal(game, archive));
        using var output = new MemoryStream();
        await reader.ExtractAsync(reader.WarcEntries.First(e => e.Path.Equals(file, StringComparison.OrdinalIgnoreCase)), output, CancellationToken.None);
        return S25Image.Open(output.ToArray());
    }

    /// <summary>
    /// Replaces one frame with a painted copy and checks the result: the frame shows the new picture where the old one
    /// was drawn, every other frame looks as before, and frames outside <paramref name="rewritten"/> keep their data.
    /// Returns the frames that were written again.
    /// </summary>
    public static IReadOnlyCollection<int> AssertReplacing(S25Image original, string picture)
    {
        Dictionary<string, RgbaImage> before = original.Pictures.ToDictionary(n => n, original.Decode);
        RgbaImage painted = new(before[picture].Width, before[picture].Height, (byte[])before[picture].Pixels.Clone());
        painted.Pixels.AsSpan(0, Math.Min(painted.Pixels.Length, 4 * 64)).Fill(255);
        int slot = int.Parse(picture, System.Globalization.CultureInfo.InvariantCulture);
        IReadOnlyCollection<int> rewritten = original.FramesToRewrite([original.Frame(slot)!.Offset]);

        S25Image patched = S25Image.Open(original.Replace(new Dictionary<string, RgbaImage> { [picture] = painted }));

        Assert.IsTrue(patched.Decode(picture).LooksLike(painted), picture);
        Assert.AreEqual((original.Frame(slot)!.X, original.Frame(slot)!.Y), (patched.Frame(slot)!.X, patched.Frame(slot)!.Y));
        foreach ((string name, RgbaImage image) in before.Where(b => b.Key != picture))
        {
            Assert.IsTrue(patched.Decode(name).LooksLike(image), $"{name} looks as before.");
            int at = int.Parse(name, System.Globalization.CultureInfo.InvariantCulture);
            bool moved = rewritten.Contains(original.Frame(at)!.Offset);
            Assert.AreEqual(moved, patched.Frame(at)!.Offset != original.Frame(at)!.Offset, $"{name} moved only if rewritten.");
        }

        return rewritten;
    }
}
