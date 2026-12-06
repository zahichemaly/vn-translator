using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Workflows.Pipeline;

namespace Vnt.App.ViewModels;

/// <summary>
/// Review: the progress per script (<c>vnt status</c>) and the problems the patch would have (<c>vnt validate</c>),
/// read from the translation files as they are now. Nothing is changed.
/// </summary>
public sealed partial class ReviewViewModel : PageViewModel
{
    private const int AllIssues = 0;
    private const int ErrorsOnly = 1;
    private const int WarningsOnly = 2;

    private Project? _project;
    private ValidationResult? _validation;
    private bool _isLoading;
    private string _statusSummary = "";
    private PageMessage? _statusMessage;
    private IReadOnlyList<ScriptRowViewModel> _rows = Array.Empty<ScriptRowViewModel>();
    private string _problemsSummary = "";
    private PageMessage? _problemsMessage;
    private int _filterIndex = AllIssues;
    private IReadOnlyList<IssueViewModel> _issues = Array.Empty<IssueViewModel>();

    public ReviewViewModel(AppSession session)
        : base(session)
    {
        CheckAgain = new AsyncCommand(LoadAsync, () => !IsLoading);
        OpenTranslationFolder = new RelayCommand(
            () => Ui.OpenFolder(_project!.TranslationDirectory),
            () => _project is not null && Directory.Exists(_project.TranslationDirectory));
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (Set(ref _isLoading, value))
            {
                CheckAgain.Refresh();
            }
        }
    }

    /// <summary>"Total: 120 of 50,373 lines translated (0.2%)", and the names and images.</summary>
    public string StatusSummary
    {
        get => _statusSummary;
        private set => Set(ref _statusSummary, value);
    }

    /// <summary>Why there's no status yet, such as nothing unpacked.</summary>
    public PageMessage? StatusMessage
    {
        get => _statusMessage;
        private set => Set(ref _statusMessage, value);
    }

    public IReadOnlyList<ScriptRowViewModel> Rows
    {
        get => _rows;
        private set
        {
            Set(ref _rows, value);
            OnPropertyChanged(nameof(HasRows));
        }
    }

    public bool HasRows => Rows.Count > 0;

    /// <summary>"Checked 120 translated lines: 2 errors, 5 warnings.", and what isn't translated yet.</summary>
    public string ProblemsSummary
    {
        get => _problemsSummary;
        private set => Set(ref _problemsSummary, value);
    }

    /// <summary>Why the translation can't be checked yet, such as nothing exported.</summary>
    public PageMessage? ProblemsMessage
    {
        get => _problemsMessage;
        private set => Set(ref _problemsMessage, value);
    }

    /// <summary>0: every problem; 1: errors; 2: warnings.</summary>
    public int FilterIndex
    {
        get => _filterIndex;
        set
        {
            if (Set(ref _filterIndex, value))
            {
                ShowIssues();
            }
        }
    }

    /// <summary>Whether there are problems to filter: the filter is hidden when there are none.</summary>
    public bool HasValidation => _validation is { Issues.Count: > 0 };

    public IReadOnlyList<IssueViewModel> Issues
    {
        get => _issues;
        private set
        {
            Set(ref _issues, value);
            OnPropertyChanged(nameof(HasIssues));
            OnPropertyChanged(nameof(NoIssuesText));
        }
    }

    public bool HasIssues => Issues.Count > 0;

    /// <summary>What the empty list means.</summary>
    public string NoIssuesText => _validation is null || HasIssues ? ""
        : FilterIndex switch
        {
            ErrorsOnly => "No errors.",
            WarningsOnly => "No warnings.",
            _ => "No problems found.",
        };

    public AsyncCommand CheckAgain { get; }

    public RelayCommand OpenTranslationFolder { get; }

    /// <summary>Reads the status and checks the translation, side by side.</summary>
    public async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            _project = await Session.ReloadProjectAsync();
            OpenTranslationFolder.Refresh();
            await Task.WhenAll(LoadStatusAsync(_project), LoadProblemsAsync(_project));
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
        finally
        {
            IsLoading = false;
        }
    }

    public override string Describe() =>
        $"{PipelineText.Count(Rows.Count, "script")}; " +
        (_validation is { } validation ? $"{PipelineText.Count(validation.Errors, "error")}, {PipelineText.Count(validation.Warnings, "warning")}" : "not checked");

    private async Task LoadStatusAsync(Project project)
    {
        try
        {
            StatusResult status = await AppSession.ReadAsync(ct => PipelineWorkflow.StatusAsync(project, ct));
            StatusMessage = null;
            Rows = status.Scripts
                .Select(s => new ScriptRowViewModel(
                    s.Script, $"{s.Lines:N0}", $"{s.Translated:N0}", $"{s.Reviewed:N0}", $"{s.Machine:N0}",
                    s.Unusable > 0 ? $"{s.Unusable:N0} refused or failed" : ""))
                .ToList();
            double percent = status.Lines == 0 ? 0 : 100.0 * status.Translated / status.Lines;
            var lines = new List<string> { $"Total: {status.Translated:N0} of {PipelineText.Count(status.Lines, "line")} translated ({percent:0.0}%)." };
            if (status.NameCount > 0)
            {
                lines.Add($"Speaker names: {status.NamesTranslated:N0} of {status.NameCount:N0} translated.");
            }

            if (status.ImageCount > 0)
            {
                lines.Add($"Interface images: {status.ImagesEdited:N0} of {status.ImageCount:N0} edited.");
            }

            if (!status.FromTranslationFiles)
            {
                lines.Add("Counted from the unpacked scripts: export to create the files to translate.");
            }

            StatusSummary = PipelineText.Lines(lines);
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Rows = Array.Empty<ScriptRowViewModel>();
            StatusSummary = "";
            StatusMessage = PageMessage.Error(ex, Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational);
        }
    }

    private async Task LoadProblemsAsync(Project project)
    {
        try
        {
            _validation = await AppSession.ReadAsync(ct => PipelineWorkflow.ValidateAsync(Services, project, ct));
            ProblemsMessage = null;
            ProblemsSummary = PipelineText.Lines(PipelineText.Validated(_validation));
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            _validation = null;
            ProblemsSummary = "";
            ProblemsMessage = PageMessage.Error(ex, Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational);
        }

        OnPropertyChanged(nameof(HasValidation));
        ShowIssues();
    }

    private void ShowIssues()
    {
        if (_validation is not { } validation || _project is not { } project)
        {
            Issues = Array.Empty<IssueViewModel>();
            return;
        }

        Issues = validation.Issues
            .Where(i => FilterIndex switch
            {
                ErrorsOnly => i.Severity == IssueSeverity.Error,
                WarningsOnly => i.Severity == IssueSeverity.Warning,
                _ => true,
            })
            .Select(i => new IssueViewModel(i, project))
            .ToList();
    }
}

