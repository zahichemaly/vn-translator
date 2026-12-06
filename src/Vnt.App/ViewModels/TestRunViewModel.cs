using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Workflows.Editing;

namespace Vnt.App.ViewModels;

/// <summary>
/// The test patch editor: the cases of test-run.json, fixed English the test patch puts into the game to see how
/// text looks there. Changes stay here until Save writes the file.
/// </summary>
public sealed partial class TestRunViewModel : EditorViewModel
{
    private readonly List<TestCaseViewModel> _all = [];
    private IReadOnlyList<TestCase> _saved = Array.Empty<TestCase>();
    private Project? _project;
    private IReadOnlyList<TestCaseViewModel> _cases = Array.Empty<TestCaseViewModel>();
    private bool _exists;
    private bool _loaded;
    private int _unsaved;

    public TestRunViewModel(AppSession session)
        : base(session)
    {
        AddCase = new RelayCommand(() => Add(), () => _loaded);
        UseTemplate = new AsyncCommand(UseTemplateAsync, () => _loaded);
    }

    /// <summary>Asks the page to put the cursor in a new case's text.</summary>
    public event EventHandler<TestCaseViewModel>? CaseAdded;

    public IReadOnlyList<TestCaseViewModel> Cases
    {
        get => _cases;
        private set
        {
            Set(ref _cases, value);
            OnPropertyChanged(nameof(CountText));
        }
    }

    /// <summary>"6 cases", and that the file doesn't exist yet.</summary>
    public string CountText => !_loaded ? ""
        : _exists ? PipelineText.Count(_all.Count, "case")
        : $"{PipelineText.Count(_all.Count, "case")}, the ones new projects get: test-run.json doesn't exist yet, and Save creates it.";

    public RelayCommand AddCase { get; }

    public AsyncCommand UseTemplate { get; }

    public override int UnsavedCount => _unsaved;

    protected override string UnsavedNoun => "change";

    public override async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            _project = await Session.ReloadProjectAsync();
            Project project = _project;
            TestRunData data = await AppSession.ReadAsync(ct => TestRunWorkflow.LoadAsync(Services, project, ct));
            _exists = data.Exists;
            _saved = data.Cases;
            Show(data.Cases);
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex, Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational);
        }
        finally
        {
            IsLoading = false;
            AddCase.Refresh();
            UseTemplate.Refresh();
        }
    }

    /// <summary>Adds a narration case at the end.</summary>
    public TestCaseViewModel Add()
    {
        var test = new TestCaseViewModel(new TestCase { Id = NewId(), Text = "" }, this);
        _all.Add(test);
        Changed();
        CaseAdded?.Invoke(this, test);
        return test;
    }

    public void Remove(TestCaseViewModel test)
    {
        if (_all.Remove(test))
        {
            Changed();
        }
    }

    /// <summary>Moves a case up or down: dialogue cases replace the test script's lines in their order.</summary>
    public void Move(TestCaseViewModel test, int step)
    {
        int index = _all.IndexOf(test), target = index + step;
        if (index >= 0 && target >= 0 && target < _all.Count)
        {
            _all.RemoveAt(index);
            _all.Insert(target, test);
            Changed();
        }
    }

    public override void DiscardChanges() => Show(_saved);

    public override string Describe() =>
        _loaded ? $"{PipelineText.Count(_all.Count, "case")}{(_exists ? "" : " (defaults, no test-run.json)")}" : Message?.Text ?? "not loaded";

    protected override async Task<PageMessage?> SaveChangesAsync()
    {
        Project project = _project ?? throw new InvalidOperationException("The test cases aren't loaded.");
        List<TestCase> cases = _all.Select(c => c.Case).ToList();
        await Session.RunAsync(ct => TestRunWorkflow.SaveAsync(project, cases, ct));
        TestRunData data = await AppSession.ReadAsync(ct => TestRunWorkflow.LoadAsync(Services, project, ct));
        _exists = data.Exists;
        _saved = data.Cases;
        Show(data.Cases);
        return PageMessage.Success($"Saved test-run.json: {PipelineText.Count(cases.Count, "case")}. Build a test patch to see them in the game.")
            .WithLink("Build", AppPage.Build);
    }

    /// <summary>A case changed: the cases are checked again, since one may repeat another's ID.</summary>
    internal void OnCaseChanged() => Recheck();

    private async Task UseTemplateAsync()
    {
        try
        {
            IReadOnlyList<TestCase> cases = await AppSession.ReadAsync(ct => TestRunWorkflow.DefaultCasesAsync(Services, ct));
            _all.Clear();
            _all.AddRange(cases.Select(c => new TestCaseViewModel(c, this)));
            Changed();
            Message = PageMessage.Info("The cases are now the ones new projects get. Save to keep them; Read again puts back what was saved.");
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
    }

    private void Show(IReadOnlyList<TestCase> cases)
    {
        _all.Clear();
        _all.AddRange(cases.Select(c => new TestCaseViewModel(c, this)));
        _loaded = true;
        Changed();
    }

    private void Changed()
    {
        Cases = _all.ToList();
        for (int i = 0; i < _all.Count; i++)
        {
            _all[i].SetPosition(i, _all.Count);
        }

        Recheck();
    }

    private void Recheck()
    {
        List<TestCase> cases = _all.Select(c => c.Case).ToList();
        for (int i = 0; i < _all.Count; i++)
        {
            _all[i].SetProblems(TestRunWorkflow.Check(cases, i));
        }

        int unsaved = Math.Abs(cases.Count - _saved.Count) + cases.Zip(_saved).Count(pair => !Same(pair.First, pair.Second));
        if (unsaved != _unsaved)
        {
            _unsaved = unsaved;
            OnUnsavedChanged();
        }

        OnPropertyChanged(nameof(CountText));
    }

    /// <summary>The same case as Save would write it.</summary>
    private static bool Same(TestCase a, TestCase b) =>
        a.Id.Trim() == b.Id && a.Kind == b.Kind && Empty(a.Speaker) == Empty(b.Speaker) && a.Text == b.Text && a.Wrap == b.Wrap
        && Empty(a.Note) == Empty(b.Note);

    private static string Empty(string? text) => string.IsNullOrWhiteSpace(text) ? "" : text.Trim();

    private string NewId()
    {
        for (int n = _all.Count + 1; ; n++)
        {
            string id = $"case-{n}";
            if (!_all.Any(c => c.Id.Trim() == id))
            {
                return id;
            }
        }
    }
}

