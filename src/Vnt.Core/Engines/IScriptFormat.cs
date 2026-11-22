using Vnt.Core.Models;

namespace Vnt.Core.Engines;

/// <summary>Extracts translatable text from one script format and puts translations back.</summary>
public interface IScriptFormat
{
    /// <summary>Stored with each script in the project, e.g. <c>kag</c> or <c>scn</c>.</summary>
    string Id { get; }

    /// <summary>Whether a file at this path is a script in this format.</summary>
    bool CanHandle(string path);

    /// <summary>The script's translatable lines. IDs must be unique and the same every time the same file is read.</summary>
    IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile);

    /// <summary>
    /// The script with <paramref name="translations"/> (unit ID → English text) put in.
    /// Everything else stays exactly as it was.
    /// </summary>
    byte[] Inject(string path, byte[] data, IReadOnlyDictionary<string, string> translations, GameProfile profile);
}
