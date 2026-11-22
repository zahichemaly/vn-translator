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
    /// The script with the translations and translated speaker names put in. Line breaks in translations are
    /// <c>\n</c> and must become the format's own line breaks. Everything else stays exactly as it was.
    /// </summary>
    byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile);

    /// <summary>Problems that would make the game show a translation wrong, such as characters it reads as formatting.</summary>
    IReadOnlyList<string> CheckTranslation(string translation);
}

/// <summary>What to put into a script.</summary>
/// <param name="Translations">Line ID → English text, already word-wrapped.</param>
/// <param name="Names">Speaker name as it appears in the game → English name.</param>
public sealed record PatchContent(IReadOnlyDictionary<string, string> Translations, IReadOnlyDictionary<string, string> Names)
{
    public static IReadOnlyDictionary<string, string> NoNames { get; } = new Dictionary<string, string>();
}
