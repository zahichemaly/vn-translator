using System.ComponentModel;
using System.Diagnostics;
using Vnt.Core.Projects;
using Vnt.Translation;

namespace Vnt.App.ViewModels;

/// <summary>
/// The AI translation that runs, or ran last, for the open project. The session holds it, so the run goes on when the
/// Translate page is left, and the page shows it again when it's back. Cancel stops it cleanly: each request's lines
/// are saved as it's answered, so translating again carries on where it stopped.
/// </summary>
public sealed partial class TranslationRun : ObservableObject
{
    private const int LogLines = 300;

    private readonly AppSession _session;
    private readonly List<string> _log = new();
    private CancellationTokenSource? _cancel;
    private string? _projectRoot;
    private bool _isRunning;
    private bool _isCancelling;
    private string _title = "";
    private double _percent;
    private bool _isIndeterminate;
    private string _lines = "";
    private string _requests = "";
    private string _cost = "";
    private string _timeLeft = "";
    private string _logText = "";
    private PageMessage? _result;
    private int _totalLines;
    private int _linesDone;
    private bool _free;
    private Stopwatch _clock = new();

    internal TranslationRun(AppSession session)
    {
        _session = session;
        Cancel = new RelayCommand(CancelRun, () => IsRunning && !IsCancelling);
        session.PropertyChanged += OnSessionChanged;
    }

    /// <summary>A run ended, whether it finished, was cancelled or failed; the Translate page reads the counts again.</summary>
    public event EventHandler? Finished;

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (Set(ref _isRunning, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                Cancel.Refresh();
            }
        }
    }

    public bool IsIdle => !IsRunning;

    public bool IsCancelling
    {
        get => _isCancelling;
        private set
        {
            if (Set(ref _isCancelling, value))
            {
                Cancel.Refresh();
            }
        }
    }

    /// <summary>"Translating 1_02.ks.scn", "Translating speaker names".</summary>
    public string Title
    {
        get => _title;
        private set => Set(ref _title, value);
    }

    /// <summary>How far the run is, from 0 to 100.</summary>
    public double Percent
    {
        get => _percent;
        private set => Set(ref _percent, value);
    }

    /// <summary>The run can't tell how far it is, as for speaker names.</summary>
    public bool IsIndeterminate
    {
        get => _isIndeterminate;
        private set => Set(ref _isIndeterminate, value);
    }

    /// <summary>"1,139 of 50,850".</summary>
    public string Lines
    {
        get => _lines;
        private set => Set(ref _lines, value);
    }

    /// <summary>"24 of 998".</summary>
    public string Requests
    {
        get => _requests;
        private set => Set(ref _requests, value);
    }

    /// <summary>"$0.12", "Free" on a local server.</summary>
    public string Cost
    {
        get => _cost;
        private set => Set(ref _cost, value);
    }

    /// <summary>"about 6 h 50 min".</summary>
    public string TimeLeft
    {
        get => _timeLeft;
        private set => Set(ref _timeLeft, value);
    }

    /// <summary>What each request did, as the command line prints it; the last few hundred lines.</summary>
    public string Log
    {
        get => _logText;
        private set => Set(ref _logText, value);
    }

    /// <summary>What the last run did, until another starts or another project opens.</summary>
    public PageMessage? Result
    {
        get => _result;
        private set => Set(ref _result, value);
    }

    public RelayCommand Cancel { get; }

    /// <summary>
    /// Runs a translation through the session's gate, with the progress shown on the page and in the title bar. Its
    /// end, cancelled or failed included, becomes <see cref="Result"/>. Throws only when another change is running.
    /// </summary>
    /// <param name="title">"Translating speaker names", until the first request reports where it is.</param>
    /// <param name="lines">The lines the run will translate; 0 when it can't tell, as for speaker names.</param>
    /// <param name="free">The model runs on a local server, so the cost shows as free.</param>
    /// <param name="work">The run itself, reporting each answered request.</param>
    /// <param name="describe">What the run did, for <see cref="Result"/>.</param>
    public async Task RunAsync<T>(
        Project project,
        string title,
        int lines,
        bool free,
        Func<IProgress<TranslationProgress>, CancellationToken, Task<T>> work,
        Func<T, PageMessage> describe)
    {
        _session.RequireIdle();
        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        _projectRoot = project.Root;
        _totalLines = lines;
        _linesDone = 0;
        _free = free;
        _clock = Stopwatch.StartNew();
        _log.Clear();
        Log = "";
        Result = null;
        Title = title;
        Percent = 0;
        IsIndeterminate = lines == 0;
        Lines = lines == 0 ? "" : $"0 of {lines:N0}";
        Requests = "";
        Cost = free ? "Free" : "Nothing yet";
        TimeLeft = lines == 0 ? "" : "Worked out after the first answer";
        IsCancelling = false;
        IsRunning = true;
        _session.BusyText = "Translating…";

        var progress = new Progress<TranslationProgress>(Show);
        try
        {
            T outcome = await _session.RunAsync(ct => work(progress, ct), cancel.Token);
            Result = describe(outcome);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Result = PageMessage.Info(
                $"Cancelled after {PipelineText.Count(_linesDone, "line")}. The lines translated so far are saved; translate again to carry on where it stopped.");
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Result = PageMessage.Error(ex);
        }
        finally
        {
            _cancel = null;
            IsRunning = false;
            IsCancelling = false;
            Finished?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Asks the run to stop: the requests in flight are dropped, and what was answered is kept.</summary>
    internal void CancelRun()
    {
        if (_cancel is { } cancel && !cancel.IsCancellationRequested)
        {
            IsCancelling = true;
            Title = "Cancelling…";
            cancel.Cancel();
        }
    }

    private void Show(TranslationProgress report)
    {
        if (!IsRunning)
        {
            return; // A report posted just before the run ended.
        }

        if (report is RequestDone done)
        {
            _linesDone += done.Translated + done.Refused + done.Failed;
            if (!IsCancelling)
            {
                Title = $"Translating {done.Script}";
            }

            Lines = _totalLines > 0 ? $"{_linesDone:N0} of {_totalLines:N0}" : $"{_linesDone:N0}";
            Requests = $"{done.Done:N0} of {done.Total:N0}";
            Percent = done.Total == 0 ? 0 : 100.0 * done.Done / done.Total;
            Cost = _free ? "Free" : done.CostSoFar switch
            {
                null => "Unknown, the model has no price",
                < 0.01m => "Under $0.01",
                { } cost => $"${cost:0.00}",
            };
            TimeLeft = done.Done >= done.Total ? "Finishing" : Duration(_clock.Elapsed * (done.Total - done.Done) / done.Done);
            _session.BusyText = $"Translating… {Percent:0}%";
        }

        _log.Add(report.Message);
        if (_log.Count > LogLines)
        {
            _log.RemoveRange(0, _log.Count - LogLines);
        }

        Log = string.Join("\n", _log);
    }

    /// <summary>Another project's run isn't this project's: its result goes when another project opens.</summary>
    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSession.Project) && !IsRunning
            && !string.Equals(_session.Project?.Root, _projectRoot, StringComparison.OrdinalIgnoreCase))
        {
            Result = null;
            _log.Clear();
            Log = "";
        }
    }

    /// <summary>"about 6 h 50 min", "about 3 min", "under a minute".</summary>
    internal static string Duration(TimeSpan time) =>
        time.TotalHours >= 1 ? $"about {(int)time.TotalHours} h {time.Minutes} min"
        : time.TotalMinutes >= 1 ? $"about {(int)Math.Round(time.TotalMinutes)} min"
        : "under a minute";
}
