using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using Vnt.Core;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Text;
using Vnt.Translation;
using Vnt.Workflows.Pipeline;
using Vnt.Workflows.Translation;

namespace Vnt.App.ViewModels;

/// <summary>
/// Translate (<c>vnt translate</c> with every option): the model, what to settle first, what to translate, the
/// options, and Translate, Estimate, Check, Show prompt and Batch. The run itself is the session's
/// <see cref="TranslationRun"/>, so it goes on when the page is left.
/// </summary>
public sealed partial class TranslateViewModel : PageViewModel
{
    private const int AllScope = 0;
    private const int NamesScope = 1;
    private const int ScriptsScope = 2;
    private const int LimitScope = 3;

    private readonly List<AsyncCommand> _actions = new();
    private Project? _project;
    private TranslatePreflight? _preflight;
    private BatchJob? _job;
    private BatchStatus? _ended;
    private List<ScriptChoiceViewModel> _allScripts = new();
    private bool _hasFiles;
    private bool _isWorking;
    private string _progressLine = "";
    private string _modelName = "";
    private string _modelWhere = "";
    private string _modelFacts = "";
    private IReadOnlyList<CheckRowViewModel> _checks = Array.Empty<CheckRowViewModel>();
    private string _namesNote = "";
    private int _scopeIndex;
    private string _allHint = "";
    private string _namesHint = "";
    private double _limit = 20;
    private string _scriptSearch = "";
    private IReadOnlyList<ScriptChoiceViewModel> _scripts = Array.Empty<ScriptChoiceViewModel>();
    private string _scriptsSummary = "";
    private bool? _retranslate = false;
    private bool? _includeReviewed = false;
    private bool? _noCache = false;
    private string _runModel = "";
    private string _batchText = "Submit batch";
    private string _batchNote = "";
    private string _sendsTo = "";
    private PageMessage? _actionMessage;

    public TranslateViewModel(AppSession session)
        : base(session)
    {
        Run = session.Translation;
        Translate = Action(TranslateAsync, () => _preflight is { Ready: true } && ScopeReady);
        Estimate = Action(EstimateAsync, () => _preflight is { NeedsModel: false } && ScopeIndex != NamesScope && ScopeReady);
        Check = Action(CheckAsync, () => _preflight is { Ready: true });
        ShowPrompt = Action(ShowPromptAsync, () => ScopeReady);
        Batch = Action(BatchAsync, () => CanBatch && ScopeIndex != NamesScope && ScopeReady);
        ChangeModel = new RelayCommand(() => App.Shell.Navigate(AppPage.ProjectSettings));
        PickNames = new RelayCommand(() => ScopeIndex = NamesScope);
        ChooseShown = new RelayCommand(() => ChooseScripts(Scripts, true));
        ClearChosen = new RelayCommand(() => ChooseScripts(_allScripts, false));
        OpenTranslationFolder = new RelayCommand(
            () => Ui.OpenFolder(_project!.TranslationDirectory),
            () => _project is not null && Directory.Exists(_project.TranslationDirectory));
    }

    /// <summary>Shows a long text, such as the instructions and the first request; the page opens a dialog.</summary>
    public Func<string, string, Task>? ShowText { get; set; }

    /// <summary>The translation running or last run.</summary>
    public TranslationRun Run { get; }

    /// <summary>"0 of 50,850 lines translated · speaker names 14 of 63".</summary>
    public string ProgressLine
    {
        get => _progressLine;
        private set => Set(ref _progressLine, value);
    }

    /// <summary>An estimate, a check, the prompt or a batch is being worked on.</summary>
    public bool IsWorking
    {
        get => _isWorking;
        private set
        {
            if (Set(ref _isWorking, value))
            {
                RefreshActions();
            }
        }
    }

    public string ModelName
    {
        get => _modelName;
        private set => Set(ref _modelName, value);
    }

    /// <summary>"Local server at http://localhost:1234/v1", "Anthropic".</summary>
    public string ModelWhere
    {
        get => _modelWhere;
        private set => Set(ref _modelWhere, value);
    }

    /// <summary>"32,768-token context · 4 requests at a time · Free".</summary>
    public string ModelFacts
    {
        get => _modelFacts;
        private set => Set(ref _modelFacts, value);
    }

    public bool HasModel => _preflight is { NeedsModel: false };

