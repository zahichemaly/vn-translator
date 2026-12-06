using Vnt.Core.Projects;
using Vnt.Workflows.Editing;

namespace Vnt.App.ViewModels;

/// <summary>The file the brief and context editor opens on, as Game context asks.</summary>
internal sealed record BriefTarget(ProjectTextFile File);

/// <summary>
/// The brief and context editor: prompt.md, story.md and characters.md, the text the AI step sends with every
/// request. Changes stay here until Save writes them.
/// </summary>
public sealed partial class BriefViewModel : EditorViewModel
{
    private Project? _project;
    private int _selectedIndex;
    private bool _loaded;

    public BriefViewModel(AppSession session)
        : base(session)
    {
        Prompt = new TextFileViewModel(ProjectTextFile.Prompt, "Brief", OnFileUnsavedChanged);
        Story = new TextFileViewModel(ProjectTextFile.Story, "Story", OnFileUnsavedChanged);
        Characters = new TextFileViewModel(ProjectTextFile.Characters, "Characters", OnFileUnsavedChanged);
        Files = new[] { Prompt, Story, Characters };
        UseTemplate = new AsyncCommand(UseTemplateAsync, () => _loaded && Current.File == ProjectTextFile.Prompt);
        OpenFile = new RelayCommand(() => Ui.OpenFile(Current.Path), () => Current.Exists);
        UndoFile = new RelayCommand(() => Current.Undo(), () => Current.IsUnsaved);
    }

    public TextFileViewModel Prompt { get; }

    public TextFileViewModel Story { get; }

    public TextFileViewModel Characters { get; }

    public IReadOnlyList<TextFileViewModel> Files { get; }

    /// <summary>The file shown: 0 for prompt.md, 1 for story.md, 2 for characters.md.</summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (value >= 0 && value < Files.Count && Set(ref _selectedIndex, value))
            {
                OnPropertyChanged(nameof(Current));
                OnPropertyChanged(nameof(IsPrompt));
                OnPropertyChanged(nameof(IsContext));
                RefreshFileCommands();
            }
        }
    }

    public TextFileViewModel Current => Files[_selectedIndex];

    public bool IsPrompt => Current.File == ProjectTextFile.Prompt;

    public bool IsContext => !IsPrompt;

    public AsyncCommand UseTemplate { get; }

    public RelayCommand OpenFile { get; }

    public RelayCommand UndoFile { get; }

    public override int UnsavedCount => Files.Count(f => f.IsUnsaved);

    protected override string UnsavedNoun => "file";

    /// <summary>Opens on a file, as Game context asks.</summary>
    internal void OpenAt(ProjectTextFile? file)
    {
        if (file is { } chosen)
        {
            SelectedIndex = (int)chosen;
        }
    }

    public override async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            _project = await Session.ReloadProjectAsync();
            Project project = _project;
            TextFileData[] data = await AppSession.ReadAsync(ct => Task.WhenAll(
                Files.Select(f => TextFilesWorkflow.LoadAsync(project, f.File, ct))));
            for (int i = 0; i < Files.Count; i++)
            {
                Files[i].Show(data[i]);
            }

            _loaded = true;
            OnUnsavedChanged();
            RefreshFileCommands();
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
        foreach (TextFileViewModel file in Files)
        {
            file.Undo();
        }
    }

    public override string Describe() =>
        _loaded ? string.Join("; ", Files.Select(f => $"{f.FileName} {(f.Exists ? $"{f.Text.Length:N0} characters" : "missing")}")) : Message?.Text ?? "not loaded";

    protected override async Task<PageMessage?> SaveChangesAsync()
    {
        Project project = _project ?? throw new InvalidOperationException("The files aren't loaded.");
        List<TextFileViewModel> changed = Files.Where(f => f.IsUnsaved).ToList();
        var saved = new List<string>();
        foreach (TextFileViewModel file in changed)
        {
            string text = file.Text, newLine = file.NewLine;
            await Session.RunAsync(ct => TextFilesWorkflow.SaveAsync(project, file.File, text, newLine, ct));
            file.MarkSaved();
            saved.Add(file.FileName);
        }

        RefreshFileCommands();
        return PageMessage.Success($"Saved {string.Join(" and ", saved)}. The AI step sends {(saved.Count == 1 ? "it" : "them")} with every request from now on.");
    }

    private async Task UseTemplateAsync()
    {
        try
        {
            string template = await AppSession.ReadAsync(ct => TextFilesWorkflow.PromptTemplateAsync(Services, ct));
            Prompt.Replace(template);
            Message = PageMessage.Info("The brief is now the template. Edit it for this game, then save; Undo changes puts back what was saved.");
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
    }

    private void OnFileUnsavedChanged()
    {
        OnUnsavedChanged();
        UndoFile.Refresh();
    }

    private void RefreshFileCommands()
    {
        UseTemplate.Refresh();
        OpenFile.Refresh();
        UndoFile.Refresh();
    }
}

