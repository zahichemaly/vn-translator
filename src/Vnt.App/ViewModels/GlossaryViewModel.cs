using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Workflows.Editing;

namespace Vnt.App.ViewModels;

/// <summary>
/// The glossary editor: recurring terms with the English they always get, which review checks translated lines
/// against and the AI step sends with every request. Changes stay here until Save writes glossary.json.
/// </summary>
public sealed partial class GlossaryViewModel : EditorViewModel
{
    private readonly List<TermViewModel> _all = [];
    private Project? _project;
    private GlossaryLines? _lines;
    private IReadOnlyList<TermViewModel> _terms = Array.Empty<TermViewModel>();
    private IReadOnlyList<GlossaryTerm> _saved = Array.Empty<GlossaryTerm>();
    private int _removed;
    private bool _loaded;

    public GlossaryViewModel(AppSession session)
        : base(session)
    {
        AddTerm = new RelayCommand(() => Add(), () => _loaded);
    }

    /// <summary>Asks the page to put the cursor in a new row's Japanese.</summary>
    public event EventHandler<TermViewModel>? TermAdded;

    public IReadOnlyList<TermViewModel> Terms
    {
        get => _terms;
        private set
        {
            Set(ref _terms, value);
            OnPropertyChanged(nameof(HasTerms));
            OnPropertyChanged(nameof(EmptyText));
            OnPropertyChanged(nameof(CountText));
        }
    }

    public bool HasTerms => _terms.Count > 0;

    public string EmptyText => _loaded && _terms.Count == 0
        ? "No terms yet. Add the names, places and words whose English should always be the same."
        : "";

    /// <summary>"12 terms", and why use counts are missing before export.</summary>
    public string CountText => !_loaded || _terms.Count == 0 ? ""
        : _lines is { Count: 0 } ? $"{PipelineText.Count(_terms.Count, "term")}. Uses are counted once the game is exported."
        : PipelineText.Count(_terms.Count, "term");

    public RelayCommand AddTerm { get; }

    public override int UnsavedCount => _removed + _all.Count(t => t.IsUnsaved);

    protected override string UnsavedNoun => "change";

    public override async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            _project = await Session.ReloadProjectAsync();
            Project project = _project;
            GlossaryData data = await AppSession.ReadAsync(ct => GlossaryWorkflow.LoadAsync(project, ct));
            _lines = await AppSession.ReadAsync(ct => GlossaryWorkflow.ReadLinesAsync(project, ct));
            Show(data.Terms);
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex, Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational);
        }
        finally
        {
            IsLoading = false;
            AddTerm.Refresh();
        }
    }

    /// <summary>Adds an empty row at the end.</summary>
    public TermViewModel Add()
    {
        var term = new TermViewModel(null, this);
        _all.Add(term);
        Terms = _all.ToList();
        Recheck();
        OnUnsavedChanged();
        TermAdded?.Invoke(this, term);
        return term;
    }

    /// <summary>Takes a row out; Save writes the glossary without it.</summary>
    public void Remove(TermViewModel term)
    {
        if (!_all.Remove(term))
        {
            return;
        }

        if (term.Original is not null)
        {
            _removed++;
        }

        Terms = _all.ToList();
        Recheck();
        OnUnsavedChanged();
    }

    public override void DiscardChanges()
    {
        if (_loaded)
        {
            Show(_saved);
        }
    }

    public override string Describe() =>
        _loaded ? $"{PipelineText.Count(_all.Count, "term")}; {(_lines is null ? "no lines" : PipelineText.Count(_lines.Count, "line"))} to count uses in" : Message?.Text ?? "not loaded";

    protected override async Task<PageMessage?> SaveChangesAsync()
    {
        Project project = _project ?? throw new InvalidOperationException("The glossary isn't loaded.");
        List<GlossaryTerm> terms = _all.Select(t => t.Term).ToList();
        int saved = await Session.RunAsync(ct => GlossaryWorkflow.SaveAsync(project, terms, ct));
        GlossaryData data = await AppSession.ReadAsync(ct => GlossaryWorkflow.LoadAsync(project, ct));
        Show(data.Terms);
        return PageMessage.Success(
            $"Saved the glossary: {PipelineText.Count(saved, "term")}. Review checks translated lines against it, and the AI step sends it with every request.")
            .WithLink("Review", AppPage.Review);
    }

    /// <summary>Counts a term's uses in the game's lines, as it's typed.</summary>
    internal TermUse CountUse(GlossaryTerm term) => _lines?.CountUse(term) ?? TermUse.None;

    /// <summary>A row changed: its problems, and those of the rows that may repeat it, are checked again.</summary>
    internal void OnTermChanged(bool unsavedChanged)
    {
        Recheck();
        if (unsavedChanged)
        {
            OnUnsavedChanged();
        }
    }

    private void Show(IReadOnlyList<GlossaryTerm> terms)
    {
        _all.Clear();
        _all.AddRange(terms.Select(t => new TermViewModel(t, this)));
        _saved = terms;
        _removed = 0;
        _loaded = true;
        Terms = _all.ToList();
        Recheck();
        OnUnsavedChanged();
    }

    private void Recheck()
    {
        List<GlossaryTerm> terms = _all.Select(t => t.Term).ToList();
        for (int i = 0; i < _all.Count; i++)
        {
            _all[i].SetProblems(GlossaryWorkflow.Check(terms, i));
        }
    }
}

