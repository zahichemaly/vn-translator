using Vnt.Core.Models;

namespace Vnt.Translation;

/// <summary>What a run would take.</summary>
/// <param name="CachedTokens">Input tokens of the instructions read from the provider's prompt cache.</param>
/// <param name="CountedByProvider">Input tokens were counted by the provider (Anthropic), not estimated.</param>
/// <param name="MeasuredOutput">The output size per line comes from earlier runs of this model.</param>
/// <param name="Time">For local models: the expected time, from the speed of earlier runs.</param>
public sealed record CostEstimate(
    int Requests,
    int Lines,
    long InputTokens,
    long CachedTokens,
    long OutputTokens,
    bool CountedByProvider,
    bool MeasuredOutput,
    decimal? Cost,
    decimal? BatchCost,
    TimeSpan? Time);

/// <summary>
/// <c>vnt translate --estimate</c>: the tokens, cost and (for local models) time of a run, without translating.
/// <list type="bullet">
/// <item>Input: counted by the provider when it can (Anthropic's free token counter, on the instructions and a few
/// sample requests, scaled to the rest), otherwise estimated from the characters.</item>
/// <item>Output: the size per line measured by earlier runs of the model, otherwise a ratio of the Japanese, larger
/// for models that think before answering.</item>
/// <item>The instructions are read from the provider's prompt cache after the first request.</item>
/// </list>
/// </summary>
public static class CostEstimator
{
    private const int CountedSamples = 5;

    public static async Task<CostEstimate> EstimateAsync(TranslateSetup setup, TranslateOptions options, CancellationToken cancellationToken)
    {
        IReadOnlyList<TranslationBatch> batches =
            await TranslationRunner.PlanAsync(setup.Project, setup.Settings, setup.Prompt, options, cancellationToken);
        int lines = batches.Sum(b => b.Lines.Count);
        if (batches.Count == 0)
        {
            return new CostEstimate(0, 0, 0, 0, 0, false, false, 0, 0, TimeSpan.Zero);
        }

        List<string> messages = batches.Select(b => setup.Prompt.BatchMessage(b.Script, b.Label, b.Context, b.Lines)).ToList();
        long systemTokens = TokenEstimate.Of(setup.Prompt.System);
        double tokensPerChar = messages.Sum(m => (double)TokenEstimate.Of(m)) / Math.Max(1, messages.Sum(m => m.Length));
        bool counted = false;
        bool canCount = setup.Provider.ApiKeyVariable is null || !string.IsNullOrEmpty(setup.Connection.ApiKey);
        try
        {
            if (canCount && await CountAsync(setup, "", cancellationToken) is { } system)
            {
                long sampleTokens = 0, sampleChars = 0;
                foreach (string message in messages.Take(CountedSamples))
                {
                    sampleTokens += (await CountAsync(setup, message, cancellationToken) ?? system) - system;
                    sampleChars += message.Length;
                }

                systemTokens = system;
                tokensPerChar = sampleChars > 0 ? (double)sampleTokens / sampleChars : tokensPerChar;
                counted = true;
            }
        }
        catch (ProviderException)
        {
            // Counting is a convenience: without it, the character-based estimate stands.
        }

        long input = batches.Count * systemTokens + (long)Math.Ceiling(messages.Sum(m => m.Length) * tokensPerChar);
        long cached = setup.Provider.IsLocal ? 0 : systemTokens * (batches.Count - 1);

        MeasuredUsage? measured = UsageStats.Read(setup.Project.Root, $"{setup.Provider.Id}/{setup.Model}");
        bool measuredOutput = measured is { Lines: >= 20 };
        bool thinks = setup.Settings.ModelInfo?.Capabilities?["effort"] is not null;
        long output = measuredOutput
            ? (long)Math.Ceiling((double)measured!.OutputTokens / measured.Lines * lines)
            : batches.SelectMany(b => b.Lines).Sum(line => (long)Math.Ceiling((TokenEstimate.Of(line.Source) * 1.2 + 15) * (thinks ? 1.5 : 1)));

        decimal? cost = PriceTable.Cost(setup.Settings.Prices, new TokenUsage(input, output, cached));
        TimeSpan? time = setup.Provider.IsLocal && measured is { Lines: > 0, Seconds: > 0 }
            ? TimeSpan.FromSeconds(measured.Seconds / measured.Lines * lines)
            : null;
        return new CostEstimate(batches.Count, lines, input, cached, output, counted, measuredOutput, cost, cost / 2, time);
    }

    private static Task<long?> CountAsync(TranslateSetup setup, string message, CancellationToken cancellationToken) =>
        setup.Provider.CountTokensAsync(
            setup.Connection,
            new ProviderRequest(setup.Model, setup.Prompt.System, message.Length > 0 ? message : "-", 1, setup.Settings.Options, null),
            cancellationToken);
}
