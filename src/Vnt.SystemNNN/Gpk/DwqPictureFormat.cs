using Vnt.Core.Images;

namespace Vnt.SystemNNN.Gpk;

/// <summary>
/// The image hook for SystemNNN's pictures that image editors don't read as the engine does (<see cref="DwqPicture"/>):
/// plain BMPs and pictures stored with a mask. Each is listed in the game folder's files as its whole entry, header
/// included, which is what the engine reads from a loose <c>.dwq</c> file too: <c>dwq/sys0.gpk/ta_title_bt01.dwq</c>.
/// <c>unpack</c> offers it beside that as a PNG, a mask as its alpha, <c>dwq/sys0.gpk/ta_title_bt01.png</c>, and
/// <c>repack</c> turns an edited one into a PNG entry, or a BMP entry for a plain BMP left opaque, which the engine reads
/// the same way: it takes each entry's kind from its own header.
/// </summary>
internal sealed class DwqPictureFormat : IImageContainerFormat
{
    /// <summary>The extension of an entry offered whole: the engine's own name for its picture files.</summary>
    public const string Extension = ".dwq";

    /// <summary>The one picture's name in the entry.</summary>
    private const string Picture = "picture";

    /// <summary>An entry of a pack in the game folder's files, such as <c>dwq/sys0.gpk/ta_title_bt01.dwq</c>.</summary>
    public bool CanHandle(string path) =>
        path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) && NnnPictures.PackOf(path) is not null;

    /// <exception cref="InvalidDataException">The entry isn't a picture vnt converts.</exception>
    public IImageContainer Open(byte[] data)
    {
        GpkHeader header = GpkHeader.Read(data);
        return header.IsConverted
            ? new Entry(header, data)
            : throw new InvalidDataException($"it's stored as PACKTYPE={header.PackType}, a file vnt offers as it is");
    }

    /// <summary>Beside the entry, as a PNG of the same name: <c>dwq/sys0.gpk/ta_title_bt01.png</c>.</summary>
    public string PicturePath(string path, string picture) => Path.ChangeExtension(path, ".png");

    private sealed class Entry(GpkHeader header, byte[] data) : IImageContainer
    {
        public IReadOnlyList<string> Pictures { get; } = [Picture];

        public RgbaImage Decode(string name) =>
            name == Picture ? DwqPicture.Decode(data) : throw new InvalidDataException($"the entry has no picture named {name}");

        /// <summary>The entry that takes the edited picture's place (<see cref="DwqPicture.Replacement"/>), or the entry as it was.</summary>
        public byte[] Replace(IReadOnlyDictionary<string, RgbaImage> pictures) =>
            pictures.TryGetValue(Picture, out RgbaImage? picture) ? DwqPicture.Replacement(header, picture) : data;
    }
}
