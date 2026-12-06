using System.Globalization;
using System.Windows.Input;
using Vnt.Core;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Text;
using Vnt.Translation;
using Vnt.Translation.Context;
using Vnt.Workflows.Context;
using Vnt.Workflows.Projects;

namespace Vnt.App.ViewModels;

/// <summary>
/// A project's overview: the steps from the game to an installed patch, each with where it stands; the project's
/// facts; and the status per script. Read from the project folder alone.
/// </summary>
public sealed partial class OverviewViewModel : PageViewModel
{
    private const int RowsShownFirst = 8;

    private ProjectOverview? _overview;
    private string _name = "";
    private string _subtitle = "";
    private IReadOnlyList<StepViewModel> _steps = Array.Empty<StepViewModel>();
    private IReadOnlyList<FactViewModel> _facts = Array.Empty<FactViewModel>();
    private string _statusSummary = "";
    private IReadOnlyList<ScriptRowViewModel> _rows = Array.Empty<ScriptRowViewModel>();
    private bool _showAllRows;
    private bool _isLoading = true;

    public OverviewViewModel(AppSession session)
        : base(session)
    {
        OpenProjectFolder = new RelayCommand(() => Ui.OpenFolder(Session.Project!.Root), () => Session.Project is not null);
        OpenTranslationFolder = new RelayCommand(
            () => Ui.OpenFolder(Session.Project!.TranslationDirectory),
            () => Session.Project is { } project && Directory.Exists(project.TranslationDirectory));
        OpenGameFolder = new RelayCommand(
            () => Ui.OpenFolder(Session.Project!.Config.GameDirectory),
            () => Session.Project is { } project && Directory.Exists(project.Config.GameDirectory));
        OpenSettings = new RelayCommand(() => App.Shell.Navigate(AppPage.ProjectSettings));
        ShowAllRows = new RelayCommand(() =>
        {
            _showAllRows = true;
            ShowRows();
        });
        Export = new AsyncCommand(ExportAsync, () => Session.Project is not null);
    }

    /// <summary>The Export step's button.</summary>
    public AsyncCommand Export { get; }

