using Vnt.Core.Images;

namespace Vnt.ShiinaRio.S25;

/// <summary>Shiina Rio's <c>.S25</c> images, each offered as one PNG per frame (see <see cref="S25Image"/>).</summary>
internal sealed class S25Format : IImageContainerFormat
{
    public const string Extension = ".s25";

    public bool CanHandle(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    public IImageContainer Open(byte[] data) => S25Image.Open(data);
}