    /// <summary>No model is chosen: choosing one is the thing to do first.</summary>
    public bool IsModelMissing => _preflight is { NeedsModel: true };

    public string ChangeModelText => HasModel ? "Change model" : "Choose the model";

    /// <summary>What to settle before a run: the model, the key, the game context and word wrap.</summary>
    public IReadOnlyList<CheckRowViewModel> Checks
    {
        get => _checks;
        private set => Set(ref _checks, value);
    }

    /// <summary>"49 speaker names aren't translated…"; empty when they all are.</summary>
    public string NamesNote
    {
        get => _namesNote;
        private set => Set(ref _namesNote, value);
    }

    /// <summary>0: everything left; 1: speaker names; 2: chosen scripts; 3: at most a number of lines.</summary>
    public int ScopeIndex
    {
        get => _scopeIndex;
        set
        {
            if (Set(ref _scopeIndex, value))
            {
                OnPropertyChanged(nameof(IsScriptsScope));
                OnPropertyChanged(nameof(IsLimitScope));
                RefreshActions();
            }
        }
    }

    public bool IsScriptsScope => ScopeIndex == ScriptsScope;

    public bool IsLimitScope => ScopeIndex == LimitScope;

    /// <summary>"50,850 lines left".</summary>
    public string AllHint
    {
        get => _allHint;
        private set => Set(ref _allHint, value);
    }

    /// <summary>"49 without a translation".</summary>
    public string NamesHint
    {
        get => _namesHint;
        private set => Set(ref _namesHint, value);
    }

    /// <summary>The most lines a short run translates; NaN while the box is empty.</summary>
    public double Limit
    {
        get => _limit;
        set
        {
            if (Set(ref _limit, value))
            {
                RefreshActions();
            }
        }
    }

    public string ScriptSearch
    {
        get => _scriptSearch;
        set
        {
            if (Set(ref _scriptSearch, value))
            {
                FilterScripts();
            }
        }
    }

    /// <summary>The scripts the search shows.</summary>
    public IReadOnlyList<ScriptChoiceViewModel> Scripts
    {
        get => _scripts;
        private set => Set(ref _scripts, value);
    }

    /// <summary>"2 chosen · 2,373 lines left".</summary>
    public string ScriptsSummary
    {
        get => _scriptsSummary;
        private set => Set(ref _scriptsSummary, value);
    }

    /// <summary>Redo lines an earlier run translated (<c>--retranslate</c>).</summary>
    public bool? Retranslate
    {
        get => _retranslate;
        set
        {
            if (Set(ref _retranslate, value))
            {
                OnPropertyChanged(nameof(CanIncludeReviewed));
                if (value != true)
                {
                    IncludeReviewed = false;
                }
            }
        }
    }

    /// <summary>Reviewed lines are replaced only when lines are translated again.</summary>
    public bool CanIncludeReviewed => Retranslate == true;

    /// <summary>Also replace lines a person reviewed (<c>--include-reviewed</c>, only with <c>--retranslate</c>).</summary>
    public bool? IncludeReviewed
    {
        get => _includeReviewed;
        set => Set(ref _includeReviewed, value);
    }

    /// <summary>Ask again instead of reusing saved answers (<c>--no-cache</c>).</summary>
    public bool? NoCache
    {
        get => _noCache;
        set => Set(ref _noCache, value);
    }

    /// <summary>Another model of the same provider for this run (<c>--model</c>); empty for the project's.</summary>
    public string RunModel
    {
        get => _runModel;
        set => Set(ref _runModel, value);
    }

    public string RunModelPlaceholder => _preflight?.Settings?.Model is { } model ? $"{model} (the project's model)" : "The project's model";

    /// <summary>"Submit batch", "Check batch", "Collect results".</summary>
    public string BatchText
    {
        get => _batchText;
        private set => Set(ref _batchText, value);
    }

    /// <summary>Why there's no batch, or the one waiting.</summary>
    public string BatchNote
    {
        get => _batchNote;
        private set => Set(ref _batchNote, value);
    }

    /// <summary>"Translating sends the lines to Anthropic." or "…nothing leaves this PC."</summary>
    public string SendsTo
    {
        get => _sendsTo;
        private set => Set(ref _sendsTo, value);
    }

