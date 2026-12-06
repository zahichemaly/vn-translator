using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;

namespace Vnt.Workflows.Editing;

/// <summary>The glossary's terms.</summary>
/// <param name="Exists">glossary.json exists; it's optional, and saving creates it.</param>
public sealed record GlossaryData(IReadOnlyList<GlossaryTerm> Terms, bool Exists);

/// <summary>Where a term appears in the game.</summary>
/// <param name="Lines">Lines whose Japanese contains the term.</param>
/// <param name="Missing">Translated lines among them whose English doesn't use the term's, which validate warns about.</param>
public sealed record TermUse(int Lines, int Missing)
{
    public static TermUse None { get; } = new(0, 0);
}

/// <summary>
/// The glossary editor: <c>glossary.json</c> in the project folder, fixed English for recurring terms, which validate
/// checks translated lines against and the AI step sends with every request.
/// </summary>
public static class GlossaryWorkflow
{
    public static string PathOf(Project project) => Path.Combine(project.Root, GlossaryFile.FileName);

    public static async Task<GlossaryData> LoadAsync(Project project, CancellationToken cancellationToken)
    {
        GlossaryFile? file = await StatusReporter.ReadOptionalAsync(PathOf(project), VntJson.Context.GlossaryFile, cancellationToken);
        return new GlossaryData(file?.Terms ?? [], file is not null);
    }

    /// <summary>
    /// The lines each term appears in, and how many translated ones don't use its English, as validate counts them.
    /// One per term, in the same order; no lines when there are no translation files yet.
    /// </summary>
    public static async Task<IReadOnlyList<TermUse>> CountUsesAsync(Project project, IReadOnlyList<GlossaryTerm> terms, CancellationToken cancellationToken)
    {
        GlossaryLines lines = await ReadLinesAsync(project, cancellationToken);
        return terms.Select(lines.CountUse).ToList();
    }

    /// <summary>The game's lines, read once, to count each term's uses in as the terms are typed.</summary>
    public static async Task<GlossaryLines> ReadLinesAsync(Project project, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> paths = ScriptFiles.Enumerate(project.TranslationDirectory);
        TranslationFile[] files = await Task.WhenAll(paths.Select(path => JsonFiles.ReadAsync(path, VntJson.Context.TranslationFile, cancellationToken)));
        return new GlossaryLines(files.SelectMany(f => f.Units).ToArray());
    }

    /// <summary>What's wrong with one row: a missing half, or a term already in the glossary.</summary>
    /// <param name="index">The row's position in <paramref name="terms"/>.</param>
    public static IReadOnlyList<string> Check(IReadOnlyList<GlossaryTerm> terms, int index)
    {
        GlossaryTerm term = terms[index];
        string source = term.Source.Trim(), translation = term.Translation.Trim();
        if (source.Length == 0 && translation.Length == 0)
        {
            return [];
        }

        var problems = new List<string>();
        if (source.Length == 0)
        {
            problems.Add("Add the Japanese term: the English alone checks nothing.");
        }
        else if (translation.Length == 0)
        {
            problems.Add("Add the English: lines aren't checked against a term until it has one.");
        }

        if (source.Length > 0 && terms.Take(index).Any(t => t.Source.Trim() == source))
        {
            problems.Add($"'{source}' is already in the glossary above; lines are checked against both.");
        }

        return problems;
    }

    /// <summary>Writes the terms into glossary.json, leaving out empty rows and the spaces around each term.</summary>
    public static async Task<int> SaveAsync(Project project, IReadOnlyList<GlossaryTerm> terms, CancellationToken cancellationToken)
    {
        List<GlossaryTerm> kept = terms
            .Select(t => new GlossaryTerm(t.Source.Trim(), t.Translation.Trim(), string.IsNullOrWhiteSpace(t.Note) ? null : t.Note.Trim()))
            .Where(t => t.Source.Length > 0 || t.Translation.Length > 0)
            .ToList();
        GlossaryFile file = await StatusReporter.ReadOptionalAsync(PathOf(project), VntJson.Context.GlossaryFile, cancellationToken) ?? new GlossaryFile();
        await JsonFiles.WriteAsync(PathOf(project), file with { Terms = kept }, VntJson.Context.GlossaryFile, cancellationToken);
        return kept.Count;
    }

    internal static TermUse CountUse(GlossaryTerm term, IReadOnlyList<TextUnit> lines)
    {
        string source = term.Source.Trim(), translation = term.Translation.Trim();
        if (source.Length == 0)
        {
            return TermUse.None;
        }

        int found = 0, missing = 0;
        foreach (TextUnit line in lines)
        {
            if (!line.Source.Contains(source, StringComparison.Ordinal))
            {
                continue;
            }

            found++;
            if (translation.Length > 0 && line.IsTranslated
                && !line.Translation.ReplaceLineEndings(" ").Contains(translation, StringComparison.OrdinalIgnoreCase))
            {
                missing++;
            }
        }

        return new TermUse(found, missing);
    }
}

/// <summary>The game's lines, held to count a glossary term's uses in as it's typed.</summary>
public sealed class GlossaryLines
{
    private readonly TextUnit[] _lines;

    internal GlossaryLines(TextUnit[] lines)
    {
        _lines = lines;
    }

    /// <summary>How many lines there are; none before export.</summary>
    public int Count => _lines.Length;

    /// <summary>The lines a term appears in, and how many translated ones don't use its English.</summary>
    public TermUse CountUse(GlossaryTerm term) => GlossaryWorkflow.CountUse(term, _lines);
}
