namespace Vnt.Core.Storage;

/// <summary>
/// <c>names.json</c>: speaker names, translated once and applied everywhere they appear. The translator's copy is in
/// <c>translation/</c>; <c>vnt import</c> copies it to <c>store/</c>, which repack uses.
/// </summary>
public sealed record NamesFile : IVersionedFile
{
    public const string FileName = "names.json";

    public int FormatVersion { get; init; } = JsonFiles.CurrentFormatVersion;

    public IReadOnlyList<NameEntry> Names { get; init; } = [];

    public Dictionary<string, string> Translations() =>
        Names.Where(n => !string.IsNullOrEmpty(n.Translation))
            .GroupBy(n => n.Source, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Translation, StringComparer.Ordinal);
}

/// <param name="Source">The name as it appears in the game.</param>
/// <param name="Translation">The English name; empty until translated.</param>
/// <param name="Lines">How many lines this speaker has (for information).</param>
public sealed record NameEntry(string Source, string Translation, int Lines);

/// <summary>
/// <c>glossary.json</c> in the project folder: fixed translations for recurring terms. <c>vnt validate</c> warns when a
/// translated line's Japanese contains a term but its translation doesn't use the agreed English.
/// </summary>
public sealed record GlossaryFile : IVersionedFile
{
    public const string FileName = "glossary.json";

    public int FormatVersion { get; init; } = JsonFiles.CurrentFormatVersion;

    public IReadOnlyList<GlossaryTerm> Terms { get; init; } = [];
}

public sealed record GlossaryTerm(string Source, string Translation, string? Note = null);