    /// <summary>What an estimate, a check or a batch found; a run's end is <see cref="TranslationRun.Result"/>.</summary>
    public PageMessage? ActionMessage
    {
        get => _actionMessage;
        private set => Set(ref _actionMessage, value);
    }

    public AsyncCommand Translate { get; }

    public AsyncCommand Estimate { get; }

    public AsyncCommand Check { get; }

    public AsyncCommand ShowPrompt { get; }

    public AsyncCommand Batch { get; }

    public RelayCommand ChangeModel { get; }

    public RelayCommand PickNames { get; }

    /// <summary>Chooses every script the search shows.</summary>
    public RelayCommand ChooseShown { get; }

    public RelayCommand ClearChosen { get; }

    public RelayCommand OpenTranslationFolder { get; }

    private bool CanBatch => _preflight is { Ready: true, Provider: { IsLocal: false } and IBatchProvider };

    /// <summary>The chosen scripts, or the limit, are usable.</summary>
    private bool ScopeReady => ScopeIndex switch
    {
        ScriptsScope => _allScripts.Any(s => s.IsChosen == true),
        LimitScope => !double.IsNaN(Limit) && Limit >= 1,
        _ => true,
    };

    /// <summary>Reads the counts, the model and key, and the waiting batch; follows the run while the page shows.</summary>
    public async Task LoadAsync()
    {
        Run.PropertyChanged -= OnRunChanged;
        Run.PropertyChanged += OnRunChanged;
        Run.Finished -= OnRunFinished;
        Run.Finished += OnRunFinished;
        await ReadAsync();
    }

    /// <summary>The page was left: the run goes on without it.</summary>
    public void Detach()
    {
        Run.PropertyChanged -= OnRunChanged;
        Run.Finished -= OnRunFinished;
    }

    public override string Describe() => _project is null ? "no project"
        : $"{ProgressLine}; {(HasModel ? $"model {_preflight!.Settings!.Model}" : "no model")}; {(_preflight?.Ready == true ? "ready" : "not ready")}";

    private AsyncCommand Action(Func<Task> action, Func<bool> canExecute)
    {
        var command = new AsyncCommand(action, () => !IsWorking && Run.IsIdle && _project is not null && _hasFiles && canExecute());
        _actions.Add(command);
        return command;
    }

    private void RefreshActions() => _actions.ForEach(a => a.Refresh());

    private async Task ReadAsync()
    {
        try
        {
            _project = await Session.ReloadProjectAsync();
            Project project = _project;
            OpenTranslationFolder.Refresh();
            Task<StatusResult> status = AppSession.ReadAsync(ct => PipelineWorkflow.StatusAsync(project, ct));
            Task<TranslatePreflight> preflight = AppSession.ReadAsync(ct => TranslateWorkflow.PreflightAsync(Services, project, ct));
            await Task.WhenAll(status, preflight);
            _preflight = preflight.Result;
            _job = BatchWorkflow.Waiting(project);
            ShowStatus(status.Result);
            ShowModel(project, _preflight);
            ShowBatch();
            _hasFiles = status.Result.FromTranslationFiles;
            if (!_hasFiles)
            {
                TranslateWorkflow.RequireTranslationFiles(project);
            }
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }

        OnPropertyChanged(nameof(HasModel));
        OnPropertyChanged(nameof(IsModelMissing));
        OnPropertyChanged(nameof(ChangeModelText));
        OnPropertyChanged(nameof(RunModelPlaceholder));
        RefreshActions();
    }

    private void ShowStatus(StatusResult status)
    {
        int left = status.Lines - status.Translated;
        int namesLeft = status.NameCount - status.NamesTranslated;
        ProgressLine = $"{status.Translated:N0} of {PipelineText.Count(status.Lines, "line")} translated" +
            (status.NameCount > 0 ? $" · speaker names {status.NamesTranslated:N0} of {status.NameCount:N0}" : "");
        AllHint = left == 0 ? "Every line has a translation" : $"{PipelineText.Count(left, "line")} left";
        NamesHint = status.NameCount == 0 ? "This game has no speaker names"
            : namesLeft == 0 ? "Every name has a translation"
            : $"{namesLeft:N0} without a translation";

        // The script list keeps what was chosen when it's read again.
        HashSet<string> chosen = _allScripts.Where(s => s.IsChosen == true).Select(s => s.Script).ToHashSet(StringComparer.Ordinal);
        _allScripts = status.Scripts
            .Select(s => new ScriptChoiceViewModel(s.Script, s.Lines, s.Lines - s.Translated, chosen.Contains(s.Script), OnScriptChosen))
            .ToList();
        FilterScripts();
        OnScriptChosen();
    }