/// <summary>One test case, as the editor has it.</summary>
public sealed partial class TestCaseViewModel : ObservableObject
{
    private static readonly TextKind[] Kinds = { TextKind.Dialogue, TextKind.Name, TextKind.Choice, TextKind.Title, TextKind.System };

    private readonly TestRunViewModel _owner;
    private string _id;
    private TextKind _kind;
    private string _speaker;
    private string _text;
    private string _editorText;
    private bool _wrap;
    private string _note;
    private int _position;
    private int _count;
    private IReadOnlyList<LineProblem> _problems = [];

    internal TestCaseViewModel(TestCase test, TestRunViewModel owner)
    {
        _owner = owner;
        _id = test.Id;
        _kind = test.Kind;
        _speaker = test.Speaker ?? "";
        _text = test.Text;
        _editorText = test.Text;
        _wrap = test.Wrap;
        _note = test.Note ?? "";
    }

    public static IReadOnlyList<string> KindOptions { get; } = new[] { "Dialogue", "Speaker name", "Choice", "Title", "Interface text" };

    public string Id
    {
        get => _id;
        set => Edit(ref _id, value ?? "");
    }

    public int KindIndex
    {
        get => Array.IndexOf(Kinds, _kind);
        set
        {
            if (value >= 0 && value < Kinds.Length && Kinds[value] != _kind)
            {
                _kind = Kinds[value];
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsDialogue));
                OnPropertyChanged(nameof(IsInterface));
                _owner.OnCaseChanged();
            }
        }
    }

    public bool IsDialogue => _kind == TextKind.Dialogue;

    public bool IsInterface => _kind == TextKind.System;

    public string Speaker
    {
        get => _speaker;
        set => Edit(ref _speaker, value ?? "");
    }

    /// <summary>The text as the box has it; saved with "\n" line breaks.</summary>
    public string EditorText
    {
        get => _editorText;
        set
        {
            value ??= "";
            if (value != _editorText)
            {
                _editorText = value;
                _text = value.ReplaceLineEndings("\n");
                _owner.OnCaseChanged();
            }
        }
    }

    public bool Wrap
    {
        get => _wrap;
        set
        {
            if (Set(ref _wrap, value))
            {
                _owner.OnCaseChanged();
            }
        }
    }

    public string Note
    {
        get => _note;
        set => Edit(ref _note, value ?? "");
    }

    /// <summary>"Case 3".</summary>
    public string Title => $"Case {_position + 1}";

    public bool CanMoveUp => _position > 0;

    public bool CanMoveDown => _position < _count - 1;

    public bool HasProblems => _problems.Count > 0;

    public bool HasErrors => _problems.Any(p => p.Severity == IssueSeverity.Error);

    public string ProblemText => string.Join("\n", _problems.Select(p => p.Message));

    public string RemoveName => $"Remove {Title}";

    /// <summary>The case as Save gets it.</summary>
    internal TestCase Case => new()
    {
        Id = _id,
        Kind = _kind,
        Speaker = _speaker.Length == 0 ? null : _speaker,
        Text = _text,
        Wrap = _wrap,
        Note = _note.Length == 0 ? null : _note,
    };

    internal void SetPosition(int position, int count)
    {
        _position = position;
        _count = count;
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(CanMoveUp));
        OnPropertyChanged(nameof(CanMoveDown));
        OnPropertyChanged(nameof(RemoveName));
    }

    internal void SetProblems(IReadOnlyList<LineProblem> problems)
    {
        if (problems.SequenceEqual(_problems))
        {
            return;
        }

        _problems = problems;
        OnPropertyChanged(nameof(HasProblems));
        OnPropertyChanged(nameof(HasErrors));
        OnPropertyChanged(nameof(ProblemText));
    }

    private void Edit(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (Set(ref field, value, name))
        {
            _owner.OnCaseChanged();
        }
    }
}
