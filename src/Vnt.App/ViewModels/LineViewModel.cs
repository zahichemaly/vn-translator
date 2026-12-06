using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Text;
using Vnt.Workflows.Editing;

namespace Vnt.App.ViewModels;

/// <summary>
/// One line in the lines editor: as its file has it, as the editor has it now, and what validate's checks find in
/// it. Typing into the editor's box changes it; Save writes it.
/// </summary>
public sealed partial class LineViewModel : ObservableObject
{
    private readonly LineChecker _checker;
    private readonly Action<LineViewModel> _unsavedChanged;
    private TextUnit _saved;
    private TextUnit _current;
    private bool _approved;
    private string _editorText;
    private LineCheck _check;

    internal LineViewModel(string script, TextUnit saved, LineCheck check, Speaker? speaker, LineChecker checker, Action<LineViewModel> unsavedChanged)
    {
        Script = script;
        _saved = saved;
        _current = saved;
        _check = check;
        _checker = checker;
        _unsavedChanged = unsavedChanged;
        _editorText = saved.Translation;
        SpeakerTranslation = speaker is { Translation.Length: > 0 } ? speaker.Translation : null;
        Speaker = saved.Speaker is null ? "" : SpeakerTranslation is null ? saved.Speaker : $"{saved.Speaker} · {SpeakerTranslation}";
    }

    public string Script { get; }

    /// <summary>The line as the editor has it now.</summary>
    public TextUnit Line => _current;

    public string Id => _saved.Id;

    public string Source => _saved.Source;

    /// <summary>"ハル · Haru", the name alone until it's translated, or empty for narration and interface text.</summary>
    public string Speaker { get; }

    /// <summary>The speaker's English name from names.json, which a search also finds.</summary>
    public string? SpeakerTranslation { get; }

    /// <summary>For the list: the speaker, or what kind of text it is when nobody speaks it.</summary>
    public string Who => Speaker.Length > 0 ? Speaker
        : _saved.Kind switch
        {
            TextKind.Dialogue => "",
            TextKind.Name => "name",
            TextKind.Choice => "choice",
            TextKind.Title => "title",
            _ => "interface",
        };

    /// <summary>The line's kind and where it is: "dialogue · *start, line 12", and the note for interface text.</summary>
    public string Where
    {
        get
        {
            var parts = new List<string> { KindName(_saved.Kind) };
            if (_saved.Context.Label is { Length: > 0 } label)
            {
                parts.Add(label);
            }

            if (_saved.Context.Note is { Length: > 0 } note)
            {
                parts.Add(note);
            }

            return string.Join(" · ", parts);
        }
    }

    /// <summary>The English, with the line breaks it's saved with.</summary>
    public string Translation => _current.Translation;

