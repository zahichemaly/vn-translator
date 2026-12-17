using System.Text.RegularExpressions;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;

namespace Vnt.Translation;

/// <summary>Which lines <c>vnt translate</c> fills.</summary>
/// <param name="Limit">At most this many lines, for trials and comparisons.</param>
/// <param name="Scripts">Only scripts matching these patterns (comma-separated, <c>*</c> and <c>?</c> allowed).</param>
/// <param name="Retranslate">Also redo lines an earlier run translated (<c>machine</c>).</param>
/// <param name="IncludeReviewed">With <paramref name="Retranslate"/>: also replace lines a person wrote or reviewed.</param>
/// <param name="UseCache">Reuse saved answers for identical requests.</param>
public sealed record TranslateOptions(
    int? Limit = null, string? Scripts = null, bool Retranslate = false, bool IncludeReviewed = false, bool UseCache = true);

/// <summary>Everything a run needs, set up by the command.</summary>
/// <param name="Model">The model to use; normally <c>Settings.Model</c>, or another one for this run.</param>
/// <param name="FormatFor">The script format of a script path, for its translation checks.</param>
/// <param name="Fits">Whether a translation fits the message window (shrinking included); null without word wrap.</param>
public sealed record TranslateSetup(
    Project Project,
    TranslationSettings Settings,
    string Model,
    ITranslationProvider Provider,
    ProviderConnection Connection,
    PromptBuilder Prompt,
    Func<string, IScriptFormat?> FormatFor,
    Func<string, TextUnit, string, bool>? Fits);

/// <summary>What a run did.</summary>
/// <param name="Selected">Lines that needed a translation.</param>
/// <param name="TooLong">Translated lines still too long for the window after a retry; <c>validate</c> lists them.</param>
/// <param name="Cost">Dollars spent, from the providers' usage and the saved prices; null without prices.</param>
/// <param name="StoppedAtMaxCost">The run stopped before its cost went over <c>maxCost</c>.</param>
/// <param name="FallbackLines">Lines another model translated after the chosen one refused (Anthropic's fallbacks).</param>
public sealed record TranslateResult(
    int Selected,
    int Requests,
    int CacheHits,
    int Translated,
    int TooLong,
    IReadOnlyList<string> Refused,
    IReadOnlyList<string> Failed,
    IReadOnlyDictionary<string, int> TranslatedPerScript,
    TokenUsage Usage,
    decimal? Cost,
    bool StoppedAtMaxCost,
    int FallbackLines = 0);

/// <summary>What <c>vnt translate --check</c> found.</summary>
/// <param name="Model">The model that answered, as the server reported it.</param>
/// <param name="Problem">Why the answer can't be used, or null when it followed the format.</param>
public sealed record CheckResult(TimeSpan Elapsed, string? Model, string? Refusal, string? Problem, IReadOnlyList<string> Texts);

/// <summary>What <c>vnt translate --names</c> did.</summary>
public sealed record NamesResult(int Selected, int Translated, IReadOnlyList<string> Left, TokenUsage Usage, decimal? Cost);

/// <summary>
/// <c>vnt translate</c>: fills empty lines of the translation files with the AI model, a scene at a time.
/// <list type="bullet">
/// <item>Every answer is checked: each line once, not empty, placeholders matching, the format's own rules, and the
/// length. Lines with problems are asked again with the reason, up to two times, then marked <c>failed</c>; lines
/// too long get one retry asking for a shorter version.</item>
/// <item>A refused request is split in halves to find the lines that trigger it; those are marked
/// <c>refused</c>. A note in place of a line's English ("[Not translated]", <see cref="StandInNote"/>) is a refusal
/// too, and an answer made mostly of them is taken as the whole request's.</item>
/// <item>Translated lines get status <c>machine</c> and an origin (provider, model, date, prompt hash). Lines a
/// person wrote are never replaced unless asked.</item>
/// <item>Nothing but English goes into a translation. Why a line wasn't translated (its check, the refusal, the
/// request's error) goes into its <see cref="TextUnit.Error"/>, which a later translation clears.</item>
/// <item>Each translation file is saved after every request, so an interrupted run loses at most the requests in
/// flight, and running again resumes.</item>
/// </list>
/// </summary>
public sealed partial class TranslationRunner
{
    private const int FormatRetries = 2;
    private const int SendAttempts = 6;

    private readonly TranslateSetup _setup;
    private readonly TranslationCache _cache;
    private readonly IProgress<TranslationProgress>? _progress;
    private readonly TimeProvider _time;
    private readonly object _tally = new();
    private TokenUsage _usage = TokenUsage.None;
    private TokenUsage _batchUsage = TokenUsage.None;
    private int _requests;
    private int _cacheHits;

