using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Text;
using Vnt.Workflows.Editing;

namespace Vnt.App.ViewModels;

/// <summary>
/// One line in the lines editor: as its file has it, as the editor has it now, and what validate's checks find in
/// it. Typing into the editor's translation or reviewed box changes it; Save writes it.
/// </summary>
public sealed partial class LineViewModel : ObservableObject
{
    private readonly LineChecker _checker;
    private readonly Action<LineViewModel> _unsavedChanged;
    private TextUnit _saved;
    private TextUnit _current;
    private bool _approved;
    private string _editorText;
    private string _reviewedEditorText;
    private LineCheck _check;

    /// <summary>The editor box a change was typed into, which isn't told again about its own text.</summary>
    private enum Box
    {
        None,
        Translation,
        Reviewed,
    }

    /// <param name="number">The line's position in its script, from 1.</param>
    internal LineViewModel(string script, int number, TextUnit saved, LineCheck check, Speaker? speaker, LineChecker checker, Action<LineViewModel> unsavedChanged)
    {
        Script = script;
        Number = number;
        _saved = saved;
        _current = saved;
        _check = check;
        _checker = checker;
        _unsavedChanged = unsavedChanged;
        _editorText = saved.Translation;
        _reviewedEditorText = saved.Reviewed;
        SpeakerTranslation = speaker is { Translation.Length: > 0 } ? speaker.Translation : null;
        Speaker = saved.Speaker is null ? "" : SpeakerTranslation is null ? saved.Speaker : $"{saved.Speaker} · {SpeakerTranslation}";
    }

    public string Script { get; }

    /// <summary>
    /// The line's position in its script, from 1, as its translation file orders them: the same in every filter, so a
    /// filtered list shows the gaps.
    /// </summary>
    public int Number { get; }

    /// <summary>The number as the list shows it.</summary>
    public string NumberText => Number.ToString(System.Globalization.CultureInfo.CurrentCulture);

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

    /// <summary>The translation, with the line breaks it's saved with.</summary>
    public string Translation => _current.Translation;

    /// <summary>The reviewed text, with the line breaks it's saved with; empty until a person writes it.</summary>
    public string Reviewed => _current.Reviewed;

    /// <summary>The English the game shows, for the list: the reviewed text when there is one, otherwise the translation.</summary>
    public string English => _current.FinalText;