/// <summary>One of the text files: as saved, and as the editor has it now.</summary>
public sealed partial class TextFileViewModel : ObservableObject
{
    private readonly Action _unsavedChanged;
    private string _saved = "";
    private string _text = "";
    private string _editorText = "";
    private bool _exists;

    internal TextFileViewModel(ProjectTextFile file, string title, Action unsavedChanged)
    {
        File = file;
        Title = title;
        _unsavedChanged = unsavedChanged;
    }

    public ProjectTextFile File { get; }

    public string Title { get; }

    public string FileName => File switch
    {
        ProjectTextFile.Story => "story.md",
        ProjectTextFile.Characters => "characters.md",
        _ => "prompt.md",
    };

    /// <summary>The tab's text, marked while it has changes not saved.</summary>
    public string TabText => IsUnsaved ? $"{Title} ●" : Title;

    public string Description => File switch
    {
        ProjectTextFile.Story => "What the game is about, so the model knows the setting. Sent with every request.",
        ProjectTextFile.Characters => "Who's in the game: names, genders and how each one speaks, so the model gets pronouns and voices right.",
        _ => "What the model follows for every line: the tone, honorifics, names, and how each character speaks.",
    };

    public string Path { get; private set; } = "";

    /// <summary>"Not created yet: saving creates it", or the file's path.</summary>
    public string PathText => _exists ? Path : $"{Path} doesn't exist yet; Save creates it.";

    public bool Exists => _exists;

    /// <summary>The text with "\n" line endings.</summary>
    public string Text => _text;

    public string NewLine { get; private set; } = "\r\n";

    /// <summary>The text as the box has it, which breaks lines its own way; the box isn't told about its own edits.</summary>
    public string EditorText
    {
        get => _editorText;
        set
        {
            value ??= "";
            if (value == _editorText)
            {
                return;
            }

            _editorText = value;
            SetText(value.ReplaceLineEndings("\n"));
        }
    }

    public bool IsUnsaved => _text != _saved;

    internal void Show(TextFileData data)
    {
        Path = data.Path;
        _exists = data.Exists;
        NewLine = data.NewLine;
        _saved = data.Text.ReplaceLineEndings("\n");
        OnPropertyChanged(nameof(Path));
        OnPropertyChanged(nameof(PathText));
        OnPropertyChanged(nameof(Exists));
        Replace(_saved);
    }

    /// <summary>Puts other text into the box, such as the template.</summary>
    internal void Replace(string text)
    {
        // The text is set before the box hears of it: the box answers at once with its own line breaks.
        string normalized = text.ReplaceLineEndings("\n");
        _editorText = normalized;
        SetText(normalized);
        OnPropertyChanged(nameof(EditorText));
    }

    internal void Undo() => Replace(_saved);

    internal void MarkSaved()
    {
        _saved = _text;
        _exists = true;
        OnPropertyChanged(nameof(Exists));
        OnPropertyChanged(nameof(PathText));
        OnPropertyChanged(nameof(IsUnsaved));
        OnPropertyChanged(nameof(TabText));
        _unsavedChanged();
    }

    private void SetText(string text)
    {
        bool wasUnsaved = IsUnsaved;
        _text = text;
        if (wasUnsaved != IsUnsaved)
        {
            OnPropertyChanged(nameof(IsUnsaved));
            OnPropertyChanged(nameof(TabText));
            _unsavedChanged();
        }
    }
}
