using Vnt.Core.Engines;
using Vnt.Workflows.Pipeline;

namespace Vnt.App.ViewModels;

/// <summary>
/// Check the game (<c>vnt inspect</c>): the game's archives, encryption, script formats and how it loads patches, with
/// what vnt concludes from them. Read from the game folder; nothing is changed.
/// </summary>
public sealed partial class CheckGameViewModel : PageViewModel
{
    private InspectionReport? _report;
    private string _gameFolder = "";
    private string _engine = "";
    private bool _isChecking;
    private IReadOnlyList<InspectionSectionViewModel> _sections = Array.Empty<InspectionSectionViewModel>();
    private IReadOnlyList<string> _findings = Array.Empty<string>();

    public CheckGameViewModel(AppSession session)
        : base(session)
    {
        CheckAgain = new AsyncCommand(CheckAsync, () => !IsChecking && Session.Project is not null);
        OpenGameFolder = new RelayCommand(() => Ui.OpenFolder(GameFolder), () => Directory.Exists(GameFolder));
        ShowUnpack = new RelayCommand(() => App.Shell.Navigate(AppPage.Unpack));
    }

    public string GameFolder
    {
        get => _gameFolder;
        private set => Set(ref _gameFolder, value);
    }

    /// <summary>"KiriKiri Z (krkr.exe)".</summary>
    public string Engine
    {
        get => _engine;
        private set => Set(ref _engine, value);
    }

    public bool IsChecking
    {
        get => _isChecking;
        private set
        {
            if (Set(ref _isChecking, value))
            {
                CheckAgain.Refresh();
            }
        }
    }

    public IReadOnlyList<InspectionSectionViewModel> Sections
    {
        get => _sections;
        private set => Set(ref _sections, value);
    }

    public IReadOnlyList<string> Findings
    {
        get => _findings;
        private set
        {
            Set(ref _findings, value);
            OnPropertyChanged(nameof(HasFindings));
        }
    }

    public bool HasFindings => Findings.Count > 0;

    public AsyncCommand CheckAgain { get; }

    public RelayCommand OpenGameFolder { get; }

    public RelayCommand ShowUnpack { get; }

    public async Task LoadAsync()
    {
        try
        {
            await Session.ReloadProjectAsync();
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
            return;
        }

        await CheckAsync();
    }

    public override string Describe() => _report is { } report
        ? $"{Engine}: {PipelineText.Count(report.Sections.Sum(s => s.Rows.Count), "row")}, {PipelineText.Count(report.Findings.Count, "finding")}"
        : "not checked";

    private async Task CheckAsync()
    {
        if (Session.Project is not { } project)
        {
            return;
        }

        GameFolder = project.Config.GameDirectory;
        OpenGameFolder.Refresh();
        IsChecking = true;
        Message = null;
        try
        {
            InspectionReport report = await AppSession.ReadAsync(ct => PipelineWorkflow.InspectAsync(Services, project, ct));
            _report = report;
            IEngine? engine = Services.Engines.Find(project.Config.Engine);
            Engine = report.Engine ?? $"{engine?.DisplayName ?? project.Config.Engine} (recognized from the game's files; its version isn't shown in them)";
            Sections = report.Sections
                .Where(s => s.Rows.Count > 0)
                .Select(s => new InspectionSectionViewModel(s.Title, s.Rows.Select(r => new FactViewModel(r.Label, r.Value)).ToList()))
                .ToList();
            Findings = report.Findings.ToList();
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
        finally
        {
            IsChecking = false;
        }
    }
}

/// <summary>A section of the check: its title, and label and value rows.</summary>
public sealed partial record InspectionSectionViewModel(string Title, IReadOnlyList<FactViewModel> Rows);
