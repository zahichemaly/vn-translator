namespace Vnt.Core.Images;

/// <summary>
/// An image format of the engine's own that ordinary image editors can't open, often holding several pictures, such as
/// Shiina Rio's <c>.S25</c> (the frames of a menu: buttons, captions, their highlighted versions) or KAGEX's <c>.pimg</c>
/// (the layers of a screen's Photoshop design). <c>unpack</c> offers
/// each picture as a PNG to edit, and <c>repack</c> puts the edited ones back into a copy of the file.
/// </summary>
public interface IImageContainerFormat
{
    /// <summary>Whether a file at this path is in this format.</summary>
    bool CanHandle(string path);

    /// <summary>Reads the file's list of pictures.</summary>
    /// <exception cref="InvalidDataException">The file isn't in this format, or is damaged; the message says why.</exception>
    IImageContainer Open(byte[] data);

    /// <summary>
    /// Where a picture of the file at <paramref name="path"/> is offered: in a folder named after the file, as
    /// <c>&lt;name&gt;.png</c> (<c>SYSTEM.S25/0011.png</c>). A format whose files each hold one picture may offer it
    /// beside the file instead, such as SystemNNN's <c>dwq/sys0.gpk/ta_title_bt01.dwq</c> as
    /// <c>dwq/sys0.gpk/ta_title_bt01.png</c>, as long as no other picture of the game is offered at that path.
    /// </summary>
    string PicturePath(string path, string picture) => Storage.ImageEntry.PicturePath(path, picture);
}

/// <summary>One file of an <see cref="IImageContainerFormat"/>, opened.</summary>
public interface IImageContainer
{
    /// <summary>
    /// The pictures' names, in the file's order. Each is unique in the file, ignoring case, and the same every time the
    /// file is read: a plain name, such as <c>0011</c> for the frame in slot 11, or names joined by <c>/</c> for a
    /// picture in groups, such as <c>title/buttons/off</c>, each a name Windows accepts for a file or folder. The
    /// picture is offered at <see cref="IImageContainerFormat.PicturePath"/>: as <c>&lt;name&gt;.png</c>, in a folder
    /// named after the file, unless the format says otherwise.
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