    private void ShowModel(Project project, TranslatePreflight preflight)
    {
        var checks = new List<CheckRowViewModel>();
        if (preflight.Settings is not { } settings || preflight.Provider is not { } provider)
        {
            ModelName = "No model chosen yet";
            ModelWhere = "Choose the AI model in Project settings: Anthropic, OpenAI, or a local server.";
            ModelFacts = "";
            SendsTo = "";
            checks.Add(CheckRowViewModel.Problem("No model chosen yet", "Choose the model", Show(AppPage.ProjectSettings)));
        }
        else
        {
            ModelName = settings.ModelInfo?.DisplayName is { } display && display != settings.Model ? $"{display} ({settings.Model})" : settings.Model!;
            ModelWhere = provider.IsLocal ? $"Local server at {settings.BaseUrl}" : ModelWorkflow.ShortName(provider);
            var facts = new List<string>();
            if (settings.ModelInfo?.ContextTokens is { } tokens)
            {
                facts.Add($"{tokens.ToString("N0", CultureInfo.CurrentCulture)}-token context");
            }

            int concurrency = settings.Concurrency ?? (provider.IsLocal ? 1 : 4);
            facts.Add(concurrency == 1 ? "1 request at a time" : $"{concurrency} requests at a time");
            facts.Add(provider.IsLocal ? "Free" : Capitalized(PriceTable.Describe(settings.Prices)));
            ModelFacts = string.Join(" · ", facts);
            SendsTo = provider.IsLocal
                ? $"Translating uses the local server at {settings.BaseUrl}; nothing leaves this PC."
                : $"Translating sends the lines, with the game context and the speaker names, to {ModelWorkflow.ShortName(provider)}.";
            checks.Add(CheckRowViewModel.Done("Model chosen"));
            checks.Add(preflight switch
            {
                { NeedsKey: true } => CheckRowViewModel.Problem($"No {ModelWorkflow.ShortName(provider)} API key yet", "Add the API key", Show(AppPage.Settings)),
                { Key: { Source: ApiKeySource.Environment } key } => CheckRowViewModel.Done($"{ModelWorkflow.ShortName(provider)} API key from {key.Variable}"),
                { Key: not null } => CheckRowViewModel.Done($"{ModelWorkflow.ShortName(provider)} API key saved"),
                _ => CheckRowViewModel.Done("No API key needed for a local server"),
            });
        }

        TranslateAdvice advice = preflight.Advice;
        checks.Add(advice.NoContext
            ? CheckRowViewModel.Warning("No game context yet: names, genders and relationships come out better with it", "Game context", Show(AppPage.GameContext))
            : CheckRowViewModel.Done(project.Config.VndbId is not null ? "Game context from VNDB" : "Game context written by hand"));
        checks.Add(project.Config.Wrap switch
        {
            null => CheckRowViewModel.Warning("Word wrap isn't set up: the model gets no length limit", "Project settings", Show(AppPage.ProjectSettings)),
            { Mode: WrapMode.Off } => CheckRowViewModel.Done("Word wrap is off: the game breaks lines itself"),
            _ when advice.WrapUnchecked => CheckRowViewModel.Warning(
                "Word wrap not checked in the game yet: the model's length limit depends on it", "Check it", Show(AppPage.Build)),
            _ => CheckRowViewModel.Done("Word wrap checked in the game"),
        });
        Checks = checks;
        NamesNote = advice.UntranslatedNames > 0
            ? $"{PipelineText.Count(advice.UntranslatedNames, "speaker name")} {(advice.UntranslatedNames == 1 ? "isn't" : "aren't")} translated. Lines use them, so translate the names first."
            : "";
    }