    /// <summary>
    /// The translation as the editor's text box has it, which breaks lines its own way. Setting it edits the line; the
    /// box isn't told again about its own text, so its caret stays where it is.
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
            Apply(LinesWorkflow.Edit(_saved, value.ReplaceLineEndings("\n"), _approved, _current.Reviewed), Box.Translation);
        }
    }

    /// <summary>The reviewed text as the editor's second box has it; setting it edits the line, as <see cref="EditorText"/> does.</summary>
    public string ReviewedEditorText
    {
        get => _reviewedEditorText;
        set
        {
            value ??= "";
            if (value == _reviewedEditorText)
            {
                return;
            }

            _reviewedEditorText = value;
            Apply(LinesWorkflow.Edit(_saved, _current.Translation, _approved, value.ReplaceLineEndings("\n")), Box.Reviewed);
        }
    }

    /// <summary>Where the line stands: reviewed when it has reviewed text, otherwise its translation's status.</summary>
    public TranslationStatus Status => _current.EffectiveStatus;

    public string StatusText => _current.EffectiveStatus switch
    {
        TranslationStatus.Machine => "Machine, not reviewed",
        TranslationStatus.Reviewed => "Reviewed",
        TranslationStatus.Refused => "Refused by the model",
        TranslationStatus.Failed => "Failed the checks",
        _ => "Untranslated",
    };

    public bool IsMachine => _current.EffectiveStatus == TranslationStatus.Machine;

    public bool IsReviewed => _current.EffectiveStatus == TranslationStatus.Reviewed;

    public bool IsRefusedOrFailed => _current.EffectiveStatus is TranslationStatus.Refused or TranslationStatus.Failed;

    /// <summary>Who wrote it: the AI model and when, for a line the AI step translated.</summary>
    public string OriginText => _current.Origin is { } origin
        ? $"First written by {origin.Model} ({origin.Provider}) on {origin.Date.ToLocalTime():yyyy-MM-dd}."
        : "";

    /// <summary>Why the last translation run didn't translate the line (its <see cref="TextUnit.Error"/>); empty when it did.</summary>
    public string ErrorText => _current.Error is { } error ? $"Last translation run: {error}" : "";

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

    /// <summary>The Japanese's placeholders, each with whether the English the game shows has it as often.</summary>
    public IReadOnlyList<PlaceholderChip> Placeholders
    {
        get
        {
            string english = _current.FinalText;
            List<string> expected = Core.Text.Placeholders.Find(_saved.Source);
            List<string> found = Core.Text.Placeholders.Find(english);
            return expected
                .GroupBy(p => p, StringComparer.Ordinal)
                .Select(g => new PlaceholderChip(g.Key, found.Count(f => f == g.Key) >= g.Count() || english.Length == 0))
                .ToList();
        }
    }

    public bool HasPlaceholders => Core.Text.Placeholders.Find(_saved.Source).Count > 0;

    /// <summary>
    /// Approving needs a translation, and a line that isn't reviewed already: one with reviewed text is.
    /// </summary>
    public bool CanApprove => !string.IsNullOrEmpty(_current.Translation) && _current.EffectiveStatus != TranslationStatus.Reviewed;

    /// <summary>What Narrator reads for the line in the list.</summary>
    public string AccessibleName
    {
        get
        {
            string who = Who.Length > 0 ? $"{Who}: " : "";
            string english = _current.IsTranslated ? $", English: {_current.FinalText}" : ", not translated";
            string problems = HasError ? ", has an error" : HasWarningOnly ? ", has a warning" : "";
            string unsaved = IsUnsaved ? ", not saved" : "";
            return $"Line {NumberText}, {who}{_saved.Source}{english}, {StatusText}{problems}{unsaved}";
        }
    }

    /// <summary>Marks the line's translation as checked by a person, keeping its English.</summary>
    public void Approve()
    {
        if (!CanApprove)
        {
            return;
        }

        _approved = true;
        Apply(LinesWorkflow.Edit(_saved, _current.Translation, approved: true, _current.Reviewed));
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

    private void Apply(TextUnit next, Box from = Box.None)
    {
        bool wasUnsaved = IsUnsaved;
        bool translationChanged = next.Translation != _current.Translation;
        bool reviewedChanged = next.Reviewed != _current.Reviewed;
        bool englishChanged = next.FinalText != _current.FinalText;
        _current = next;
        if (englishChanged)
        {
            _check = _checker.Check(Script, _current, _current.FinalText);
            OnPropertyChanged(nameof(English));
            OnPropertyChanged(nameof(Check));
            OnPropertyChanged(nameof(HasError));
            OnPropertyChanged(nameof(HasWarningOnly));
            OnPropertyChanged(nameof(Problems));
            OnPropertyChanged(nameof(HasProblems));
            OnPropertyChanged(nameof(Placeholders));
        }

        if (translationChanged)
        {
            OnPropertyChanged(nameof(Translation));
        }

        if (reviewedChanged)
        {
            OnPropertyChanged(nameof(Reviewed));
        }

        if (from != Box.Translation && _editorText.ReplaceLineEndings("\n") != _current.Translation)
        {
            _editorText = _current.Translation;
            OnPropertyChanged(nameof(EditorText));
        }

        if (from != Box.Reviewed && _reviewedEditorText.ReplaceLineEndings("\n") != _current.Reviewed)
        {
            _reviewedEditorText = _current.Reviewed;
            OnPropertyChanged(nameof(ReviewedEditorText));
        }

        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(IsMachine));
        OnPropertyChanged(nameof(IsReviewed));
        OnPropertyChanged(nameof(IsRefusedOrFailed));
        OnPropertyChanged(nameof(OriginText));
        OnPropertyChanged(nameof(ErrorText));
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
