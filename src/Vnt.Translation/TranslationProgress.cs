namespace Vnt.Translation;

/// <summary>What a translation run reports while it works. Reports can come from several requests at once.</summary>
public abstract record TranslationProgress
{
    /// <summary>The report as the command line prints it.</summary>
    public abstract string Message { get; }
}

/// <summary>A request was answered, and its lines are saved.</summary>
/// <param name="Done">Requests answered so far, this one included.</param>
/// <param name="Total">Requests in the run.</param>
/// <param name="Label">The scene's label within the script, when it has one.</param>
/// <param name="CostSoFar">Dollars spent so far; null without prices.</param>
public sealed record RequestDone(
    int Done, int Total, string Script, string? Label, int Translated, int Refused, int Failed, decimal? CostSoFar)
    : TranslationProgress
{
    public override string Message
    {
        get
        {
            string where = Label is null ? Script : $"{Script} {Label}";
            string extra = string.Concat(
                Refused > 0 ? $", {Refused} refused" : "",
                Failed > 0 ? $", {Failed} failed" : "");
            string spent = CostSoFar is { } c ? $" (${c:0.00} so far)" : "";
            return $"[{Done}/{Total}] {where}: {Translated} translated{extra}{spent}";
        }
    }
}

/// <summary>The provider is busy: the request is sent again after <paramref name="Wait"/>.</summary>
/// <param name="Provider">The provider's display name.</param>
/// <param name="Reason">What the provider said.</param>
public sealed record ProviderBusy(string Provider, string Reason, TimeSpan Wait) : TranslationProgress
{
    public override string Message => $"{Provider} is busy ({Reason}); trying again in {Wait.TotalSeconds:0} s.";
}