    public TranslationRunner(
        TranslateSetup setup, bool useCache, IProgress<TranslationProgress>? progress = null, TimeProvider? time = null)
    {
        _setup = setup;
        _cache = new TranslationCache(setup.Project.Root, useCache);
        _progress = progress;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Dollars spent so far; batch answers cost half.</summary>
    private decimal? Cost => PriceTable.Cost(_setup.Settings.Prices, _usage) is { } normal
        ? normal + (PriceTable.Cost(_setup.Settings.Prices, _batchUsage) ?? 0) / 2
        : null;

    /// <summary>The requests a run would send, without sending anything (for <c>--show-prompt</c>).</summary>
    public static async Task<IReadOnlyList<TranslationBatch>> PlanAsync(
        Project project, TranslationSettings? settings, PromptBuilder prompt, TranslateOptions options, CancellationToken cancellationToken) =>
        Plan(await LoadFilesAsync(project, options.Scripts, cancellationToken), settings, prompt, options);

    private static List<TranslationBatch> Plan(List<ScriptFile> files, TranslationSettings? settings, PromptBuilder prompt, TranslateOptions options)
    {
        // Empty lines always, and lines an earlier run filled with a note in place of the English ("[Not translated]");
        // other lines an earlier run wrote only with --retranslate; lines a person wrote or reviewed only when reviewed
        // lines are included too. A line's reviewed text is never replaced: only its translation is.
        bool Selected(TextUnit unit) =>
            !unit.IsTranslated
            || IsStandIn(unit)
            || (options.Retranslate && (unit.EffectiveStatus == TranslationStatus.Machine || options.IncludeReviewed));

        List<TextUnit> sample = files.SelectMany(f => f.Units).Where(Selected).Take(200).ToList();
        (int batchLines, int contextLines) = BatchPlanner.FitToContext(
            settings?.ModelInfo?.ContextTokens,
            TokenEstimate.Of(prompt.System),
            settings?.BatchLines ?? BatchPlanner.DefaultBatchLines,
            settings?.ContextLines ?? BatchPlanner.DefaultContextLines,
            sample);
        return BatchPlanner.Plan(
            files.Select(f => (f.Script, f.Units)).ToList(), Selected, batchLines, contextLines, options.Limit);
    }

    /// <summary>Translates the selected lines and saves them into the translation files.</summary>
    public async Task<TranslateResult> RunAsync(TranslateOptions options, CancellationToken cancellationToken)
    {
        List<ScriptFile> files = await LoadFilesAsync(_setup.Project, options.Scripts, cancellationToken);
        List<TranslationBatch> batches = Plan(files, _setup.Settings, _setup.Prompt, options);

        var outcome = new RunOutcome(_setup.Model);
        long started = _time.GetTimestamp();
        int concurrency = Math.Max(1, _setup.Settings.Concurrency ?? (_setup.Provider.IsLocal ? 1 : 4));
        using var slots = new SemaphoreSlim(concurrency);
        var running = new List<Task>();
        Exception? failure = null;
        bool stoppedAtMaxCost = false;
        int finished = 0;
        var reportGate = new Lock();
        Dictionary<string, ScriptFile> byScript = files.ToDictionary(f => f.Script, StringComparer.Ordinal);

        foreach (TranslationBatch batch in batches)
        {
            await slots.WaitAsync(cancellationToken);
            if (Volatile.Read(ref failure) is not null || OverBudget())
            {
                stoppedAtMaxCost |= failure is null;
                slots.Release();
                break;
            }

            running.Add(Task.Run(async () =>
            {
                try
                {
                    var result = new BatchOutcome();
                    try
                    {
                        await TranslateLinesAsync(batch, batch.Lines, null, FormatRetries, canShorten: true, result, cancellationToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // The run stops. What the request translated before the error is kept, and its other lines
                        // say why they weren't.
                        Interlocked.CompareExchange(ref failure, ex, null);
                        result.Stop(batch.Lines, $"The request failed: {RequestError(ex)}");
                        await byScript[batch.Script].ApplyAsync(result, _setup, _time, _setup.Prompt.Hash, CancellationToken.None);
                        outcome.Add(batch.Script, result);
                        return;
                    }

                    await byScript[batch.Script].ApplyAsync(result, _setup, _time, _setup.Prompt.Hash, cancellationToken);
                    outcome.Add(batch.Script, result);
                    lock (reportGate)
                    {
                        // Counted and reported together, so the reports come in order: [1/n], [2/n], …
                        _progress?.Report(Progress(++finished, batches.Count, batch, result));
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Interlocked.CompareExchange(ref failure, ex, null);
                }
                finally
                {
                    slots.Release();
                }
            }, cancellationToken));
        }

        await Task.WhenAll(running);
        if (_requests > 0 && outcome.Translated > 0)
        {
            await UsageStats.AddAsync(
                _setup.Project.Root, $"{_setup.Provider.Id}/{_setup.Model}", outcome.Translated, _usage, _time.GetElapsedTime(started), CancellationToken.None);
        }

        if (failure is not null)
        {
            throw failure is VntException ? failure : new VntException(failure.Message, failure);
        }

        return new TranslateResult(
            batches.Sum(b => b.Lines.Count),
            _requests,
            _cacheHits,
            outcome.Translated,
            outcome.TooLong,
            outcome.Refused,
            outcome.Failed,
            outcome.PerScript,
            _usage,
            Cost,
            stoppedAtMaxCost,
            outcome.FallbackLines);
    }

    /// <summary>
    /// <c>vnt translate --check</c>: one short request of two lines, to see whether the provider answers, which model
    /// replies, and whether it follows the answer format. Nothing is saved.
    /// </summary>
    public static async Task<CheckResult> CheckAsync(TranslateSetup setup, CancellationToken cancellationToken)
    {
        TextUnit[] lines =
        [
            new() { Id = "check#1", Speaker = "春香", Source = "おはよう！今日もいい天気だね。", Context = new TextContext(1) },
            new() { Id = "check#2", Source = "{[l]}じゃあ、行こうか。", Context = new TextContext(2) },
        ];
        var request = new ProviderRequest(
            setup.Model,
            setup.Prompt.System,
            setup.Prompt.BatchMessage("vnt check", null, [], lines),
            Math.Min(setup.Settings.ModelInfo?.MaxOutputTokens ?? 8_000, 8_000),
            setup.Settings.Options,
            WantsSchema(setup.Settings) ? PromptBuilder.OutputSchema() : null);

        long started = TimeProvider.System.GetTimestamp();
        ProviderReply reply;
        try
        {
            reply = await setup.Provider.SendAsync(setup.Connection, request, cancellationToken);
        }
        catch (ProviderException ex)
        {
            throw Failed(setup.Provider, ex);
        }

        TimeSpan elapsed = TimeProvider.System.GetElapsedTime(started);
        if (reply.Refusal is not null)
        {
            return new CheckResult(elapsed, reply.ModelUsed, reply.Refusal, null, []);
        }

        ParsedAnswer answer = AnswerReader.Read(reply.Text);
        var texts = new List<string>();
        string? problem = answer.Error;
        for (int i = 0; problem is null && i < lines.Length; i++)
        {
            if (!answer.Texts.TryGetValue(i + 1, out string? text))
            {
                problem = $"line {i + 1} was missing from the answer";
            }
            else if (answer.Anchors.GetValueOrDefault(i + 1) is { } anchor && !LineAnchor.Matches(lines[i].Source, anchor))
            {
                problem = $"line {i + 1}'s entry was for another line (its \"jp\" was \"{anchor}\")";
            }
            else if (!Placeholders.Match(lines[i].Source, text))
            {
                problem = $"line {i + 1} lost its placeholder ({Placeholders.DescribeDifference(lines[i].Source, text)})";
            }
            else
            {
                texts.Add(OneLine(text));
            }
        }

        return new CheckResult(elapsed, reply.ModelUsed, null, problem, texts);
    }

    /// <summary>A request for a batch message, with room for the answer (and the model's thinking).</summary>
    private ProviderRequest Request(string message, int lineCount) => new(
        _setup.Model,
        _setup.Prompt.System,
        message,
        MaxOutputTokens(_setup.Settings, _setup.Prompt.System, message, lineCount),
        _setup.Settings.Options,
        WantsSchema(_setup.Settings) ? PromptBuilder.OutputSchema() : null);

    /// <summary>
    /// Room for the answer and the model's thinking: 400 tokens a line, at least 4,096, within the model's maximum.
    /// When the context window is known (local models), no more than what the request leaves of it, since a local
    /// server can't answer past its window.
    /// </summary>
    internal static int MaxOutputTokens(TranslationSettings settings, string system, string message, int lineCount)
    {
        int wanted = Math.Min(settings.ModelInfo?.MaxOutputTokens ?? 32_000, Math.Max(4_096, lineCount * 400));
        return settings.ModelInfo?.ContextTokens is { } window
            ? Math.Max(512, Math.Min(wanted, window - TokenEstimate.Of(system) - TokenEstimate.Of(message) - 256))
            : wanted;
    }

    /// <summary>
    /// Whether to ask for JSON-schema output: not when the project says "json", nor when the model's list entry
    /// says it doesn't support structured output.
    /// </summary>
    internal static bool WantsSchema(TranslationSettings settings) =>
        !string.Equals(settings.StructuredOutput, "json", StringComparison.OrdinalIgnoreCase)
        && (settings.ModelInfo?.Capabilities?["structuredOutputs"] is not System.Text.Json.Nodes.JsonValue supported
            || supported.GetValue<bool>());

    /// <summary>
    /// <c>vnt translate --batch</c>, first step: submits every request as one batch and saves it in
    /// cache/batches.json. Null when no lines need a translation.
    /// </summary>
    public async Task<BatchJob?> SubmitBatchAsync(TranslateOptions options, CancellationToken cancellationToken)
    {
        IBatchProvider batches = _setup.Provider as IBatchProvider
            ?? throw new VntException(
                $"{_setup.Provider.DisplayName} has no batch mode.", new VntFix(VntFixAction.Translate, "Run 'vnt translate' without --batch."));
        List<ScriptFile> files = await LoadFilesAsync(_setup.Project, options.Scripts, cancellationToken);
        List<TranslationBatch> planned = Plan(files, _setup.Settings, _setup.Prompt, options);
        if (planned.Count == 0)
        {
            return null;
        }

        List<(string Id, ProviderRequest Request)> requests = planned
            .Select((batch, i) => ($"r{i + 1}", Request(_setup.Prompt.BatchMessage(batch.Script, batch.Label, batch.Context, batch.Lines), batch.Lines.Count)))
            .ToList();
        string id;
        try
        {
            id = await batches.SubmitBatchAsync(_setup.Connection, requests, cancellationToken);
        }
        catch (ProviderException ex)
        {
            throw Failed(_setup.Provider, ex);
        }

        var job = new BatchJob(
            _setup.Provider.Id,
            _setup.Model,
            id,
            _time.GetUtcNow(),
            planned.Select((batch, i) => new BatchJobRequest(
                requests[i].Id, batch.Script, batch.Label, batch.Lines.Select(l => l.Id).ToList(), batch.Context.Select(l => l.Id).ToList())).ToList());
        await BatchJobs.SaveAsync(_setup.Project.Root, job, cancellationToken);
        return job;
    }

    /// <summary>A submitted batch's progress, and its answers once it has ended.</summary>
    public async Task<BatchStatus> GetBatchStatusAsync(BatchJob job, CancellationToken cancellationToken)
    {
        IBatchProvider batches = _setup.Provider as IBatchProvider
            ?? throw new VntException($"{_setup.Provider.DisplayName} has no batch mode.");
        try
        {
            return await batches.GetBatchAsync(_setup.Connection, job.BatchId, cancellationToken);
        }
        catch (ProviderException ex)
        {
            throw Failed(_setup.Provider, ex);
        }
    }

    /// <summary>
    /// <c>vnt translate --batch</c>, second step: checks the answers of an ended batch like any others. Lines with
    /// problems, refusals or no answer go through a normal round of retries. Lines translated in the meantime are
    /// left alone.
    /// </summary>
    public async Task<TranslateResult> CollectBatchAsync(BatchJob job, BatchStatus status, CancellationToken cancellationToken)
    {
        List<ScriptFile> files = await LoadFilesAsync(_setup.Project, null, cancellationToken);
        Dictionary<string, ScriptFile> byScript = files.ToDictionary(f => f.Script, StringComparer.Ordinal);
        var outcome = new RunOutcome(_setup.Model);
        int selected = 0, done = 0;
        foreach (BatchJobRequest request in job.Requests)
        {
            if (!byScript.TryGetValue(request.Script, out ScriptFile? file))
            {
                continue;
            }

            Dictionary<string, TextUnit> units = file.Units.ToDictionary(u => u.Id, StringComparer.Ordinal);
            List<TextUnit> lines = request.Lines
                .Select(id => units.GetValueOrDefault(id))
                .OfType<TextUnit>()
                .Where(u => string.IsNullOrEmpty(u.Translation) || u.Status == TranslationStatus.Machine)
                .ToList();
            if (lines.Count == 0)
            {
                continue;
            }

            // Lines no longer in the request's order would get the wrong numbers: then the answer isn't used.
            ProviderReply? reply = lines.Count == request.Lines.Count && status.Replies?.GetValueOrDefault(request.Id) is { } answer ? answer : null;
            if (reply is not null)
            {
                lock (_tally)
                {
                    _batchUsage = _batchUsage.Add(reply.Usage);
                }
            }

            var batch = new TranslationBatch(
                request.Script, request.Label, lines, request.Context.Select(id => units.GetValueOrDefault(id)).OfType<TextUnit>().ToList());
            var result = new BatchOutcome();
            try
            {
                await TranslateLinesAsync(batch, lines, null, FormatRetries, canShorten: true, result, cancellationToken, reply);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Asking again failed, which stops the collection; the batch stays to be collected again. The lines
                // say why they weren't translated.
                string? noAnswer = reply is null && lines.Count == request.Lines.Count
                    ? status.Errors.GetValueOrDefault(request.Id) ?? "no result"
                    : null;
                result.Stop(lines, noAnswer is null
                    ? $"The request failed: {RequestError(ex)}"
                    : $"The batch request got no answer ({noAnswer.TrimEnd('.')}), and asking again failed: {RequestError(ex)}");
                await file.ApplyAsync(result, _setup, _time, _setup.Prompt.Hash, CancellationToken.None);
                throw;
            }

            await file.ApplyAsync(result, _setup, _time, _setup.Prompt.Hash, cancellationToken);
            outcome.Add(request.Script, result);
            selected += lines.Count;
            _progress?.Report(Progress(++done, job.Requests.Count, batch, result));
        }

        BatchJobs.Delete(_setup.Project.Root);
        return new TranslateResult(
            selected, _requests, _cacheHits, outcome.Translated, outcome.TooLong, outcome.Refused, outcome.Failed,
            outcome.PerScript, _usage.Add(_batchUsage), Cost, false, outcome.FallbackLines);
    }

    /// <summary>Fills the empty translations in translation/names.json.</summary>
    public async Task<NamesResult> TranslateNamesAsync(CancellationToken cancellationToken)
    {
        string path = Path.Combine(_setup.Project.TranslationDirectory, NamesFile.FileName);
        if (!File.Exists(path))
        {
            throw new VntException("There's no names.json yet.", new VntFix(VntFixAction.Export, "Run 'vnt export' first."));
        }

        NamesFile file = await JsonFiles.ReadAsync(path, VntJson.Context.NamesFile, cancellationToken);
        List<NameEntry> empty = file.Names.Where(n => string.IsNullOrWhiteSpace(n.Translation)).ToList();
        var translated = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (NameEntry[] chunk in empty.Chunk(100))
        {
            await TranslateNamesAsync(chunk, null, FormatRetries, translated, cancellationToken);
        }

        if (translated.Count > 0)
        {
            NamesFile updated = file with
            {
                Names = file.Names
                    .Select(n => string.IsNullOrWhiteSpace(n.Translation) && translated.TryGetValue(n.Source, out string? english)
                        ? n with { Translation = english }
                        : n)
                    .ToList(),
            };
            await JsonFiles.WriteAsync(path, updated, VntJson.Context.NamesFile, cancellationToken);
        }

        return new NamesResult(
            empty.Count, translated.Count, empty.Where(n => !translated.ContainsKey(n.Source)).Select(n => n.Source).ToList(), _usage, Cost);
    }

    private async Task TranslateNamesAsync(
        IReadOnlyList<NameEntry> names, IReadOnlyList<string>? notes, int retries, Dictionary<string, string> translated, CancellationToken cancellationToken)
    {
        ProviderReply reply = await SendAsync(_setup.Prompt.NamesMessage(names, notes), names.Count, isRetry: notes is not null, cancellationToken);
        if (reply.Refusal is not null)
        {
            if (names.Count > 1)
            {
                int half = names.Count / 2;
                await TranslateNamesAsync(names.Take(half).ToList(), notes, retries, translated, cancellationToken);
                await TranslateNamesAsync(names.Skip(half).ToList(), notes, retries, translated, cancellationToken);
            }

            return;
        }

        ParsedAnswer answer = AnswerReader.Read(reply.Text);
        var again = new List<(NameEntry Name, string Problem)>();
        for (int i = 0; i < names.Count; i++)
        {
            string? problem = answer.Error;
            string? found = null;
            if (problem is null && !answer.Texts.TryGetValue(i + 1, out found))
            {
                problem = "it was missing from the answer";
            }

            string text = OneLine(found ?? "");
            problem ??= text.Length == 0 ? "it was empty"
                : text.IndexOfAny(['{', '}', '[', ']']) >= 0 ? "names can't contain brackets or braces"
                : null;
            if (problem is null)
            {
                translated[names[i].Source] = text;
            }
            else
            {
                again.Add((names[i], problem));
            }
        }

        if (again.Count > 0 && retries > 0)
        {
            await TranslateNamesAsync(
                again.Select(a => a.Name).ToList(),
                again.Select((a, i) => $"Name {i + 1}: {a.Problem}.").ToList(),
                retries - 1,
                translated,
                cancellationToken);
        }
    }

    private bool OverBudget()
    {
        lock (_tally)
        {
            return _setup.Settings.MaxCost is { } max && Cost is { } cost && cost >= max;
        }
    }

    private async Task TranslateLinesAsync(
        TranslationBatch batch,
        IReadOnlyList<TextUnit> lines,
        IReadOnlyList<string>? notes,
        int retries,
        bool canShorten,
        BatchOutcome outcome,
        CancellationToken cancellationToken,
        ProviderReply? answered = null)
    {
        string message = _setup.Prompt.BatchMessage(batch.Script, batch.Label, batch.Context, lines, notes);
        ProviderReply reply = answered ?? await SendAsync(message, lines.Count, isRetry: notes is not null, cancellationToken);
        string model = reply.ModelUsed ?? _setup.Model;
        ParsedAnswer answer = AnswerReader.Read(reply.Text);

        // An answer made mostly of notes in place of the English ("[Not translated]") is a refusal the model didn't
        // declare, and is split the same way.
        if ((reply.Refusal ?? StandInRefusal(lines, answer)) is { } refusal)
        {
            if (lines.Count == 1)
            {
                outcome.Refuse(lines[0], refusal);
                return;
            }

            // Find the lines that trigger the refusal, so the rest of the scene still gets translated.
            int half = lines.Count / 2;
            await TranslateLinesAsync(batch, lines.Take(half).ToList(), null, retries, canShorten, outcome, cancellationToken);
            await TranslateLinesAsync(batch, lines.Skip(half).ToList(), null, retries, canShorten, outcome, cancellationToken);
            return;
        }

        if (answer.Error is not null && lines.Count > 1 && retries > 0)
        {
            // The whole answer was unreadable: ask again in smaller pieces.
            int half = lines.Count / 2;
            IReadOnlyList<string> retryNotes = [$"Last time {answer.Error}. Answer with the JSON format only."];
            await TranslateLinesAsync(batch, lines.Take(half).ToList(), retryNotes, retries - 1, canShorten, outcome, cancellationToken);
            await TranslateLinesAsync(batch, lines.Skip(half).ToList(), retryNotes, retries - 1, canShorten, outcome, cancellationToken);
            return;
        }

        // Entries whose copied start ("jp") isn't their line's: the model slipped onto another line, usually after
        // splitting a long one in two.
        bool[] slipped = lines
            .Select((line, i) => answer.Anchors.TryGetValue(i + 1, out string? anchor) && !LineAnchor.Matches(line.Source, anchor))
            .ToArray();

        var problems = new List<(TextUnit Line, string Problem)>();
        var tooLong = new List<TextUnit>();
        for (int i = 0; i < lines.Count; i++)
        {
            TextUnit line = lines[i];
            string? problem = answer.Error;
            string? found = null;
            if (problem is null && answer.Duplicates.Contains(i + 1))
            {
                problem = "it appeared more than once in the answer";
            }
            else if (problem is null && !answer.Texts.TryGetValue(i + 1, out found))
            {
                problem = "it was missing from the answer";
            }
            else if (problem is null && slipped[i])
            {
                problem = $"the entry for it translated another line (its \"jp\" was \"{answer.Anchors[i + 1]}\", but the line " +
                    $"starts \"{LineAnchor.Start(line.Source)}\"). Give one entry per line, with all its sentences";
            }
            else if (problem is null && i + 1 < lines.Count && slipped[i + 1])
            {
                // The slip usually starts here: the model split this line, so its entry may hold only part of it.
                problem = "the entries after it were for other lines, so its own entry may hold only part of it. " +
                    "Translate the whole line in one entry";
            }

            string text = OneLine(found ?? "");
            if (problem is null && StandInNote.Find(line.Source, text) is { } note)
            {
                outcome.Refuse(line, StandIn(note));
                continue;
            }

            if (text.Length > 0 && _setup.Prompt.IsQuoted(line))
            {
                // Sent without its 「」: vnt puts the project's quotation marks around the English.
                text = _setup.Prompt.Quotes!.Wrap(text);
            }

            problem ??= Check(batch.Script, line, text);
            if (problem is not null)
            {
                problems.Add((line, problem));
                continue;
            }

            bool fits = _setup.Fits?.Invoke(batch.Script, line, text) ?? true;
            outcome.Translate(line, text, model, fits);
            if (!fits && canShorten)
            {
                tooLong.Add(line);
            }
        }

        if (problems.Count > 0)
        {
            if (retries > 0)
            {
                await TranslateLinesAsync(
                    batch,
                    problems.Select(p => p.Line).ToList(),
                    problems.Select((p, i) => $"Line {i + 1}: {p.Problem}.").ToList(),
                    retries - 1,
                    canShorten,
                    outcome,
                    cancellationToken);
            }
            else
            {
                foreach ((TextUnit line, string problem) in problems)
                {
                    outcome.Fail(line, problem);
                }
            }
        }

        if (tooLong.Count > 0)
        {
            // One retry asking for shorter lines. Answers that come back broken keep the long version.
            string limit = _setup.Prompt.LengthBudget is { } budget ? $", within about {budget} characters" : "";
            var shorter = new BatchOutcome();
            await TranslateLinesAsync(
                batch,
                tooLong,
                tooLong.Select((_, i) => $"Line {i + 1}: too long for the game's message window. Write a shorter version{limit}.").ToList(),
                0,
                canShorten: false,
                shorter,
                cancellationToken);
            outcome.TakeTranslations(shorter);
        }
    }

    /// <summary>Why a translation can't be used, or null when it can.</summary>
    private string? Check(string script, TextUnit line, string text)
    {
        if (text.Length == 0)
        {
            return "it was empty";
        }

        if (!Placeholders.Match(line.Source, text))
        {
            return $"its placeholders don't match the Japanese ({Placeholders.DescribeDifference(line.Source, text)})";
        }

        return _setup.FormatFor(script)?.CheckTranslation(line, text).FirstOrDefault();
    }

    /// <summary>
    /// The refusal an answer amounts to when more than half its lines are notes in place of the English
    /// (<see cref="StandInNote"/>); null otherwise.
    /// </summary>
    private static string? StandInRefusal(IReadOnlyList<TextUnit> lines, ParsedAnswer answer)
    {
        if (answer.Error is not null)
        {
            return null;
        }

        string? first = null;
        int count = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            if (answer.Texts.TryGetValue(i + 1, out string? text) && StandInNote.Find(lines[i].Source, OneLine(text)) is { } note)
            {
                first ??= note;
                count++;
            }
        }

        return first is not null && count * 2 > lines.Count ? StandIn(first) : null;
    }

    /// <summary>How a refusal by note reads, after "The model", like the providers' "refused (policy)".</summary>
    private static string StandIn(string note) => $"answered \"{note}\" in place of a translation";

    /// <summary>A line an earlier run filled with a note in place of the English, which no person has reviewed.</summary>
    internal static bool IsStandIn(TextUnit unit) =>
        unit.EffectiveStatus == TranslationStatus.Machine && StandInNote.Find(unit.Source, unit.Translation) is not null;

    /// <summary>A request's error for its lines' <see cref="TextUnit.Error"/>: the provider's problem, without what to do next.</summary>
    private string RequestError(Exception ex)
    {
        string problem = ex switch
        {
            VntException { InnerException: ProviderException provider } => $"{_setup.Provider.DisplayName}: {provider.Problem}",
            VntException vnt => vnt.Problem,
            _ => ex.Message,
        };
        return problem.TrimEnd().EndsWith('.') ? problem.TrimEnd() : $"{problem.TrimEnd()}.";
    }

    /// <summary>
    /// Sends a request, or takes the answer from the cache. Retries (<paramref name="isRetry"/>) always go to the
    /// model: a second identical retry would otherwise get the same cached, broken answer. Rate limits and
    /// overloads are waited out.
    /// </summary>
    private async Task<ProviderReply> SendAsync(string message, int lineCount, bool isRetry, CancellationToken cancellationToken)
    {
        TranslationSettings settings = _setup.Settings;
        string key = TranslationCache.Key(_setup.Provider.Id, _setup.Model, settings.Options, _setup.Prompt.System, message);
        if (!isRetry && await _cache.GetAsync(key, cancellationToken) is { } cached)
        {
            Interlocked.Increment(ref _cacheHits);
            return cached;
        }

        ProviderRequest request = Request(message, lineCount);

        for (int attempt = 1; ; attempt++)
        {
            ProviderReply reply;
            try
            {
                reply = await _setup.Provider.SendAsync(_setup.Connection, request, cancellationToken);
            }
            catch (ProviderException ex) when (ex.Retryable && attempt < SendAttempts)
            {
                TimeSpan wait = ex.RetryAfter ?? TimeSpan.FromSeconds(Math.Pow(2, attempt));
                _progress?.Report(new ProviderBusy(_setup.Provider.DisplayName, ex.Message, wait));
                await Task.Delay(wait, _time, cancellationToken);
                continue;
            }
            catch (ProviderException ex) when (ex.Fix is null)
            {
                throw new VntException(
                    $"{_setup.Provider.DisplayName}: {ex.Message} Everything translated so far is saved.",
                    new VntFix(VntFixAction.Translate, "Run 'vnt translate' again to continue."),
                    ex);
            }
            catch (ProviderException ex)
            {
                // A rejected key or a retired model: translating again won't help until it's fixed.
                throw Failed(_setup.Provider, ex, " Everything translated so far is saved.");
            }

            lock (_tally)
            {
                _requests++;
                _usage = _usage.Add(reply.Usage);
            }

            await _cache.SaveAsync(key, reply, cancellationToken);
            return reply;
        }
    }

    private RequestDone Progress(int done, int total, TranslationBatch batch, BatchOutcome result)
    {
        decimal? cost;
        lock (_tally)
        {
            cost = Cost;
        }

        return new RequestDone(
            done, total, batch.Script, batch.Label, result.TranslatedCount, result.RefusedCount, result.FailedCount, cost);
    }

    /// <summary>
    /// A provider's error as the user sees it: the provider's name, the problem, then <paramref name="after"/>, with
    /// the provider's fix (another key, another model) when it has one.
    /// </summary>
    private static VntException Failed(ITranslationProvider provider, ProviderException ex, string after = "") =>
        ex.Fix is { } fix
            ? new VntException($"{provider.DisplayName}: {ex.Problem}{after}", fix, ex)
            : new VntException($"{provider.DisplayName}: {ex.Message}{after}", ex);

    /// <summary>Answers are single paragraphs: vnt breaks lines itself.</summary>
    private static string OneLine(string text) => Whitespace().Replace(text.Replace('\r', ' ').Replace('\n', ' '), " ").Trim();

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex Whitespace();

    private static async Task<List<ScriptFile>> LoadFilesAsync(Project project, string? patterns, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> paths = ScriptFiles.Enumerate(project.TranslationDirectory);
        if (paths.Count == 0)
        {
            throw new VntException("No translation files found.", new VntFix(VntFixAction.Export, "Run 'vnt export' first."));
        }

        List<Regex>? filters = patterns?
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => new Regex("^" + Regex.Escape(p.Replace('\\', '/')).Replace(@"\*", ".*").Replace(@"\?", ".") + "$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .ToList();

        var files = new List<ScriptFile>();
        foreach (string path in paths)
        {
            TranslationFile file = await JsonFiles.ReadAsync(path, VntJson.Context.TranslationFile, cancellationToken);
            if (filters is null || filters.Any(f => f.IsMatch(file.Script) || f.IsMatch(Path.GetFileName(file.Script))))
            {
                files.Add(new ScriptFile(path, file));
            }
        }

        return files.Count > 0
            ? files
            : throw new VntException($"No script matches '{patterns}'. 'vnt status' lists the scripts.");
    }

    /// <summary>What happened to each line of one batch, retries included.</summary>
    private sealed class BatchOutcome
    {
        public Dictionary<string, (string Text, string Model, bool Fits)> Translations { get; } = new(StringComparer.Ordinal);

        /// <summary>Lines refused or failed: their status, and why, for their <see cref="TextUnit.Error"/>.</summary>
        public Dictionary<string, (TranslationStatus Status, string Error)> Unfinished { get; } = new(StringComparer.Ordinal);

        /// <summary>Lines the request didn't get to because of an error: why, with their status left as it was.</summary>
        public Dictionary<string, string> Stopped { get; } = new(StringComparer.Ordinal);

        public List<string> RefusedIds { get; } = [];

        public List<string> FailedIds { get; } = [];

        public int TranslatedCount => Translations.Count;

        public int RefusedCount => RefusedIds.Count;

        public int FailedCount => FailedIds.Count;

        public void Translate(TextUnit line, string text, string model, bool fits) => Translations[line.Id] = (text, model, fits);

        /// <param name="reason">What the model did, after "The model": "refused (policy)".</param>
        public void Refuse(TextUnit line, string reason)
        {
            Unfinished[line.Id] = (TranslationStatus.Refused, $"The model {reason}.");
            RefusedIds.Add(line.Id);
        }

        public void Fail(TextUnit line, string problem)
        {
            Unfinished[line.Id] = (TranslationStatus.Failed, $"Failed the checks after retries: {problem.TrimEnd('.')}.");
            FailedIds.Add($"{line.Id} ({problem})");
        }

        /// <summary>The request stopped with an error: the lines it hadn't finished get it.</summary>
        public void Stop(IEnumerable<TextUnit> lines, string error)
        {
            foreach (TextUnit line in lines.Where(l => !Translations.ContainsKey(l.Id) && !Unfinished.ContainsKey(l.Id)))
            {
                Stopped[line.Id] = error;
            }
        }

        /// <summary>Takes the shorter versions from a retry; lines the retry didn't produce keep the first version.</summary>
        public void TakeTranslations(BatchOutcome retry)
        {
            foreach ((string id, (string Text, string Model, bool Fits) value) in retry.Translations)
            {
                Translations[id] = value;
            }
        }
    }

    /// <summary>The totals of a run.</summary>
    private sealed class RunOutcome(string model)
    {
        private readonly object _gate = new();
        private readonly List<string> _refused = [];
        private readonly List<string> _failed = [];
        private readonly Dictionary<string, int> _perScript = new(StringComparer.Ordinal);

        public int Translated { get; private set; }

        public int TooLong { get; private set; }

        public int FallbackLines { get; private set; }

        public IReadOnlyList<string> Refused
        {
            get
            {
                lock (_gate)
                {
                    return _refused.Order(StringComparer.Ordinal).ToList();
                }
            }
        }

        public IReadOnlyList<string> Failed
        {
            get
            {
                lock (_gate)
                {
                    return _failed.Order(StringComparer.Ordinal).ToList();
                }
            }
        }

        public IReadOnlyDictionary<string, int> PerScript
        {
            get
            {
                lock (_gate)
                {
                    return new Dictionary<string, int>(_perScript, StringComparer.Ordinal);
                }
            }
        }

        public void Add(string script, BatchOutcome batch)
        {
            lock (_gate)
            {
                Translated += batch.TranslatedCount;
                TooLong += batch.Translations.Values.Count(t => !t.Fits);
                // Providers may name a dated version of the requested model ("…-2026-01-01"), which isn't a fallback.
                FallbackLines += batch.Translations.Values.Count(t => !t.Model.StartsWith(model, StringComparison.OrdinalIgnoreCase));
                _refused.AddRange(batch.RefusedIds);
                _failed.AddRange(batch.FailedIds);
                _perScript[script] = _perScript.GetValueOrDefault(script) + batch.TranslatedCount;
            }
        }
    }

    /// <summary>One translation file, updated and saved after every batch.</summary>
    private sealed class ScriptFile(string path, TranslationFile file)
    {
        private readonly SemaphoreSlim _lock = new(1, 1);
        private TranslationFile _file = file;

        public string Script => _file.Script;

        /// <summary>The lines as they were when the run started, which batches are planned from.</summary>
        public IReadOnlyList<TextUnit> Units { get; } = file.Units ?? [];

        public async Task ApplyAsync(BatchOutcome outcome, TranslateSetup setup, TimeProvider time, string promptHash, CancellationToken cancellationToken)
        {
            await _lock.WaitAsync(cancellationToken);
            try
            {
                DateTimeOffset now = time.GetUtcNow();
                List<TextUnit> units = _file.Units.Select(unit =>
                {
                    if (outcome.Translations.TryGetValue(unit.Id, out var translation))
                    {
                        return unit with
                        {
                            Translation = translation.Text,
                            Status = TranslationStatus.Machine,
                            Origin = new TranslationOrigin(setup.Provider.Id, translation.Model, now, promptHash),
                            Error = null,
                        };
                    }

                    if (outcome.Unfinished.TryGetValue(unit.Id, out var unfinished))
                    {
                        // Only English goes into a translation, and a translation a person wrote stays.
                        return unit.Status == TranslationStatus.Reviewed && !string.IsNullOrEmpty(unit.Translation)
                            ? unit with { Error = unfinished.Error }
                            : unit with { Translation = "", Status = unfinished.Status, Origin = null, Error = unfinished.Error };
                    }

                    return outcome.Stopped.TryGetValue(unit.Id, out string? error) ? unit with { Error = error } : unit;
                }).ToList();

                _file = _file with { Units = units };
                await JsonFiles.WriteAsync(path, _file, VntJson.Context.TranslationFile, cancellationToken);
            }
            finally
            {
                _lock.Release();
            }
        }
    }
}
