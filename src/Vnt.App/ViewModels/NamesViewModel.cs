using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Workflows.Editing;

namespace Vnt.App.ViewModels;

/// <summary>The name the names editor opens on, as Review asks.</summary>
internal sealed record NamesTarget(string Source);

/// <summary>
/// The speaker names editor: each name as the game shows it, with its English. Changes stay here until Save writes
/// them into names.json, which import puts into the patch.
/// </summary>
public sealed partial class NamesViewModel : EditorViewModel
{
    private readonly List<NameViewModel> _all = [];
    private Project? _project;
    private Func<string, IReadOnlyList<string>> _rules = _ => [];
    private IReadOnlyList<NameViewModel> _names = Array.Empty<NameViewModel>();
    private int _statusIndex;
    private string _searchText = "";
    private int _unsaved;
    private bool _loaded;
    private bool _exists;

    public NamesViewModel(AppSession session)
        : base(session)
    {
    }

    public static IReadOnlyList<string> StatusOptions { get; } = new[]
    {
        "Every name", "Untranslated", "Translated", "With problems", "Not saved",
    };

    public IReadOnlyList<NameViewModel> Names
    {
        get => _names;
        private set
        {
            Set(ref _names, value);
            OnPropertyChanged(nameof(ShownText));
            OnPropertyChanged(nameof(EmptyText));
        }
    }

    public int StatusIndex
    {
        get => _statusIndex;
        set
        {
            if (value >= 0 && Set(ref _statusIndex, value))
            {
                Filter();
            }
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value ?? ""))
            {
                Filter();
            }
        }
    }

    /// <summary>"145 names, 12 translated", or how many the filters show.</summary>
    public string ShownText
    {
        get
        {
            if (!_loaded || _all.Count == 0)
            {
                return "";
            }

            int translated = _all.Count(n => n.IsTranslated);
            string all = $"{PipelineText.Count(_all.Count, "name")}, {translated:N0} translated";
            return _names.Count == _all.Count ? all : $"Showing {_names.Count:N0} of {all}";
        }
    }

    /// <summary>Why the list is empty: the game names no speakers, or the filters match none.</summary>
    public string EmptyText => !_loaded ? ""
        : !_exists ? "There are no speaker names to translate: this game's lines don't name their speakers, or export hasn't run yet."
        : _all.Count == 0 ? "names.json has no names."
        : _names.Count == 0 ? "No names match. Change the filters to see more."
        : "";

    public override int UnsavedCount => _unsaved;

    protected override string UnsavedNoun => "name";

    protected override bool ReadsTranslations => true;

    /// <summary>Shows one name, by searching for it, as Review asks.</summary>
    internal void OpenAt(NamesTarget? target)
    {
        if (target is not null)
        {
            _statusIndex = 0;
            _searchText = target.Source;
            OnPropertyChanged(nameof(StatusIndex));
            OnPropertyChanged(nameof(SearchText));
            Filter();
        }
    }

    public override async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            _project = await Session.ReloadProjectAsync();
            Project project = _project;
            NamesData data = await AppSession.ReadAsync(ct => NamesWorkflow.LoadAsync(project, ct));
            IReadOnlyDictionary<string, IReadOnlyList<string>> problems =
                await AppSession.ReadAsync(ct => NamesWorkflow.CheckAsync(Services, project, data.Names, ct));
            _rules = NamesWorkflow.Rules(Services, project);
            Show(data, problems);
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

    public override void DiscardChanges()
    {
        foreach (NameViewModel name in _all.Where(n => n.IsUnsaved).ToList())
        {
            name.Undo();
        }
    }

    public override string Describe() =>
        !_loaded ? Message?.Text ?? "not loaded"
        : !_exists ? "no names.json"
        : $"{PipelineText.Count(_all.Count, "name")}, {_all.Count(n => n.IsTranslated):N0} translated";

    protected override async Task<PageMessage?> SaveChangesAsync()
    {
        Project project = _project ?? throw new InvalidOperationException("The names aren't loaded.");
        List<NameViewModel> changed = _all.Where(n => n.IsUnsaved).ToList();
        List<NameEntry> edited = changed.Select(n => n.Entry).ToList();
        NamesSaveResult result = await Session.RunAsync(ct => NamesWorkflow.SaveAsync(project, edited, ct));

        var skipped = result.Skipped.Select(s => s.Source).ToHashSet(StringComparer.Ordinal);
        foreach (NameViewModel name in changed.Where(n => !skipped.Contains(n.Source)))
        {
            name.MarkSaved();
        }

        // The tables the game looks speakers up by are checked against the saved names.
        List<NameEntry> all = _all.Select(n => n.Entry).ToList();
        IReadOnlyDictionary<string, IReadOnlyList<string>> problems = await AppSession.ReadAsync(ct => NamesWorkflow.CheckAsync(Services, project, all, ct));
        foreach (NameViewModel name in _all)
        {
            name.SetSavedProblems(problems.GetValueOrDefault(name.Source) ?? []);
        }

        OnPropertyChanged(nameof(ShownText));
        string saved = $"Saved {PipelineText.Count(result.Saved, "name")}. Build and install puts them into the patch.";
        if (result.Skipped.Count == 0)
        {
            return PageMessage.Success(saved).WithLink("Build and install", AppPage.Build);
        }

        return PageMessage.Warning(
            $"{saved}\n{PipelineText.Count(result.Skipped.Count, "name")} couldn't be saved: the game was exported again since " +
            $"the names were read, and {(result.Skipped.Count == 1 ? "it's" : "they're")} gone from names.json: " +
            $"{string.Join(", ", result.Skipped.Select(s => s.Source))}. Read the files again.");
    }

    private void Show(NamesData data, IReadOnlyDictionary<string, IReadOnlyList<string>> problems)
    {
        foreach (NameViewModel name in _all)
        {
            name.PropertyChanged -= OnNameChanged;
        }

        _all.Clear();
        _unsaved = 0;
        foreach (NameEntry entry in data.Names)
        {
            var name = new NameViewModel(entry, problems.GetValueOrDefault(entry.Source) ?? [], text => _rules(text), OnNameUnsavedChanged);
            name.PropertyChanged += OnNameChanged;
            _all.Add(name);
        }

        _exists = data.Exists;
        _loaded = true;
        OnUnsavedChanged();
        Filter();
    }

    private void Filter()
    {
        if (!_loaded)
        {
            return;
        }

        string search = _searchText.Trim();
        Names = _all.Where(n => Matches(n, search)).ToList();
    }

    private bool Matches(NameViewModel name, string search)
    {
        bool status = _statusIndex switch
        {
            1 => !name.IsTranslated,
            2 => name.IsTranslated,
            3 => name.HasProblems,
            4 => name.IsUnsaved,
            _ => true,
        };
        return status && (search.Length == 0
            || name.Source.Contains(search, StringComparison.OrdinalIgnoreCase)
            || name.Translation.Contains(search, StringComparison.OrdinalIgnoreCase));
    }

    private void OnNameUnsavedChanged(NameViewModel name)
    {
        _unsaved = Math.Max(0, _unsaved + (name.IsUnsaved ? 1 : -1));
        OnUnsavedChanged();
    }

    private void OnNameChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NameViewModel.IsTranslated))
        {
            OnPropertyChanged(nameof(ShownText));
        }
    }
}