    /// <summary>True until the overview is read.</summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set => Set(ref _isLoading, value);
    }

    public string Name
    {
        get => _name;
        private set => Set(ref _name, value);
    }

    /// <summary>"ひこうき雲の向こう側 · Hikoukigumo no Mukougawa · KiriKiri 2".</summary>
    public string Subtitle
    {
        get => _subtitle;
        private set => Set(ref _subtitle, value);
    }

    public IReadOnlyList<StepViewModel> Steps
    {
        get => _steps;
        private set => Set(ref _steps, value);
    }

    public IReadOnlyList<FactViewModel> Facts
    {
        get => _facts;
        private set => Set(ref _facts, value);
    }

    public bool HasStatus => _overview?.Status is not null;

    /// <summary>"0 of 50,850 lines translated · speaker names 14 of 63 · interface images 0 of 337".</summary>
    public string StatusSummary
    {
        get => _statusSummary;
        private set => Set(ref _statusSummary, value);
    }

    public IReadOnlyList<ScriptRowViewModel> Rows
    {
        get => _rows;
        private set => Set(ref _rows, value);
    }

    public bool HasMoreRows => !_showAllRows && _overview?.Status is { } status && status.Scripts.Count > RowsShownFirst;

    public string ShowAllText => $"Show all {_overview?.Status?.Scripts.Count ?? 0:N0} scripts";

    public RelayCommand OpenProjectFolder { get; }

    public RelayCommand OpenTranslationFolder { get; }

    public RelayCommand OpenGameFolder { get; }

    public RelayCommand OpenSettings { get; }

    public RelayCommand ShowAllRows { get; }

    /// <param name="parameter">
    /// A message to show, such as what creating the project did; or the Export fix, whose button was clicked elsewhere,
    /// which exports once the overview shows.
    /// </param>
    public async Task LoadAsync(object? parameter)
    {
        if (parameter is PageMessage notice)
        {
            Message = notice;
        }

        try
        {
            Project project = await Session.ReloadProjectAsync();
            Name = project.Name;
            ProjectOverview overview = await AppSession.ReadAsync(ct => OverviewWorkflow.LoadAsync(Services, project, ct));
            Show(overview);
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
        finally
        {
            IsLoading = false;
        }

        if (parameter is VntFix { Action: VntFixAction.Export })
        {
            await ExportAsync();
        }
    }

    public override string Describe() => _overview is { } overview
        ? $"{overview.Project.Name}, next step: {(overview.Next is { } next ? StepTitle(next.Step) : "none, every step is done")}"
        : "not loaded";

    private void Show(ProjectOverview overview)
    {
        _overview = overview;
        Project project = overview.Project;
        string engine = overview.Engine?.DisplayName ?? project.Config.Engine;
        Subtitle = overview.Game is { } game
            ? string.Join(" · ", new[] { game.Original, game.Title, engine }.Where(s => !string.IsNullOrEmpty(s)))
            : $"{engine} · {Path.GetFileName(project.Config.GameDirectory.TrimEnd('\\', '/'))}";
        bool exported = overview.Steps.Any(s => s.Step == ProjectStep.Export && s.State == StepState.Done);
        Steps = overview.Steps.Select((step, i) => Step(step, i + 1, exported)).ToList();
        Facts = new List<FactViewModel>
        {
            new("Game folder", project.Config.GameDirectory),
            new("Word wrap", WrapFact(project.Config.Wrap)),
            new("Model", ModelFact(project.Config.Translation)),
            new("Game context", ContextFact(project, overview.Game)),
            new("Created", project.Config.CreatedAt.LocalDateTime.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)),
        };
        StatusSummary = overview.Status is { } status ? Summary(status) : "";
        ShowRows();
        OnPropertyChanged(nameof(HasStatus));
        OpenTranslationFolder.Refresh();
        OpenGameFolder.Refresh();
    }

    private void ShowRows()
    {
        IEnumerable<ScriptStatus> scripts = _overview?.Status?.Scripts ?? Array.Empty<ScriptStatus>();
        Rows = (_showAllRows ? scripts : scripts.Take(RowsShownFirst))
            .Select(s => new ScriptRowViewModel(s.Script, $"{s.Lines:N0}", $"{s.Translated:N0}", $"{s.Reviewed:N0}", $"{s.Machine:N0}"))
            .ToList();
        OnPropertyChanged(nameof(HasMoreRows));
        OnPropertyChanged(nameof(ShowAllText));
    }

    /// <summary>
    /// A step, with its button: the page where it's taken, or Export, which runs here. Steps that wait for an earlier
    /// one have none, except the model, which can be chosen at any time; the steps after Export wait for it.
    /// </summary>
    private StepViewModel Step(StepStatus status, int number, bool exported)
    {
        bool reached = status.State is not StepState.Waiting;
        (string? text, ICommand? action) = status switch
        {
            { Step: ProjectStep.CheckGame, State: StepState.Problem } => ("Set the game folder", Show(AppPage.ProjectSettings)),
            { Step: ProjectStep.CheckGame } => ("Check the game", Show(AppPage.CheckGame)),
            { Step: ProjectStep.Unpack } when reached => ("Unpack", Show(AppPage.Unpack)),
            { Step: ProjectStep.Export, State: StepState.Done } => ("Export again", Export),
            { Step: ProjectStep.Export } when reached => ("Export", Export),
            { Step: ProjectStep.ContextAndModel, State: StepState.Done } => ("Change the model", Show(AppPage.ProjectSettings)),
            { Step: ProjectStep.ContextAndModel } => ("Choose the model", Show(AppPage.ProjectSettings)),
            { Step: ProjectStep.Translate } when exported => ("Open the files", OpenTranslationFolder),
            { Step: ProjectStep.Review } when exported => ("Review", Show(AppPage.Review)),
            { Step: ProjectStep.Build or ProjectStep.Install } when exported => ("Build and install", Show(AppPage.Build)),
            _ => ((string?)null, (ICommand?)null),
        };
        return new StepViewModel(status, number, StepTitle(status.Step), text, action);
    }

    private static RelayCommand Show(AppPage page) => new(() => App.Shell.Navigate(page));

    /// <summary>Writes the files to translate, then reads the overview again with what it wrote.</summary>
    private async Task ExportAsync()
    {
        IsLoading = true;
        PageMessage message = await PipelineActions.ExportAsync(Session);
        await LoadAsync(message);
    }

    private static string StepTitle(ProjectStep step) => step switch
    {
        ProjectStep.CheckGame => "Check the game",
        ProjectStep.Unpack => "Unpack",
        ProjectStep.Export => "Export",
        ProjectStep.ContextAndModel => "Game context and model",
        ProjectStep.Translate => "Translate",
        ProjectStep.Review => "Review",
        ProjectStep.Build => "Build",
        _ => "Install",
    };

    private static string WrapFact(WrapSettings? wrap) => wrap switch
    {
        null => "Not set up",
        { Mode: WrapMode.Off } => "Off",
        { Calibrated: true } => $"{wrap.Describe()} · checked in the game",
        _ => $"{wrap.Describe()} · detected, not checked in the game yet",
    };

    private static string ModelFact(TranslationSettings? settings)
    {
        if (settings is not { Provider: not null, Model: not null })
        {
            return "Not chosen yet";
        }

        string name = settings.ModelInfo?.DisplayName is { } display && display != settings.Model ? $"{display} ({settings.Model})" : settings.Model;
        return settings.Provider == "local"
            ? $"{name} · local server at {settings.BaseUrl} · free"
            : $"{name} · {PriceTable.Describe(settings.Prices)}";
    }

    private static string ContextFact(Project project, VndbGame? game)
    {
        if (game is null)
        {
            return ContextWorkflow.HasContextFiles(project) ? "Written by hand" : "None yet";
        }

        string year = game.Released is { Length: >= 4 } released ? released[..4] : "";
        string about = string.Join(", ", new[] { year, string.Join(", ", game.Developers) }.Where(s => s.Length > 0));
        return about.Length > 0 ? $"{game.Title} ({about})" : game.Title;
    }

    private static string Summary(StatusResult status)
    {
        var parts = new List<string> { $"{status.Translated:N0} of {status.Lines:N0} lines translated" };
        if (status.NameCount > 0)
        {
            parts.Add($"speaker names {status.NamesTranslated:N0} of {status.NameCount:N0}");
        }

        if (status.ImageCount > 0)
        {
            parts.Add($"interface images {status.ImagesEdited:N0} of {status.ImageCount:N0}");
        }

        return string.Join(" · ", parts);
    }
}