    private void ShowBatch()
    {
        if (_preflight?.Provider is { IsLocal: true })
        {
            BatchText = "Batch";
            BatchNote = "Batch jobs need Anthropic or OpenAI.";
            return;
        }

        if (_job is not { } job)
        {
            _ended = null;
            BatchText = "Submit batch";
            BatchNote = CanBatch || _preflight?.Provider is IBatchProvider
                ? "A batch costs about half, and is done within 24 hours, usually within one."
                : _preflight?.Provider is { } provider ? $"{ModelWorkflow.ShortName(provider)} has no batch mode." : "";
            return;
        }

        BatchText = _ended is null ? "Check batch" : "Collect results";
        BatchNote = _ended is null
            ? $"{TranslationText.Batch(job)} is waiting: {PipelineText.Count(job.Lines, "line")}."
            : $"{TranslationText.Batch(job)} has finished: collect the results.";
    }

    private void OnScriptChosen()
    {
        List<ScriptChoiceViewModel> chosen = _allScripts.Where(s => s.IsChosen == true).ToList();
        ScriptsSummary = chosen.Count == 0
            ? "None chosen yet"
            : $"{chosen.Count:N0} chosen · {PipelineText.Count(chosen.Sum(s => s.Left), "line")} left";
        RefreshActions();
    }

    private void ChooseScripts(IEnumerable<ScriptChoiceViewModel> scripts, bool chosen)
    {
        foreach (ScriptChoiceViewModel script in scripts)
        {
            script.SetChosen(chosen);
        }

        OnScriptChosen();
    }

