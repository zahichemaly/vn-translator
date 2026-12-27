using System.Text.Json;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;

namespace Vnt.Core.Pipeline;

/// <summary>A problem with one translated line, as <c>vnt validate</c> reports it.</summary>
public sealed record LineProblem(IssueSeverity Severity, string Message);

/// <summary>What the checks found in one translated line.</summary>
/// <param name="Shrunk">Too long for the message window at the normal size: repack draws it smaller.</param>
/// <param name="Split">Too long for the message window: repack splits it into several messages.</param>
public sealed record LineCheck(IReadOnlyList<LineProblem> Problems, bool Shrunk = false, bool Split = false)
{
    /// <summary>Nothing to report, as for a line without a translation.</summary>
    public static LineCheck None { get; } = new(Array.Empty<LineProblem>());

    public bool HasErrors => Problems.Any(p => p.Severity == IssueSeverity.Error);

    public bool HasWarnings => Problems.Any(p => p.Severity == IssueSeverity.Warning);
}

/// <summary>
/// The checks <c>vnt validate</c> makes on each translated line: a note in place of the English ("[Not translated]"),
/// placeholders that don't match the Japanese, text the game would misread, lines too long for the message window,
/// and glossary terms that weren't used. The app's editor runs them as a line is edited.
/// </summary>
public sealed class LineChecker
{
    private readonly WrapSettings _wrap;
    private readonly TextFitter? _fitter;
    private readonly IReadOnlyList<GlossaryTerm> _terms;
    private readonly IReadOnlyDictionary<string, IScriptFormat> _formats;

    private LineChecker(WrapSettings wrap, TextFitter? fitter, IReadOnlyList<GlossaryTerm> terms, IReadOnlyDictionary<string, IScriptFormat> formats)
    {
        _wrap = wrap;
        _fitter = fitter;
        _terms = terms;
        _formats = formats;
    }

    /// <summary>The checks for this project: its word wrap, its glossary, and each script's format.</summary>
    public static async Task<LineChecker> CreateAsync(IEngine engine, Project project, CancellationToken cancellationToken)
    {
        WrapSettings wrap = project.Config.Wrap ?? new WrapSettings();
        TextFitter? fitter = wrap.Mode == WrapMode.Off ? null : new TextFitter(wrap, project.Root, engine.LoadFont);
        GlossaryFile? glossary = await StatusReporter.ReadOptionalAsync(
            Path.Combine(project.Root, GlossaryFile.FileName), VntJson.Context.GlossaryFile, cancellationToken);
        IReadOnlyList<GlossaryTerm> terms = glossary?.Terms.Where(t => t.Source.Length > 0 && t.Translation.Length > 0).ToList() ?? new List<GlossaryTerm>();
        return new LineChecker(wrap, fitter, terms, await ReadFormatsAsync(engine, project, cancellationToken));
    }

    /// <summary>The format of a script, from the project's own copy of it; null when the script isn't in the project.</summary>
    public IScriptFormat? FormatOf(string script)
    {
        string? normalized = SafePaths.Normalize(script);
        return normalized is not null && _formats.TryGetValue(normalized, out IScriptFormat? format) ? format : null;
    }

    /// <summary>Checks a line of a script with this translation. A line without one has nothing to check.</summary>
    public LineCheck Check(string script, TextUnit unit, string translation) => Check(FormatOf(script), unit, translation);