/// <summary>A step on the overview: its number, title, where it stands, and its button.</summary>
public sealed partial class StepViewModel
{
    public StepViewModel(StepStatus status, int number, string title, string? actionText, ICommand? action)
    {
        Number = number.ToString(CultureInfo.InvariantCulture);
        Title = title;
        Summary = status.Summary;
        IsDone = status.State == StepState.Done;
        IsNext = status.State == StepState.Next;
        IsWaiting = status.State == StepState.Waiting;
        IsProblem = status.State == StepState.Problem;
        ActionText = actionText ?? "";
        Action = action;
        StateName = status.State switch
        {
            StepState.Done => "done",
            StepState.Next => "the next step",
            StepState.Problem => "needs attention",
            _ => "not yet",
        };
    }

    public string Number { get; }

    public string Title { get; }

    public string Summary { get; }

    public bool IsDone { get; }

    public bool IsNext { get; }

    public bool IsWaiting { get; }

    public bool IsProblem { get; }

    public string ActionText { get; }

    public ICommand? Action { get; }

    /// <summary>The step to take now has the main button; a done step's button is a plain one.</summary>
    public bool HasMainAction => Action is not null && (IsNext || IsProblem);

    public bool HasOtherAction => Action is not null && !HasMainAction;

    /// <summary>What Narrator reads for the step.</summary>
    public string AccessibleName => $"Step {Number}, {Title}, {StateName}: {Summary}";

    private string StateName { get; }
}

/// <summary>A fact about the project, such as its game folder.</summary>
public sealed partial record FactViewModel(string Label, string Value);

/// <summary>A row of the status table.</summary>
public sealed partial record ScriptRowViewModel(string Script, string Lines, string Translated, string Reviewed, string Machine, string Note = "");