/// <summary>A problem the check found: where, what, and the file it's in.</summary>
public sealed partial class IssueViewModel
{
    public IssueViewModel(ValidationIssue issue, Project project)
    {
        IsError = issue.Severity == IssueSeverity.Error;
        Where = issue.UnitId ?? issue.Script;
        Text = issue.Message;
        OpenFile = new RelayCommand(() =>
        {
            if (FileOf(issue, project) is { } file)
            {
                Ui.OpenFile(file);
            }
        });
        (AppPage page, object? parameter, string text)? editor = EditorOf(issue);
        ShowText = editor?.text ?? "";
        CanShow = editor is not null;
        Show = new RelayCommand(() => App.Shell.Navigate(editor!.Value.page, editor.Value.parameter), () => CanShow);
        AccessibleName = $"{(IsError ? "Error" : "Warning")}, {Where}: {Text}";
    }

    /// <summary>Opens the editor at the problem: the line, the name or the image.</summary>
    public RelayCommand Show { get; }

    /// <summary>"Edit the line", or what else the editor shows.</summary>
    public string ShowText { get; }

    public bool CanShow { get; }

    /// <summary>The editor page for the problem, and what it opens on.</summary>
    private static (AppPage, object?, string)? EditorOf(ValidationIssue issue)
    {
        if (issue.Script == NamesFile.FileName)
        {
            return (AppPage.Names, issue.UnitId is { } name ? new NamesTarget(name) : null, "Edit the name");
        }

        string images = ImageFiles.FolderName + "/";
        if (issue.Script.StartsWith(images, StringComparison.Ordinal))
        {
            return (AppPage.Images, new ImagesTarget(issue.Script[images.Length..]), "Show the image");
        }

        return issue.UnitId is { } id ? (AppPage.Lines, new LinesTarget(issue.Script, id), "Edit the line") : null;
    }

    public bool IsError { get; }

    /// <summary>The line's ID, or the script or file when the problem isn't one line's.</summary>
    public string Where { get; }

    public string Text { get; }

    public string AccessibleName { get; }

    public RelayCommand OpenFile { get; }

    /// <summary>The script's translation file, or the file itself for names.json and edited images.</summary>
    private static string? FileOf(ValidationIssue issue, Project project)
    {
        try
        {
            string[] candidates =
            [
                ScriptFiles.PathFor(project.TranslationDirectory, issue.Script),
                Path.Combine(project.TranslationDirectory, issue.Script),
            ];
            return candidates.FirstOrDefault(File.Exists);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
