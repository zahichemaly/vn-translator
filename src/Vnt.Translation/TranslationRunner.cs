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
    bool StoppedAtMaxCost);

/// <summary>What <c>vnt translate --names</c> did.</summary>
public sealed record NamesResult(int Selected, int Translated, IReadOnlyList<string> Left, TokenUsage Usage, decimal? Cost);

/// <summary>
/// <c>vnt translate</c>: fills empty lines of the translation files with the AI model, a scene at a time.
/// <list type="bullet">
/// <item>Every answer is checked: each line once, not empty, placeholders matching, the format's own rules, and the
/// length. Lines with problems are asked again with the reason, up to two times, then marked <c>failed</c>; lines
/// too long get one retry asking for a shorter version.</item>
/// <item>A refused request is split in halves to find the lines that trigger it; those are marked
/// <c>refused</c>.</item>
/// <item>Translated lines get status <c>machine</c> and an origin (provider, model, date, prompt hash). Lines a
/// person wrote are never replaced unless asked.</item>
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
    private readonly Action<string> _progress;
    private readonly TimeProvider _time;
    private readonly object _tally = new();
    private TokenUsage _usage = TokenUsage.None;
    private int _requests;
    private int _cacheHits;

    public TranslationRunner(TranslateSetup setup, bool useCache, Action<string>? progress = null, TimeProvider? time = null)
    {
        _setup = setup;
        _cache = new TranslationCache(setup.Project.Root, useCache);
        _progress = progress ?? (_ => { });
        _time = time ?? TimeProvider.System;
    }

    private decimal? Cost => PriceTable.Cost(_setup.Settings.Prices, _usage);

    /// <summary>The requests a run would send, without sending anything (for <c>--show-prompt</c>).</summary>
    public static async Task<IReadOnlyList<TranslationBatch>> PlanAsync(
        Project project, TranslationSettings? settings, PromptBuilder prompt, TranslateOptions options, CancellationToken cancellationToken) =>
        Plan(await LoadFilesAsync(project, options.Scripts, cancellationToken), settings, prompt, options);

    private static List<TranslationBatch> Plan(List<ScriptFile> files, TranslationSettings? settings, PromptBuilder prompt, TranslateOptions options)
    {
        // Empty lines always; lines an earlier run wrote only with --retranslate; lines a person wrote only when
        // reviewed lines are included too.
        bool Selected(TextUnit unit) =>
            string.IsNullOrEmpty(unit.Translation)
            || (options.Retranslate && (unit.Status == TranslationStatus.Machine || options.IncludeReviewed));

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

        var outcome = new RunOutcome();
        int concurrency = Math.Max(1, _setup.Settings.Concurrency ?? (_setup.Provider.IsLocal ? 1 : 4));
        using var slots = new SemaphoreSlim(concurrency);
        var running = new List<Task>();
        Exception? failure = null;
        bool stoppedAtMaxCost = false;
        int finished = 0;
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
                    BatchOutcome result = await TranslateBatchAsync(batch, cancellationToken);
                    await byScript[batch.Script].ApplyAsync(result, _setup, _time, _setup.Prompt.Hash, cancellationToken);
                    outcome.Add(batch.Script, result);
                    int done = Interlocked.Increment(ref finished);
                    _progress(DescribeProgress(done, batches.Count, batch, result));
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
            stoppedAtMaxCost);
    }

    /// <summary>Fills the empty translations in translation/names.json.</summary>
    public async Task<NamesResult> TranslateNamesAsync(CancellationToken cancellationToken)
    {
        string path = Path.Combine(_setup.Project.TranslationDirectory, NamesFile.FileName);
        if (!File.Exists(path))
        {
            throw new VntException("There's no names.json yet. Run 'vnt export' first.");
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

    private async Task<BatchOutcome> TranslateBatchAsync(TranslationBatch batch, CancellationToken cancellationToken)
    {
        var outcome = new BatchOutcome();
        await TranslateLinesAsync(batch, batch.Lines, null, FormatRetries, canShorten: true, outcome, cancellationToken);
        return outcome;
    }

    private async Task TranslateLinesAsync(
        TranslationBatch batch,
        IReadOnlyList<TextUnit> lines,
        IReadOnlyList<string>? notes,
        int retries,
        bool canShorten,
        BatchOutcome outcome,
        CancellationToken cancellationToken)
    {
        string message = _setup.Prompt.BatchMessage(batch.Script, batch.Label, batch.Context, lines, notes);
        ProviderReply reply = await SendAsync(message, lines.Count, isRetry: notes is not null, cancellationToken);
        string model = reply.ModelUsed ?? _setup.Model;

        if (reply.Refusal is not null)
        {
            if (lines.Count == 1)
            {
                outcome.Refuse(lines[0], reply.Refusal);
                return;
            }

            // Find the lines that trigger the refusal, so the rest of the scene still gets translated.
            int half = lines.Count / 2;
            await TranslateLinesAsync(batch, lines.Take(half).ToList(), null, retries, canShorten, outcome, cancellationToken);
            await TranslateLinesAsync(batch, lines.Skip(half).ToList(), null, retries, canShorten, outcome, cancellationToken);
            return;
        }

        ParsedAnswer answer = AnswerReader.Read(reply.Text);
        if (answer.Error is not null && lines.Count > 1 && retries > 0)
        {
            // The whole answer was unreadable: ask again in smaller pieces.
            int half = lines.Count / 2;
            IReadOnlyList<string> retryNotes = [$"Last time {answer.Error}. Answer with the JSON format only."];
            await TranslateLinesAsync(batch, lines.Take(half).ToList(), retryNotes, retries - 1, canShorten, outcome, cancellationToken);
            await TranslateLinesAsync(batch, lines.Skip(half).ToList(), retryNotes, retries - 1, canShorten, outcome, cancellationToken);
            return;
        }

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

            string text = OneLine(found ?? "");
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

        return _setup.FormatFor(script)?.CheckTranslation(text).FirstOrDefault();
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

        int maxOutput = Math.Min(settings.ModelInfo?.MaxOutputTokens ?? 32_000, Math.Max(4_096, lineCount * 400));
        var request = new ProviderRequest(
            _setup.Model,
            _setup.Prompt.System,
            message,
            maxOutput,
            settings.Options,
            string.Equals(settings.StructuredOutput, "json", StringComparison.OrdinalIgnoreCase) ? null : PromptBuilder.OutputSchema());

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
                _progress($"{_setup.Provider.DisplayName} is busy ({ex.Message}); trying again in {wait.TotalSeconds:0} s.");
                await Task.Delay(wait, _time, cancellationToken);
                continue;
            }
            catch (ProviderException ex)
            {
                throw new VntException(
                    $"{_setup.Provider.DisplayName}: {ex.Message} Everything translated so far is saved; run 'vnt translate' again to continue.",
                    ex);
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

    private string DescribeProgress(int done, int total, TranslationBatch batch, BatchOutcome result)
    {
        string where = batch.Label is null ? batch.Script : $"{batch.Script} {batch.Label}";
        string extra = string.Concat(
            result.RefusedCount > 0 ? $", {result.RefusedCount} refused" : "",
            result.FailedCount > 0 ? $", {result.FailedCount} failed" : "");
        decimal? cost;
        lock (_tally)
        {
            cost = Cost;
        }

        string spent = cost is { } c ? $" (${c:0.00} so far)" : "";
        return $"[{done}/{total}] {where}: {result.TranslatedCount} translated{extra}{spent}";
    }

    /// <summary>Answers are single paragraphs: vnt breaks lines itself.</summary>
    private static string OneLine(string text) => Whitespace().Replace(text.Replace('\r', ' ').Replace('\n', ' '), " ").Trim();

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex Whitespace();

    private static async Task<List<ScriptFile>> LoadFilesAsync(Project project, string? patterns, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> paths = ScriptFiles.Enumerate(project.TranslationDirectory);
        if (paths.Count == 0)
        {
            throw new VntException("No translation files found. Run 'vnt export' first.");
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

        public Dictionary<string, TranslationStatus> Unfinished { get; } = new(StringComparer.Ordinal);

        public List<string> RefusedIds { get; } = [];

        public List<string> FailedIds { get; } = [];

        public int TranslatedCount => Translations.Count;

        public int RefusedCount => RefusedIds.Count;

        public int FailedCount => FailedIds.Count;

        public void Translate(TextUnit line, string text, string model, bool fits) => Translations[line.Id] = (text, model, fits);

        public void Refuse(TextUnit line, string reason)
        {
            Unfinished[line.Id] = TranslationStatus.Refused;
            RefusedIds.Add(line.Id);
        }

        public void Fail(TextUnit line, string problem)
        {
            Unfinished[line.Id] = TranslationStatus.Failed;
            FailedIds.Add($"{line.Id} ({problem})");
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
    private sealed class RunOutcome
    {
        private readonly object _gate = new();
        private readonly List<string> _refused = [];
        private readonly List<string> _failed = [];
        private readonly Dictionary<string, int> _perScript = new(StringComparer.Ordinal);

        public int Translated { get; private set; }

        public int TooLong { get; private set; }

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
                        };
                    }

                    return outcome.Unfinished.TryGetValue(unit.Id, out TranslationStatus status)
                        ? unit with { Translation = "", Status = status, Origin = null }
                        : unit;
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