    private void FilterScripts()
    {
        string search = ScriptSearch.Trim();
        Scripts = search.Length == 0
            ? _allScripts
            : _allScripts.Where(s => s.Script.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>The options of a run, as the command line's are given.</summary>
    private TranslateOptions Options() => new(
        ScopeIndex == LimitScope ? (int)Math.Round(Limit) : null,
        ScopeIndex == ScriptsScope ? string.Join(",", _allScripts.Where(s => s.IsChosen == true).Select(s => s.Script)) : null,
        Retranslate == true,
        Retranslate == true && IncludeReviewed == true,
        UseCache: NoCache != true);

    private string? ChosenModel() => RunModel.Trim() is { Length: > 0 } model ? model : null;

    private async Task TranslateAsync()
    {
        Project project = _project!;
        TranslateOptions options = Options();
        bool names = ScopeIndex == NamesScope;
        string? model = ChosenModel();
        ActionMessage = null;
        Message = null;
        TranslateStart start;
        int lines;
        IsWorking = true;
        try
        {
            (start, lines) = await Session.RunAsync(async ct =>
            {
                TranslateStart prepared = await TranslateWorkflow.StartAsync(Services, project, model, requireKey: true, ct);
                int count = names ? 0 : await TranslateWorkflow.CountLinesAsync(project, prepared.Prepared, options, ct);
                return (prepared, count);
            });
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            ActionMessage = PageMessage.Error(ex);
            return;
        }
        finally
        {
            IsWorking = false;
        }

        ActionMessage = Notes(start);
        if (!names && lines == 0)
        {
            ActionMessage = PageMessage.Info(TranslationText.NothingToTranslate);
            return;
        }

        TranslateSetup setup = start.Setup;
        try
        {
            if (names)
            {
                await Run.RunAsync(
                    project,
                    "Translating speaker names",
                    0,
                    setup.Provider.IsLocal,
                    (progress, ct) => TranslateWorkflow.CreateRunner(setup, options, progress).TranslateNamesAsync(ct),
                    TranslationText.NamesSummary);
            }
            else
            {
                await Run.RunAsync(
                    project,
                    "Translating…",
                    lines,
                    setup.Provider.IsLocal,
                    (progress, ct) => TranslateWorkflow.CreateRunner(setup, options, progress).RunAsync(options, ct),
                    result => TranslationText.Summary(result, setup.Settings));
            }
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            ActionMessage = PageMessage.Error(ex);
        }
    }

    /// <summary>What's worth knowing before the result: prompt.md created, line lengths that can't be checked.</summary>
    private static PageMessage? Notes(TranslateStart start)
    {
        var notes = new List<string>();
        if (start.CreatedPrompt)
        {
            notes.Add($"Created {GoldenPrompt.FileName} from the template. Edit it to set the tone, honorifics and how each character speaks.");
        }

        if (start.Prepared.LengthProblem is { } problem)
        {
            notes.Add($"Line lengths can't be checked: {problem}");
        }

        return notes.Count == 0 ? null : PageMessage.Warning(PipelineText.Lines(notes));
    }

    private async Task EstimateAsync()
    {
        Project project = _project!;
        TranslateOptions options = Options();
        string? model = ChosenModel();
        await WorkAsync(async () =>
        {
            (CostEstimate estimate, TranslateSetup setup) = await Session.RunAsync(async ct =>
            {
                TranslateStart start = await TranslateWorkflow.StartAsync(Services, project, model, requireKey: false, ct);
                return (await TranslateWorkflow.EstimateAsync(start.Setup, options, ct), start.Setup);
            });
            return TranslationText.Estimate(estimate, setup);
        });
    }

    private async Task CheckAsync()
    {
        Project project = _project!;
        string? model = ChosenModel();
        await WorkAsync(async () =>
        {
            (CheckResult result, TranslateSetup setup) = await Session.RunAsync(async ct =>
            {
                TranslateStart start = await TranslateWorkflow.StartAsync(Services, project, model, requireKey: true, ct);
                return (await TranslateWorkflow.CheckAsync(start.Setup, ct), start.Setup);
            });
            return TranslationText.Check(result, setup);
        });
    }

    private async Task ShowPromptAsync()
    {
        Project project = _project!;
        TranslateOptions options = Options();
        bool names = ScopeIndex == NamesScope;
        await WorkAsync(async () =>
        {
            PromptPreview preview = await Session.RunAsync(async ct =>
            {
                await TranslateWorkflow.EnsurePromptAsync(Services, project, ct);
                PreparedPrompt prepared = await TranslateWorkflow.PreparePromptAsync(Services, project, ct);
                return await TranslateWorkflow.PreviewAsync(project, prepared, options, names, ct);
            });
            string first = names
                ? preview.FirstRequest ?? "Every speaker name already has a translation."
                : preview.FirstRequest ?? "No lines need a translation.";
            string heading = names || preview.Requests is null ? "First request" : $"First request (of {preview.Requests:N0})";
            if (ShowText is not null)
            {
                await ShowText(
                    "Instructions and first request",
                    $"Instructions (the same for every request)\n\n{preview.System}\n\n{heading}\n\n{first}");
            }

            return PageMessage.Info("Nothing was sent: that's what the model would get first.");
        });
    }

    /// <summary>Submits a batch, checks the one waiting, or collects it once it has finished.</summary>
    private async Task BatchAsync()
    {
        Project project = _project!;
        TranslateOptions options = Options();
        string? model = ChosenModel();
        if (_job is { } job && _ended is { } status)
        {
            await CollectAsync(project, job, status, options, model);
            return;
        }

        await WorkAsync(async () =>
        {
            (BatchJob? waiting, BatchStatus? state, BatchJob? submitted) = await Session.RunAsync(async ct =>
            {
                TranslateStart start = await TranslateWorkflow.StartAsync(Services, project, model ?? _job?.Model, requireKey: true, ct);
                BatchWorkflow.RequireBatchMode(start.Setup);
                TranslationRunner runner = TranslateWorkflow.CreateRunner(start.Setup, options, null);
                if (BatchWorkflow.FindWaiting(start.Setup) is { } found)
                {
                    return (found, await runner.GetBatchStatusAsync(found, ct), (BatchJob?)null);
                }

                return ((BatchJob?)null, (BatchStatus?)null, await runner.SubmitBatchAsync(options, ct));
            });

            if (waiting is null)
            {
                _job = submitted;
                ShowBatch();
                return submitted is null ? PageMessage.Info(TranslationText.NothingToTranslate) : TranslationText.Submitted(submitted);
            }

            _job = waiting;
            _ended = state!.Ended ? state : null;
            ShowBatch();
            return state.Ended
                ? PageMessage.Success($"{TranslationText.Batch(waiting)} has finished. Collect the results to save them into the translation files.")
                : PageMessage.Info($"{TranslationText.Batch(waiting)}: {state.Done:N0} of {state.Total:N0} requests done. Check again later.");
        });
    }

    /// <summary>Saves a finished batch's answers, asking again for the requests that got none.</summary>
    private async Task CollectAsync(Project project, BatchJob job, BatchStatus status, TranslateOptions options, string? model)
    {
        ActionMessage = status.Errors.Count > 0
            ? PageMessage.Info($"{PipelineText.Count(status.Errors.Count, "request")} of the batch got no answer; their lines are asked again now.")
            : null;
        TranslateStart start;
        try
        {
            start = await Session.RunAsync(ct => TranslateWorkflow.StartAsync(Services, project, model ?? job.Model, requireKey: true, ct));
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            ActionMessage = PageMessage.Error(ex);
            return;
        }

        TranslateSetup setup = start.Setup;
        try
        {
            await Run.RunAsync(
                project,
                "Collecting the batch",
                job.Lines,
                setup.Provider.IsLocal,
                (progress, ct) => TranslateWorkflow.CreateRunner(setup, options, progress).CollectBatchAsync(job, status, ct),
                result => TranslationText.Summary(result, setup.Settings));
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            ActionMessage = PageMessage.Error(ex);
        }
    }

    /// <summary>Runs an estimate, a check, the prompt or a batch step, and shows what it found.</summary>
    private async Task WorkAsync(Func<Task<PageMessage>> work)
    {
        ActionMessage = null;
        IsWorking = true;
        try
        {
            ActionMessage = await work();
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            ActionMessage = PageMessage.Error(ex);
        }
        finally
        {
            IsWorking = false;
        }
    }

    private void OnRunChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TranslationRun.IsRunning))
        {
            RefreshActions();
        }
    }

    /// <summary>A run ended: the counts, the names and the batch change.</summary>
    private async void OnRunFinished(object? sender, EventArgs e)
    {
        _job = _project is { } project ? BatchWorkflow.Waiting(project) : null;
        _ended = null;
        await ReadAsync();
    }

    private static RelayCommand Show(AppPage page) => new(() => App.Shell.Navigate(page));

    private static string Capitalized(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}

