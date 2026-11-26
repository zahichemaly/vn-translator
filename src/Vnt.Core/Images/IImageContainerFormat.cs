namespace Vnt.Core.Images;

/// <summary>
/// An image format of the engine's own that ordinary image editors can't open, often holding several pictures, such as
/// Shiina Rio's <c>.S25</c> (the frames of a menu: buttons, captions, their highlighted versions). <c>unpack</c> offers
/// each picture as a PNG to edit, and <c>repack</c> puts the edited ones back into a copy of the file.
/// </summary>
public interface IImageContainerFormat
{
    /// <summary>Whether a file at this path is in this format.</summary>
    bool CanHandle(string path);

    /// <summary>Reads the file's list of pictures.</summary>
    /// <exception cref="InvalidDataException">The file isn't in this format, or is damaged; the message says why.</exception>
    IImageContainer Open(byte[] data);
}

/// <summary>One file of an <see cref="IImageContainerFormat"/>, opened.</summary>
public interface IImageContainer
{
    /// <summary>
    /// The pictures' names, in the file's order. Each is a plain name, unique in the file and the same every time the
    /// file is read, such as <c>0011</c> for the frame in slot 11; the picture is offered as <c>&lt;name&gt;.png</c>.
    /// </summary>
    IReadOnlyList<string> Pictures { get; }

    /// <summary>The picture with this name, as the game shows it.</summary>
    /// <exception cref="InvalidDataException">The picture's data is damaged.</exception>
    RgbaImage Decode(string name);

    /// <summary>
    /// The file with these pictures (name → new picture) in place of the originals, in a form the game reads. Pictures
    /// not given look as before. A picture may have a new size; the game places it where the original was.
    /// </summary>
    byte[] Replace(IReadOnlyDictionary<string, RgbaImage> pictures);
}