/// <summary>One glossary term: the Japanese, its English, and a note for the translator.</summary>
public sealed partial class TermViewModel : ObservableObject
{
    private readonly GlossaryViewModel _owner;
    private string _source;
    private string _translation;
    private string _note;
    private TermUse _use;
    private IReadOnlyList<string> _problems = [];

    internal TermViewModel(GlossaryTerm? original, GlossaryViewModel owner)
    {
        Original = original;
        _owner = owner;
        _source = original?.Source ?? "";
        _translation = original?.Translation ?? "";
        _note = original?.Note ?? "";
        _use = owner.CountUse(Term);
    }

    /// <summary>The term as glossary.json has it; null for a row added since.</summary>
    internal GlossaryTerm? Original { get; }

    public string Source
    {
        get => _source;
        set => Edit(ref _source, value, recount: true);
    }

    public string Translation
    {
        get => _translation;
        set => Edit(ref _translation, value, recount: true);
    }

    public string Note
    {
        get => _note;
        set => Edit(ref _note, value, recount: false);
    }

    /// <summary>The row as Save writes it, before the spaces around each part are taken off.</summary>
    internal GlossaryTerm Term => new(_source, _translation, _note);

    /// <summary>A row with nothing typed in it, which Save leaves out.</summary>
    public bool IsEmpty => _source.Trim().Length == 0 && _translation.Trim().Length == 0;

    public bool IsUnsaved => Original is null
        ? !IsEmpty
        : _source.Trim() != Original.Source || _translation.Trim() != Original.Translation || _note.Trim() != (Original.Note ?? "");

    /// <summary>"In 12 lines", for the button that shows them.</summary>
    public string UseText => _source.Trim().Length == 0 ? "" : _use.Lines == 0 ? "In no line" : $"In {PipelineText.Count(_use.Lines, "line")}";

    public bool HasUses => _use.Lines > 0;

    public bool HasNoUses => _source.Trim().Length > 0 && _use.Lines == 0;

    /// <summary>"3 don't use the English", which review warns about.</summary>
    public string MissingText => _use.Missing == 0 ? "" : $"{_use.Missing:N0} translated {(_use.Missing == 1 ? "doesn't" : "don't")} use the English";

    public bool HasProblems => _problems.Count > 0;

    public string ProblemText => string.Join("\n", _problems);

    public string SourceName => Original is null && IsEmpty ? "Japanese of the new term" : $"Japanese of the term {Source}";

    public string TranslationName => $"English for {Source}";

    public string NoteName => $"Note for {Source}";

    public string RemoveName => $"Remove {Source}";

    internal void SetProblems(IReadOnlyList<string> problems)
    {
        if (problems.SequenceEqual(_problems))
        {
            return;
        }

        _problems = problems;
        OnPropertyChanged(nameof(HasProblems));
        OnPropertyChanged(nameof(ProblemText));
    }

    private void Edit(ref string field, string? value, bool recount, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        value ??= "";
        if (value == field)
        {
            return;
        }

        bool wasUnsaved = IsUnsaved;
        field = value;
        OnPropertyChanged(name);
        if (recount)
        {
            _use = _owner.CountUse(Term);
            OnPropertyChanged(nameof(UseText));
            OnPropertyChanged(nameof(HasUses));
            OnPropertyChanged(nameof(HasNoUses));
            OnPropertyChanged(nameof(MissingText));
        }

        bool unsavedChanged = wasUnsaved != IsUnsaved;
        if (unsavedChanged)
        {
            OnPropertyChanged(nameof(IsUnsaved));
        }

        _owner.OnTermChanged(unsavedChanged);
    }
}
