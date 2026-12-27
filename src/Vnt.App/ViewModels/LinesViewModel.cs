using Microsoft.UI.Dispatching;
using Vnt.Core.Projects;
using Vnt.Workflows.Editing;

namespace Vnt.App.ViewModels;

/// <summary>
/// What the lines editor opens on: a line, or the lines of a status, such as those a translation left empty, of a
/// speaker, or with a glossary term.
/// </summary>
/// <param name="Script">The line's script, or null for every script.</param>
/// <param name="Id">The line to select, or null for the first.</param>
/// <param name="Status">The status filter to start with.</param>
/// <param name="Speaker">The speaker's name as the game shows it, or null for anyone.</param>
/// <param name="Search">The text to search for, or null.</param>
internal sealed record LinesTarget(
    string? Script = null, string? Id = null, LineStatusFilter Status = LineStatusFilter.Any, string? Speaker = null, string? Search = null);

/// <summary>
/// The lines editor: every line of the translation files, filtered by script, speaker, status and text, with the
/// selected line edited below the list. Changes stay here until Save writes them into the translation files, where
/// import takes them as reviewed.
/// </summary>
public sealed partial class LinesViewModel : EditorViewModel
{
    private const string AllScripts = "All scripts";
    private const string Anyone = "Anyone";
    private const string Nobody = "Nobody (narration, choices, interface)";

    private readonly List<LineViewModel> _all = [];
    private readonly List<string?> _scriptValues = [];
    private readonly List<string?> _speakerValues = [];
    private DispatcherQueueTimer? _searchDelay;
    private Project? _project;
    private LinesTarget? _target;
    private IReadOnlyList<LineViewModel> _lines = Array.Empty<LineViewModel>();
    private IReadOnlyList<string> _scriptOptions = Array.Empty<string>();
    private IReadOnlyList<string> _speakerOptions = Array.Empty<string>();
    private object? _selectedItem;
    private int _scriptIndex;
    private int _speakerIndex;
    private int _statusIndex;
    private string _searchText = "";
    private int _unsaved;
    private bool _loaded;
    private bool _replacingOptions;

    public LinesViewModel(AppSession session)
        : base(session)
    {
        Previous = new RelayCommand(() => Move(-1), () => IndexOfCurrent() > 0);
        Next = new RelayCommand(() => Move(1), () => IndexOfCurrent() is int i && i >= 0 && i < _lines.Count - 1);
        Approve = new RelayCommand(() => Current?.Approve(), () => Current?.CanApprove == true);
        UndoLine = new RelayCommand(() => Current?.Undo(), () => Current?.IsUnsaved == true);
        ClearFilters = new RelayCommand(ClearAllFilters, () => HasFilters);
    }

    /// <summary>Moves the list to a line after the selection changed, since the list scrolls itself only when clicked.</summary>
    public event EventHandler? SelectionMoved;

    public static IReadOnlyList<string> StatusOptions { get; } = new[]
    {
        "Any status", "Untranslated", "Machine, not reviewed", "Reviewed", "Refused or failed", "With problems", "Not saved",
    };

    public IReadOnlyList<LineViewModel> Lines
    {
        get => _lines;
        private set
        {
            Set(ref _lines, value);
            OnPropertyChanged(nameof(ShownText));
            OnPropertyChanged(nameof(HasLines));
            OnPropertyChanged(nameof(NoLinesText));
        }
    }

    public bool HasLines => _lines.Count > 0;

    /// <summary>"Showing 1,663 of 50,850 lines".</summary>
    public string ShownText => !_loaded ? ""
        : _lines.Count == _all.Count ? $"{PipelineText.Count(_all.Count, "line")}"
        : $"Showing {_lines.Count:N0} of {PipelineText.Count(_all.Count, "line")}";

    public string NoLinesText => _loaded && _lines.Count == 0 && _all.Count > 0 ? "No lines match. Change the filters to see more." : "";

    public IReadOnlyList<string> ScriptOptions
    {
        get => _scriptOptions;
        private set => Set(ref _scriptOptions, value);
    }

    public IReadOnlyList<string> SpeakerOptions
    {
        get => _speakerOptions;
        private set => Set(ref _speakerOptions, value);
    }

    public int ScriptIndex
    {
        get => _scriptIndex;
        set => SetFilter(ref _scriptIndex, value);
    }

    public int SpeakerIndex
    {
        get => _speakerIndex;
        set => SetFilter(ref _speakerIndex, value);
    }

    public int StatusIndex
    {
        get => _statusIndex;
        set => SetFilter(ref _statusIndex, value);
    }

