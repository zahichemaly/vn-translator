using System.Globalization;
using Vnt.Core.Projects;
using Vnt.Translation.Context;
using Vnt.Workflows.Context;
using Vnt.Workflows.Projects;

namespace Vnt.App.ViewModels;

/// <summary>A project's card: its name, the game's title, engine and folder, and how much is translated.</summary>
public sealed partial class ProjectCardViewModel : ObservableObject
{
    private readonly Project _project;
    private string _gameTitle = "";
    private string _progressText = "";
    private string _percentText = "";
    private double _percent;
    private bool _hasProgress;

    public ProjectCardViewModel(ProjectSummary summary, Func<ProjectCardViewModel, Task> open, Func<ProjectCardViewModel, Task> delete)
    {
        _project = summary.Project;
        Name = _project.Name;
        Engine = summary.EngineName;
        IsActive = summary.IsActive;
        GameDirectory = _project.Config.GameDirectory;
        FolderName = Path.GetFileName(GameDirectory.TrimEnd('\\', '/'));
        Open = new AsyncCommand(() => open(this));
        OpenProjectFolder = new RelayCommand(() => Ui.OpenFolder(_project.Root));
        OpenGameFolder = new RelayCommand(() => Ui.OpenFolder(GameDirectory));
        Delete = new AsyncCommand(() => delete(this));
    }

    public string Name { get; }

    public string Engine { get; }

    public bool IsActive { get; }

    public string GameDirectory { get; }

    public string FolderName { get; }

    /// <summary>What Narrator reads for the card.</summary>
    public string AccessibleName => IsActive ? $"{Name}, {Engine}, the active project" : $"{Name}, {Engine}";

    /// <summary>The game's title from VNDB, in Japanese when VNDB has it, or "No game context yet".</summary>
    public string GameTitle
    {
        get => _gameTitle;
        private set => Set(ref _gameTitle, value);
    }

    /// <summary>"120 of 50,850 lines translated", or "Not unpacked yet".</summary>
    public string ProgressText
    {
        get => _progressText;
        private set => Set(ref _progressText, value);
    }

    public string PercentText
    {
        get => _percentText;
        private set => Set(ref _percentText, value);
    }

    /// <summary>From 0 to 100.</summary>
    public double Percent
    {
        get => _percent;
        private set => Set(ref _percent, value);
    }

    public bool HasProgress
    {
        get => _hasProgress;
        private set => Set(ref _hasProgress, value);
    }

    public AsyncCommand Open { get; }

    public RelayCommand OpenProjectFolder { get; }

    public RelayCommand OpenGameFolder { get; }

    /// <summary>Asks, then uninstalls the project's patch and moves its folder to the Recycle Bin.</summary>
    public AsyncCommand Delete { get; }

    /// <summary>Reads the project's progress and the game's title, off the UI thread.</summary>
    public async Task LoadDetailsAsync()
    {
        try
        {
            (ProjectProgress? progress, VndbGame? game) = await AppSession.ReadAsync(async ct =>
                (await OverviewWorkflow.ProgressAsync(_project, ct), await ContextWorkflow.LoadGameAsync(_project, ct)));
            GameTitle = game is null ? "No game context yet" : game.Original ?? game.Title;
            if (progress is null)
            {
                ProgressText = "Not unpacked yet";
                return;
            }

            ProgressText = $"{progress.Translated:N0} of {progress.Lines:N0} lines translated";
            PercentText = PercentOf(progress.Translated, progress.Lines);
            Percent = progress.Lines == 0 ? 0 : 100.0 * progress.Translated / progress.Lines;
            HasProgress = true;
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            ProgressText = "The progress couldn't be read";
        }
    }

    public bool Matches(string search) =>
        search.Length == 0
        || Name.Contains(search, StringComparison.OrdinalIgnoreCase)
        || Engine.Contains(search, StringComparison.OrdinalIgnoreCase)
        || GameDirectory.Contains(search, StringComparison.OrdinalIgnoreCase)
        || GameTitle.Contains(search, StringComparison.OrdinalIgnoreCase);

    /// <summary>"0%", "&lt;1%", "57%", or "100%" only when every line is done.</summary>
    private static string PercentOf(int done, int total) =>
        total == 0 || done == 0 ? "0%"
        : done == total ? "100%"
        : done * 100L < total ? "<1%"
        : (done * 100L / total).ToString(CultureInfo.InvariantCulture) + "%";
}