/// <summary>One speaker name: as the game shows it, and its English as names.json has it and as the editor has it.</summary>
public sealed partial class NameViewModel : ObservableObject
{
    private readonly Func<string, IReadOnlyList<string>> _rules;
    private readonly Action<NameViewModel> _unsavedChanged;
    private NameEntry _saved;
    private string _translation;
    private IReadOnlyList<string> _savedProblems;
    private IReadOnlyList<string> _problems;

    internal NameViewModel(NameEntry saved, IReadOnlyList<string> problems, Func<string, IReadOnlyList<string>> rules, Action<NameViewModel> unsavedChanged)
    {
        _saved = saved;
        _translation = saved.Translation;
        _savedProblems = problems;
        _problems = problems;
        _rules = rules;
        _unsavedChanged = unsavedChanged;
    }

    public string Source => _saved.Source;

    /// <summary>"214 lines": how often the name speaks.</summary>
    public string LinesText => PipelineText.Count(_saved.Lines, "line");

    /// <summary>The English as typed; Save writes it without the spaces around it.</summary>
    public string Translation
    {
        get => _translation;
        set
        {
            value ??= "";
            if (value == _translation)
            {
                return;
            }

            bool wasUnsaved = IsUnsaved, wasTranslated = IsTranslated;
            _translation = value;
            _problems = IsUnsaved ? _rules(value.Trim()) : _savedProblems;
            OnPropertyChanged();
            OnProblemsChanged();
            if (wasTranslated != IsTranslated)
            {
                OnPropertyChanged(nameof(IsTranslated));
            }

            if (wasUnsaved != IsUnsaved)
            {
                OnPropertyChanged(nameof(IsUnsaved));
                _unsavedChanged(this);
            }
        }
    }

    /// <summary>The name as Save writes it.</summary>
    public NameEntry Entry => _saved with { Translation = _translation.Trim() };

    public bool IsTranslated => _translation.Trim().Length > 0;

    public bool IsUnsaved => _translation.Trim() != _saved.Translation;

    public bool HasProblems => _problems.Count > 0;

    /// <summary>What the game can't show in the English, or why it doesn't fit the game's name tables.</summary>
    public string ProblemText => string.Join("\n", _problems.Where(p => p.Length > 0).Select(p => char.ToUpperInvariant(p[0]) + p[1..] + "."));

    public string AccessibleName => $"English for {Source}";

    /// <summary>Puts the English back as names.json has it.</summary>
    public void Undo() => Translation = _saved.Translation;

    /// <summary>The English as it is now was written to names.json.</summary>
    public void MarkSaved()
    {
        bool wasUnsaved = IsUnsaved;
        _saved = Entry;
        _translation = _saved.Translation;
        OnPropertyChanged(nameof(Translation));
        if (wasUnsaved)
        {
            OnPropertyChanged(nameof(IsUnsaved));
            _unsavedChanged(this);
        }
    }

    /// <summary>The problems a full check found in the saved English, which include the game's name tables.</summary>
    public void SetSavedProblems(IReadOnlyList<string> problems)
    {
        _savedProblems = problems;
        if (!IsUnsaved)
        {
            _problems = problems;
            OnProblemsChanged();
        }
    }

    private void OnProblemsChanged()
    {
        OnPropertyChanged(nameof(HasProblems));
        OnPropertyChanged(nameof(ProblemText));
    }
}
