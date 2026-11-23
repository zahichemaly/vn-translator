using Vnt.Core;
using Vnt.Core.Models;

namespace Vnt.Translation;

/// <summary>Lines translated in one request, with the lines before them for continuity.</summary>
/// <param name="Label">The scene's label, when the script has labels.</param>
public sealed record TranslationBatch(string Script, string? Label, IReadOnlyList<TextUnit> Lines, IReadOnlyList<TextUnit> Context);

/// <summary>
/// Groups the lines to translate into requests: in script order, never across scripts, at most <c>batchLines</c>
/// lines each, each with the <c>contextLines</c> lines before it. A new scene (label) starts a new request when the
/// current one is at least half full; smaller scenes share a request.
/// </summary>
public static class BatchPlanner
{
    public const int DefaultBatchLines = 60;
    public const int DefaultContextLines = 8;

    /// <param name="scripts">Each script's lines, in order.</param>
    /// <param name="selected">Which lines to translate.</param>
    /// <param name="limit">At most this many lines in all.</param>
    public static List<TranslationBatch> Plan(
        IReadOnlyList<(string Script, IReadOnlyList<TextUnit> Units)> scripts,
        Func<TextUnit, bool> selected,
        int batchLines,
        int contextLines,
        int? limit = null)
    {
        var batches = new List<TranslationBatch>();
        int taken = 0;
        foreach ((string script, IReadOnlyList<TextUnit> units) in scripts)
        {
            var current = new List<TextUnit>();
            string? label = null;
            int first = 0;

            void Flush()
            {
                if (current.Count > 0)
                {
                    int start = Math.Max(0, first - contextLines);
                    batches.Add(new TranslationBatch(script, label, current.ToList(), units.Skip(start).Take(first - start).ToList()));
                    current.Clear();
                }
            }

            for (int i = 0; i < units.Count && (limit is null || taken < limit); i++)
            {
                TextUnit unit = units[i];
                if (!selected(unit))
                {
                    continue;
                }

                // A new scene starts a new request once the current one is half full. Some scripts label nearly
                // every message (KAG save points, as in the third test game), so a label alone isn't a scene.
                if (current.Count > 0
                    && (current.Count >= batchLines || (unit.Context.Label != label && current.Count >= Math.Max(1, batchLines / 2))))
                {
                    Flush();
                }

                if (current.Count == 0)
                {
                    label = unit.Context.Label;
                    first = i;
                }

                current.Add(unit);
                taken++;
            }

            Flush();
            if (limit is not null && taken >= limit)
            {
                break;
            }
        }

        return batches;
    }

    /// <summary>
    /// Shrinks the batch and context sizes so a request fits a model's context window, for local models with small
    /// windows. Unchanged when the window size isn't known.
    /// </summary>
    /// <param name="systemTokens">The fixed instructions' estimated size.</param>
    /// <param name="sample">Lines whose average size is used for the estimate.</param>
    public static (int BatchLines, int ContextLines) FitToContext(
        int? contextTokens, int systemTokens, int batchLines, int contextLines, IReadOnlyList<TextUnit> sample)
    {
        if (contextTokens is not { } window || sample.Count == 0)
        {
            return (batchLines, contextLines);
        }

        double source = sample.Average(u => TokenEstimate.Of(u.Source) + TokenEstimate.Of(u.Speaker ?? "") + 12);
        double perLine = source + source * 1.5 + 12;   // the line in, and its English out (with room for thinking)
        double perContextLine = source * 2;            // Japanese and English
        double available = window - systemTokens - 512;
        if (available < perLine)
        {
            throw new VntException(
                $"The model's context window ({window:N0} tokens) is too small for vnt's instructions (about " +
                $"{systemTokens:N0} tokens). Shorten prompt.md or the context files, or choose a model with a larger window.");
        }

        int context = (int)Math.Min(contextLines, available * 0.2 / perContextLine);
        int lines = (int)Math.Clamp((available - context * perContextLine) / perLine, 1, batchLines);
        return (lines, Math.Max(0, context));
    }
}

/// <summary>Rough token counts for sizing requests, without a tokenizer.</summary>
public static class TokenEstimate
{
    /// <summary>About one token per Japanese character and one per four characters of other text.</summary>
    public static int Of(string text)
    {
        double tokens = 0;
        foreach (char c in text)
        {
            tokens += c >= '　' ? 1 : 0.25;
        }

        return (int)Math.Ceiling(tokens);
    }
}