/// <summary>Whether a thing to settle before translating is done, worth fixing, or must be fixed.</summary>
public enum CheckState
{
    Done,
    Warning,
    Problem,
}

/// <summary>A line of "Before you start", with the button that fixes it.</summary>
public sealed partial class CheckRowViewModel
{
    private CheckRowViewModel(CheckState state, string text, string buttonText, ICommand? command)
    {
        State = state;
        Text = text;
        ButtonText = buttonText;
        Command = command;
    }

    public CheckState State { get; }

    public string Text { get; }

    public string ButtonText { get; }

    public ICommand? Command { get; }

    public bool IsDone => State == CheckState.Done;

    public bool IsWarning => State == CheckState.Warning;

    public bool IsProblem => State == CheckState.Problem;

    public bool HasButton => Command is not null;

    public string AccessibleName => State switch
    {
        CheckState.Done => $"Done: {Text}",
        CheckState.Warning => $"Worth fixing: {Text}",
        _ => $"Must be fixed: {Text}",
    };

    public static CheckRowViewModel Done(string text) => new(CheckState.Done, text, "", null);

    public static CheckRowViewModel Warning(string text, string buttonText, ICommand command) => new(CheckState.Warning, text, buttonText, command);

    public static CheckRowViewModel Problem(string text, string buttonText, ICommand command) => new(CheckState.Problem, text, buttonText, command);
}

/// <summary>A script in the list of chosen scripts: its name, how many lines are left, and whether it's chosen.</summary>
public sealed partial class ScriptChoiceViewModel : ObservableObject
{
    private readonly Action _chosenChanged;
    private bool? _isChosen;

    public ScriptChoiceViewModel(string script, int lines, int left, bool chosen, Action chosenChanged)
    {
        Script = script;
        Left = left;
        LinesText = left == lines ? $"{lines:N0} lines" : left == 0 ? "All translated" : $"{left:N0} of {lines:N0} left";
        _isChosen = chosen;
        _chosenChanged = chosenChanged;
    }

    public string Script { get; }

    public int Left { get; }

    /// <summary>"986 lines", "120 of 986 left", "All translated".</summary>
    public string LinesText { get; }

    public bool? IsChosen
    {
        get => _isChosen;
        set
        {
            if (Set(ref _isChosen, value))
            {
                _chosenChanged();
            }
        }
    }

    /// <summary>Chooses it or not, for "Choose all shown" and "Clear", which count the choice once at the end.</summary>
    internal void SetChosen(bool chosen)
    {
        _isChosen = chosen;
        OnPropertyChanged(nameof(IsChosen));
    }
}
