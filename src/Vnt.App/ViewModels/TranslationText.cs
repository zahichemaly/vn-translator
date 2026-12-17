using Vnt.Core.Projects;
using Vnt.Translation;
using Vnt.Workflows.Translation;

namespace Vnt.App.ViewModels;

/// <summary>
/// What <c>vnt translate</c> prints after a run, an estimate, a check or a batch, in the app's words: the same facts,
/// with the buttons in place of the command names.
/// </summary>
internal static class TranslationText
{
    /// <summary>What a run of lines did: a success, or a warning when lines were refused or failed.</summary>
    public static PageMessage Summary(TranslateResult result, TranslationSettings settings)
    {
        if (result.Selected == 0)
        {
            return PageMessage.Info(NothingToTranslate);
        }

        string cache = result.CacheHits > 0 ? $", {result.CacheHits:N0} answered from saved answers" : "";
        var lines = new List<string>
        {
            $"Translated {result.Translated:N0} of {PipelineText.Count(result.Selected, "line")} in {PipelineText.Count(result.Requests, "request")}{cache}.",
        };
        if (result.TranslatedPerScript.Count > 1)
        {
            lines.AddRange(result.TranslatedPerScript
                .OrderBy(s => s.Key, StringComparer.Ordinal)
                .Select(s => $"   {s.Key}: {s.Value:N0}"));
        }

        lines.AddRange(Ids(result.Refused, "refused by the model and left empty (status \"refused\"; the Lines page shows why)"));
        lines.AddRange(Ids(result.Failed, "failed the checks after retries and were left empty (status \"failed\"; the Lines page shows why)"));
        if (result.TooLong > 0)
        {
            lines.Add($"{PipelineText.Count(result.TooLong, "line")} {(result.TooLong == 1 ? "is" : "are")} still too long for the message window; Review lists them.");
        }

        if (result.FallbackLines > 0)
        {
            lines.Add($"{PipelineText.Count(result.FallbackLines, "line")} {(result.FallbackLines == 1 ? "was" : "were")} translated by a fallback model after " +
                $"{settings.Model} declined; each line's \"origin\" names the model.");
        }

        if (Usage(result.Usage, result.Cost) is { } usage)
        {
            lines.Add(usage);
        }

        if (result.StoppedAtMaxCost)
        {
            lines.Add($"Stopped before going over the maximum cost of ${settings.MaxCost:0.00} (maxCost in project.json). Translate again to continue.");
        }

        bool leftEmpty = result.Refused.Count + result.Failed.Count > 0;
        lines.Add(leftEmpty
            ? "Next: translate the lines left empty by hand, then build and install the patch to see them in the game."
            : "Next: read the lines and correct them, then build and install the patch to see them in the game.");
        string text = PipelineText.Lines(lines);
        PageMessage message = leftEmpty || result.StoppedAtMaxCost ? PageMessage.Warning(text) : PageMessage.Success(text);
        return leftEmpty
            ? message.WithLink("Show the empty lines", AppPage.Lines, new LinesTarget(Status: Workflows.Editing.LineStatusFilter.RefusedOrFailed))
            : message.WithLink("Review the lines", AppPage.Lines, new LinesTarget(Status: Workflows.Editing.LineStatusFilter.Machine));
    }

    /// <summary>What a run of speaker names did.</summary>
    public static PageMessage NamesSummary(NamesResult result)
    {
        if (result.Selected == 0)
        {
            return PageMessage.Info("Every speaker name already has a translation.");
        }

        var lines = new List<string> { $"Translated {result.Translated:N0} of {PipelineText.Count(result.Selected, "speaker name")} in names.json." };
        if (result.Left.Count > 0)
        {
            lines.Add($"Still empty: {string.Join(", ", result.Left.Take(20))}{(result.Left.Count > 20 ? ", …" : "")}");
        }

        if (Usage(result.Usage, result.Cost) is { } usage)
        {
            lines.Add(usage);
        }

        lines.Add("Next: check the names, then translate the lines.");
        PageMessage message = result.Left.Count > 0 ? PageMessage.Warning(PipelineText.Lines(lines)) : PageMessage.Success(PipelineText.Lines(lines));
        return message.WithLink("Check the names", AppPage.Names);
    }

    public const string NothingToTranslate =
        "No lines need a translation. Tick \"Redo lines the AI translated before\" to redo lines an earlier run translated.";