    /// <summary>
    /// The English as the editor's text box has it, which breaks lines its own way. Setting it edits the line; the box
    /// isn't told again about its own text, so its caret stays where it is.
    /// </summary>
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
            Apply(LinesWorkflow.Edit(_saved, value.ReplaceLineEndings("\n"), _approved), fromEditor: true);
        }
    }

    public TranslationStatus Status => _current.Status;

    public string StatusText => _current.Status switch
    {
        TranslationStatus.Machine => "Machine, not reviewed",
        TranslationStatus.Reviewed => "Reviewed",
        TranslationStatus.Refused => "Refused by the model",
        TranslationStatus.Failed => "Failed the checks",
        _ => "Untranslated",
    };

    public bool IsMachine => _current.Status == TranslationStatus.Machine;

    public bool IsReviewed => _current.Status == TranslationStatus.Reviewed;

    public bool IsRefusedOrFailed => _current.Status is TranslationStatus.Refused or TranslationStatus.Failed;

    /// <summary>Who wrote it: the AI model and when, for a line the AI step translated.</summary>
    public string OriginText => _current.Origin is { } origin
        ? $"First written by {origin.Model} ({origin.Provider}) on {origin.Date.ToLocalTime():yyyy-MM-dd}."
        : "";

    /// <summary>Changed in the editor and not saved yet.</summary>
    public bool IsUnsaved => _current != _saved;

    /// <summary>What validate's checks find in the line now.</summary>
    public LineCheck Check => _check;

    public bool HasError => _check.HasErrors;

    /// <summary>A warning and no error: the list shows one sign per line.</summary>
    public bool HasWarningOnly => !_check.HasErrors && _check.HasWarnings;

    public IReadOnlyList<ProblemViewModel> Problems =>
        _check.Problems.Select(p => new ProblemViewModel(p.Severity == IssueSeverity.Error, Capitalize(p.Message))).ToList();

    public bool HasProblems => _check.Problems.Count > 0;

    /// <summary>The Japanese's placeholders, each with whether the English has it as often.</summary>
    public IReadOnlyList<PlaceholderChip> Placeholders
    {
        get
        {
            List<string> expected = Core.Text.Placeholders.Find(_saved.Source);
            List<string> found = Core.Text.Placeholders.Find(_current.Translation);
            return expected
                .GroupBy(p => p, StringComparer.Ordinal)
                .Select(g => new PlaceholderChip(g.Key, found.Count(f => f == g.Key) >= g.Count() || _current.Translation.Length == 0))
                .ToList();
        }
    }

    public bool HasPlaceholders => Core.Text.Placeholders.Find(_saved.Source).Count > 0;

    /// <summary>Approving needs a translation, and a line that isn't reviewed already.</summary>
    public bool CanApprove => _current.IsTranslated && _current.Status != TranslationStatus.Reviewed;

    /// <summary>What Narrator reads for the line in the list.</summary>
    public string AccessibleName
    {
        get
        {
            string who = Who.Length > 0 ? $"{Who}: " : "";
            string english = _current.IsTranslated ? $", English: {_current.Translation}" : ", not translated";
            string problems = HasError ? ", has an error" : HasWarningOnly ? ", has a warning" : "";
            string unsaved = IsUnsaved ? ", not saved" : "";
            return $"{who}{_saved.Source}{english}, {StatusText}{problems}{unsaved}";
        }
    }

    /// <summary>Marks the line as checked by a person, keeping its English.</summary>
    public void Approve()
    {
        _approved = true;
        Apply(LinesWorkflow.Edit(_saved, _current.Translation, approved: true));
    }

    /// <summary>Puts the line back as its file has it.</summary>
    public void Undo()
    {
        _approved = false;
        Apply(_saved);
    }

    /// <summary>The line as it is now was written to its file.</summary>
    public void MarkSaved()
    {
        _approved = false;
        bool wasUnsaved = IsUnsaved;
        _saved = _current;
        if (wasUnsaved)
        {
            OnPropertyChanged(nameof(IsUnsaved));
            OnPropertyChanged(nameof(AccessibleName));
            _unsavedChanged(this);
        }
    }

    /// <summary>The line's ID and Japanese, to copy.</summary>
    public string Describe() => $"{Id}: {Source}";

    private void Apply(TextUnit next, bool fromEditor = false)
    {
        bool wasUnsaved = IsUnsaved;
        bool textChanged = next.Translation != _current.Translation;
        _current = next;
        if (textChanged)
        {
            _check = _checker.Check(Script, _current, _current.Translation);
            OnPropertyChanged(nameof(Translation));
            OnPropertyChanged(nameof(Check));
            OnPropertyChanged(nameof(HasError));
            OnPropertyChanged(nameof(HasWarningOnly));
            OnPropertyChanged(nameof(Problems));
            OnPropertyChanged(nameof(HasProblems));
            OnPropertyChanged(nameof(Placeholders));
        }

        if (!fromEditor && _editorText.ReplaceLineEndings("\n") != _current.Translation)
        {
            _editorText = _current.Translation;
            OnPropertyChanged(nameof(EditorText));
        }

        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(IsMachine));
        OnPropertyChanged(nameof(IsReviewed));
        OnPropertyChanged(nameof(IsRefusedOrFailed));
        OnPropertyChanged(nameof(OriginText));
        OnPropertyChanged(nameof(CanApprove));
        OnPropertyChanged(nameof(AccessibleName));
        if (wasUnsaved != IsUnsaved)
        {
            OnPropertyChanged(nameof(IsUnsaved));
            _unsavedChanged(this);
        }
    }

    private static string KindName(TextKind kind) => kind switch
    {
        TextKind.Name => "name",
        TextKind.Choice => "choice",
        TextKind.Title => "title",
        TextKind.System => "interface text",
        _ => "dialogue",
    };

    private static string Capitalize(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}

/// <summary>A problem validate's checks find in a line.</summary>
public sealed partial class ProblemViewModel
{
    public ProblemViewModel(bool isError, string text)
    {
        IsError = isError;
        Text = text;
    }

    public bool IsError { get; }

    public string Text { get; }

    public string AccessibleName => $"{(IsError ? "Error" : "Warning")}: {Text}";
}

/// <summary>A placeholder of the Japanese, which a click puts into the English; marked when the English lacks it.</summary>
public sealed partial class PlaceholderChip
{
    public PlaceholderChip(string text, bool isPresent)
    {
        Text = text;
        IsPresent = isPresent;
    }

    public string Text { get; }

    public bool IsPresent { get; }

    public bool IsMissing => !IsPresent;

    public string ToolTip => IsPresent ? $"Put {Text} in at the cursor" : $"The English lacks {Text}: click to put it in at the cursor";

    public string AccessibleName => IsPresent ? $"Insert {Text}" : $"Insert {Text}, missing from the English";
}
