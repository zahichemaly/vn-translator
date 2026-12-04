using Vnt.Core.Images;

namespace Vnt.KiriKiri.Pimg;

/// <summary>KAGEX's <c>.pimg</c> layered pictures, each layer offered as one PNG (see <see cref="PimgImage"/>).</summary>
internal sealed class PimgFormat : IImageContainerFormat
{
    public const string Extension = ".pimg";

    public bool CanHandle(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    public IImageContainer Open(byte[] data) => PimgImage.Open(data);
}