    /// <summary>Checks a line whose script has this format, in the order validate lists the problems.</summary>
    public LineCheck Check(IScriptFormat? format, TextUnit unit, string translation)
    {
        if (string.IsNullOrEmpty(translation))
        {
            return LineCheck.None;
        }

        var problems = new List<LineProblem>();
        if (StandInNote.Find(unit.Source, translation) is { } note)
        {
            problems.Add(new LineProblem(IssueSeverity.Warning, $"the English is only the note \"{note}\", not a translation, and the game would show it"));
        }

        if (!Placeholders.Match(unit.Source, translation))
        {
            problems.Add(new LineProblem(IssueSeverity.Error, $"placeholders don't match the Japanese: {Placeholders.DescribeDifference(unit.Source, translation)}"));
        }

        foreach (string problem in format?.CheckTranslation(unit, translation) ?? Array.Empty<string>())
        {
            problems.Add(new LineProblem(IssueSeverity.Error, problem));
        }

        bool shrunk = false, split = false;
        if (_fitter is not null && _wrap.Applies(unit.Kind))
        {
            bool canShrink = Repacker.CanShrink(_fitter, format);
            TextFit fit = _fitter.Fit(format?.PrepareTranslation(translation) ?? translation, canShrink);
            if (fit.Lines > _wrap.MaxLines && format is { CanSplitMessages: true })
            {
                split = true;
            }
            else if (fit.Lines > _wrap.MaxLines)
            {
                string size = canShrink ? $" even drawn at {_fitter.MinScale}%" : "";
                problems.Add(new LineProblem(IssueSeverity.Warning, $"needs {fit.Lines} lines{size}, but the message window shows {_wrap.MaxLines}"));
            }
            else if (fit.Scale < 100)
            {
                shrunk = true;
            }
        }

        // A line break between a term's words (a pre-broken summary, say) still counts as using it.
        string flat = _terms.Count == 0 ? translation : translation.ReplaceLineEndings(" ");
        foreach (GlossaryTerm term in _terms)
        {
            if (unit.Source.Contains(term.Source, StringComparison.Ordinal)
                && !flat.Contains(term.Translation, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add(new LineProblem(IssueSeverity.Warning, $"the Japanese has '{term.Source}', but the translation doesn't use '{term.Translation}'"));
            }
        }

        return problems.Count == 0 && !shrunk && !split ? LineCheck.None : new LineCheck(problems, shrunk, split);
    }

    /// <summary>Each script's format, by its path in <c>raw/</c>, from the header of its file in <c>store/</c>.</summary>
    private static async Task<IReadOnlyDictionary<string, IScriptFormat>> ReadFormatsAsync(IEngine engine, Project project, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> paths = ScriptFiles.Enumerate(project.StoreDirectory);
        string?[] ids = await Task.WhenAll(paths.Select(path => ReadFormatIdAsync(path, cancellationToken)));
        // Like the file system the files are found in, so a script named in another case still finds its file.
        var formats = new Dictionary<string, IScriptFormat>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < paths.Count; i++)
        {
            string relative = SafePaths.ToRelative(project.StoreDirectory, paths[i]);
            string script = relative[..^ScriptFiles.Extension.Length];
            if (engine.ScriptFormats.FirstOrDefault(f => f.Id == ids[i]) is { } format && SafePaths.Normalize(script) is { } normalized)
            {
                formats[normalized] = format;
            }
        }

        return formats;
    }

    /// <summary>
    /// A store file's <c>format</c>, which vnt writes before the lines, so only the start of the file is read. The
    /// whole file is read when the start doesn't have it.
    /// </summary>
    internal static async Task<string?> ReadFormatIdAsync(string storePath, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[4096];
        int read;
        await using (FileStream stream = File.OpenRead(storePath))
        {
            read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        }

        if (FindFormat(buffer.AsSpan(0, read), isFinalBlock: read < buffer.Length) is { } found)
        {
            return found;
        }

        StoreFile store = await JsonFiles.ReadAsync(storePath, VntJson.Context.StoreFile, cancellationToken);
        return store.Format;
    }

    private static string? FindFormat(ReadOnlySpan<byte> json, bool isFinalBlock)
    {
        var reader = new Utf8JsonReader(json, isFinalBlock, default);
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1)
                {
                    continue;
                }

                if (reader.ValueTextEquals("format"u8))
                {
                    return reader.Read() && reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
                }

                if (reader.ValueTextEquals("units"u8))
                {
                    return null;
                }
            }
        }
        catch (JsonException)
        {
            // Not what vnt writes: the whole file is read, which reports the problem.
        }

        return null;
    }
}