    /// <summary>The estimate of a run, as <c>vnt translate --estimate</c> gives it.</summary>
    public static PageMessage Estimate(CostEstimate estimate, TranslateSetup setup)
    {
        if (estimate.Lines == 0)
        {
            return PageMessage.Info(
                "No lines need a translation. Tick \"Redo lines the AI translated before\" to estimate redoing lines an earlier run translated.");
        }

        string provider = ModelWorkflow.ShortName(setup.Provider);
        var lines = new List<string> { $"Estimate for {PipelineText.Count(estimate.Lines, "line")} in {PipelineText.Count(estimate.Requests, "request")} with {setup.Model}:" };
        string cached = estimate.CachedTokens > 0 ? $", {estimate.CachedTokens:N0} of them the instructions read from the cache" : "";
        lines.Add($"   Input: about {estimate.InputTokens:N0} tokens{cached} " +
            (estimate.CountedByProvider ? $"(counted by {provider})." : "(estimated from the text)."));
        lines.Add($"   Output: about {estimate.OutputTokens:N0} tokens " +
            (estimate.MeasuredOutput ? "(measured in earlier runs)." : "(estimated; it gets more accurate once a run has translated some lines)."));
        if (setup.Provider.IsLocal)
        {
            lines.Add(estimate.Time is { } time
                ? $"   Time: {TranslationRun.Duration(time)}, from the speed of earlier runs. Free on a local server."
                : "   Time: unknown until a run has measured the model's speed: translate at most 20 lines first. Free on a local server.");
        }
        else if (estimate.Cost is { } cost)
        {
            lines.Add($"   Cost: about ${cost:0.00}" + (setup.Provider is IBatchProvider ? $", or about ${estimate.BatchCost:0.00} as a batch" : "") +
                $", at {PriceTable.Describe(setup.Settings.Prices)}" + (setup.Settings.Prices?.Source is { } source ? $" ({source})." : "."));
        }
        else
        {
            lines.Add("   Cost: unknown, since the model has no price. Add \"prices\" to the \"translation\" section of project.json.");
        }

        lines.Add(estimate.CountedByProvider
            ? $"Nothing was translated. {provider}'s free token counter was sent the instructions and a few sample requests."
            : "Nothing was sent.");
        return PageMessage.Info(PipelineText.Lines(lines));
    }

    /// <summary>What the check request found, as <c>vnt translate --check</c> says it.</summary>
    public static PageMessage Check(CheckResult result, TranslateSetup setup)
    {
        string answered = $"{setup.Model} answered in {result.Elapsed.TotalSeconds:0.0} s" + (result.Model is { } model && model != setup.Model ? $" (as {model})." : ".");
        if (result.Refusal is not null)
        {
            return PageMessage.Warning($"{answered} The model {result.Refusal}. Try another model, or look at the request with Show prompt.");
        }

        if (result.Problem is not null)
        {
            return PageMessage.Warning($"{answered} It didn't follow the answer format: {result.Problem}. " + (setup.Provider.IsLocal
                ? "Instruction-following models do best. Set \"structuredOutput\": \"json\" in the \"translation\" section of project.json if the server mishandles JSON schemas."
                : "Try again, or choose another model."));
        }

        var lines = new List<string> { $"{answered} It followed the answer format:" };
        lines.AddRange(result.Texts.Select((text, i) => $"   {i + 1}. {text}"));
        return PageMessage.Success(PipelineText.Lines(lines));
    }

    /// <summary>A batch was submitted.</summary>
    public static PageMessage Submitted(BatchJob job) => PageMessage.Success(PipelineText.Lines(new[]
    {
        $"Submitted {PipelineText.Count(job.Lines, "line")} in {PipelineText.Count(job.Requests.Count, "request")} as batch {job.BatchId} with {job.Model}.",
        "Batches cost about half and usually finish within an hour, at most 24 hours. Check it here later, and collect the results within a few days.",
    }));

    /// <summary>"Batch msgbatch_… (claude-…, submitted 2026-12-06 14:05)".</summary>
    public static string Batch(BatchJob job) => $"Batch {job.BatchId} ({job.Model}, submitted {job.Submitted.ToLocalTime():yyyy-MM-dd HH:mm})";

    /// <summary>"Used 1,234 input tokens …", with the cost when the model has prices; null when nothing was sent.</summary>
    private static string? Usage(TokenUsage usage, decimal? cost)
    {
        if (usage.InputTokens + usage.OutputTokens == 0)
        {
            return null;
        }

        string tokens = $"{usage.InputTokens:N0} input tokens ({usage.CacheReadTokens:N0} from the provider's cache), {usage.OutputTokens:N0} output tokens";
        return cost is { } dollars ? $"Cost: about ${dollars:0.00} ({tokens})." : $"Used {tokens}.";
    }

    private static IEnumerable<string> Ids(IReadOnlyList<string> ids, string what)
    {
        if (ids.Count == 0)
        {
            yield break;
        }

        yield return $"{PipelineText.Count(ids.Count, "line")} {(ids.Count == 1 ? "was" : "were")} {what}:";
        foreach (string id in ids.Take(20))
        {
            yield return $"   {id}";
        }

        if (ids.Count > 20)
        {
            yield return $"   … and {ids.Count - 20:N0} more";
        }
    }
}