    /// <summary>Searched for a moment after the last key, so typing stays quick in a large game.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value ?? ""))
            {
                _searchDelay ??= CreateSearchDelay();
                _searchDelay.Stop();
                _searchDelay.Start();
                ClearFilters.Refresh();
            }
        }
    }

    public bool HasFilters => _scriptIndex > 0 || _speakerIndex > 0 || _statusIndex > 0 || _searchText.Trim().Length > 0;

    /// <summary>The list's selection: an object, as the list binds it.</summary>
    public object? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (Set(ref _selectedItem, value))
            {
                if (Current is { } previous)
                {
                    previous.PropertyChanged -= OnCurrentChanged;
                }

                Current = value as LineViewModel;
                if (Current is { } line)
                {
                    line.PropertyChanged += OnCurrentChanged;
                }

                OnPropertyChanged(nameof(Current));
                OnPropertyChanged(nameof(HasCurrent));
                RefreshLineCommands();
            }
        }
    }

    /// <summary>The line in the editor below the list.</summary>
    public LineViewModel? Current { get; private set; }

    public bool HasCurrent => Current is not null;

    public override int UnsavedCount => _unsaved;

    public RelayCommand Previous { get; }

    public RelayCommand Next { get; }

    public RelayCommand Approve { get; }

    public RelayCommand UndoLine { get; }

    public RelayCommand ClearFilters { get; }

    protected override string UnsavedNoun => "line";

    protected override bool ReadsTranslations => true;

    /// <summary>Opens on a line or a status the next time the lines are read, as Review and Translate ask.</summary>
    internal void OpenAt(LinesTarget? target) => _target = target;

    public override async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            _project = await Session.ReloadProjectAsync();
            Project project = _project;
            LinesData data = await AppSession.ReadAsync(ct => LinesWorkflow.LoadAsync(Services, project, ct));
            Show(data);
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex, Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational);
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Approves the line in the editor and goes to the next one, as Ctrl+Enter does.</summary>
    public void ApproveAndNext()
    {
        Current?.Approve();
        Move(1);
    }

    /// <summary>Goes to the line before or after in the list.</summary>
    public void Move(int step)
    {
        int index = IndexOfCurrent() + step;
        if (index >= 0 && index < _lines.Count)
        {
            SelectedItem = _lines[index];
            SelectionMoved?.Invoke(this, EventArgs.Empty);
        }
    }

    public override void DiscardChanges()
    {
        foreach (LineViewModel line in _all.Where(l => l.IsUnsaved).ToList())
        {
            line.Undo();
        }
    }

    public override string Describe() =>
        _loaded ? $"{PipelineText.Count(_all.Count, "line")} in {PipelineText.Count(_scriptValues.Count - 1, "script")}" : Message?.Text ?? "not loaded";

    protected override async Task<PageMessage?> SaveChangesAsync()
    {
        Project project = _project ?? throw new InvalidOperationException("The lines aren't loaded.");
        List<LineViewModel> changed = _all.Where(l => l.IsUnsaved).ToList();
        List<LineEdit> edits = changed.Select(l => new LineEdit(l.Script, l.Line)).ToList();
        LinesSaveResult result = await Session.RunAsync(ct => LinesWorkflow.SaveAsync(project, edits, ct));

        var skipped = result.Skipped.Select(s => (s.Script, s.Line.Id)).ToHashSet();
        foreach (LineViewModel line in changed.Where(l => !skipped.Contains((l.Script, l.Id))))
        {
            line.MarkSaved();
        }

        RefreshLineCommands();
        string saved = $"Saved {PipelineText.Count(result.Saved, "line")} in {PipelineText.Count(result.Files, "file")}. Build and install puts them into the patch.";
        if (result.Skipped.Count == 0)
        {
            return PageMessage.Success(saved).WithLink("Build and install", AppPage.Build);
        }

        return PageMessage.Warning(
            $"{saved}\n{PipelineText.Count(result.Skipped.Count, "line")} couldn't be saved: the game was unpacked and exported again " +
            "since these lines were read, and their Japanese changed. Copy your English somewhere, then read the files again.");
    }

    private void Show(LinesData data)
    {
        // Read again: the filters and the selected line stay as they were.
        bool again = _loaded;
        string? keptScript = _scriptValues.ElementAtOrDefault(_scriptIndex);
        string? keptSpeaker = _speakerValues.ElementAtOrDefault(_speakerIndex);
        (string Script, string Id)? keptLine = Current is { } current ? (current.Script, current.Id) : null;

        foreach (LineViewModel line in _all)
        {
            line.PropertyChanged -= OnCurrentChanged;
        }

        _all.Clear();
        _unsaved = 0;
        var speakers = data.Speakers.ToDictionary(s => s.Source, StringComparer.Ordinal);
        foreach (ScriptLines script in data.Scripts)
        {
            for (int i = 0; i < script.Units.Count; i++)
            {
                Speaker? speaker = script.Units[i].Speaker is { } name ? speakers.GetValueOrDefault(name) : null;
                _all.Add(new LineViewModel(script.Script, i + 1, script.Units[i], script.Checks[i], speaker, data.Checker, OnLineUnsavedChanged));
            }
        }

        _scriptValues.Clear();
        _scriptValues.Add(null);
        _scriptValues.AddRange(data.Scripts.Select(s => (string?)s.Script));
        var scriptOptions = new List<string> { $"{AllScripts} ({data.Scripts.Count:N0})" };
        scriptOptions.AddRange(data.Scripts.Select(s => $"{s.Script} ({s.Units.Count:N0})"));

        _speakerValues.Clear();
        _speakerValues.Add(null);
        _speakerValues.Add("");
        _speakerValues.AddRange(data.Speakers.Select(s => (string?)s.Source));
        var speakerOptions = new List<string> { Anyone, Nobody };
        speakerOptions.AddRange(data.Speakers.Select(s => s.Translation.Length > 0 ? $"{s.Source} · {s.Translation} ({s.Lines:N0})" : $"{s.Source} ({s.Lines:N0})"));

        Func<LineViewModel, bool>? select = null;
        if (_target is { } target)
        {
            _scriptIndex = Math.Max(0, _scriptValues.IndexOf(target.Script));
            _speakerIndex = target.Speaker is null ? 0 : Math.Max(0, _speakerValues.IndexOf(target.Speaker));
            _statusIndex = (int)target.Status;
            _searchText = target.Search ?? "";
            if (target.Id is { } id)
            {
                select = l => l.Id == id && (target.Script is null || l.Script == target.Script);
            }
        }
        else if (again)
        {
            _scriptIndex = Math.Max(0, _scriptValues.IndexOf(keptScript));
            _speakerIndex = Math.Max(0, _speakerValues.IndexOf(keptSpeaker));
            if (keptLine is { } kept)
            {
                select = l => l.Id == kept.Id && l.Script == kept.Script;
            }
        }
        else
        {
            _scriptIndex = _speakerIndex = _statusIndex = 0;
            _searchText = "";
        }

        _loaded = true;

        // A box given new choices selects what it had before, or nothing, and says so: that isn't the user's choice.
        _replacingOptions = true;
        try
        {
            ScriptOptions = scriptOptions;
            SpeakerOptions = speakerOptions;
        }
        finally
        {
            _replacingOptions = false;
        }

        OnPropertyChanged(nameof(ScriptIndex));
        OnPropertyChanged(nameof(SpeakerIndex));
        OnPropertyChanged(nameof(StatusIndex));
        OnPropertyChanged(nameof(SearchText));
        OnUnsavedChanged();
        Filter(select);
        _target = null;
    }

    private void SetFilter(ref int field, int value)
    {
        if (!_replacingOptions && value >= 0 && Set(ref field, value))
        {
            Filter();
        }
    }

    private void ClearAllFilters()
    {
        _scriptIndex = _speakerIndex = _statusIndex = 0;
        _searchText = "";
        OnPropertyChanged(nameof(ScriptIndex));
        OnPropertyChanged(nameof(SpeakerIndex));
        OnPropertyChanged(nameof(StatusIndex));
        OnPropertyChanged(nameof(SearchText));
        Filter();
    }

    /// <summary>Shows the lines the filters match, keeping the selected line when it's still among them.</summary>
    private void Filter(Func<LineViewModel, bool>? select = null)
    {
        if (!_loaded)
        {
            return;
        }

        var filter = new LineFilter(
            _scriptValues.ElementAtOrDefault(_scriptIndex),
            _speakerValues.ElementAtOrDefault(_speakerIndex),
            (LineStatusFilter)Math.Clamp(_statusIndex, 0, StatusOptions.Count - 1),
            _searchText);
        LineViewModel? keep = Current;
        Lines = _all.Where(l => filter.Matches(l.Script, l.Line, l.Check, l.IsUnsaved, l.SpeakerTranslation)).ToList();
        LineViewModel? chosen = select is not null ? _lines.FirstOrDefault(select) ?? _lines.FirstOrDefault()
            : keep is not null && _lines.Contains(keep) ? keep
            : _lines.FirstOrDefault();
        SelectedItem = chosen;
        SelectionMoved?.Invoke(this, EventArgs.Empty);
        ClearFilters.Refresh();
        RefreshLineCommands();
    }

    private DispatcherQueueTimer CreateSearchDelay()
    {
        DispatcherQueueTimer timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(250);
        timer.IsRepeating = false;
        timer.Tick += (_, _) => Filter();
        return timer;
    }

    private int IndexOfCurrent() => Current is null ? -1 : IndexOf(_lines, Current);

    private static int IndexOf(IReadOnlyList<LineViewModel> lines, LineViewModel line)
    {
        for (int i = 0; i < lines.Count; i++)
        {
            if (ReferenceEquals(lines[i], line))
            {
                return i;
            }
        }

        return -1;
    }

    private void OnLineUnsavedChanged(LineViewModel line)
    {
        _unsaved = Math.Max(0, _unsaved + (line.IsUnsaved ? 1 : -1));
        OnUnsavedChanged();
    }

    private void OnCurrentChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LineViewModel.CanApprove) or nameof(LineViewModel.IsUnsaved))
        {
            Approve.Refresh();
            UndoLine.Refresh();
        }
    }

    private void RefreshLineCommands()
    {
        Previous.Refresh();
        Next.Refresh();
        Approve.Refresh();
        UndoLine.Refresh();
    }
}
