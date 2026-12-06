using Vnt.Workflows.Projects;

namespace Vnt.App.ViewModels;

/// <summary>The projects page: a card per project, a search box, and the new project card.</summary>
public sealed partial class ProjectsViewModel : PageViewModel
{
    private readonly NewProjectCardViewModel _newProjectCard = new();
    private List<ProjectCardViewModel> _projects = [];
    private string _subtitle = "";
    private string _search = "";
    private string _projectsDirectory = "";
    private IReadOnlyList<object> _cards = Array.Empty<object>();

    public ProjectsViewModel(AppSession session)
        : base(session)
    {
        NewProject = _newProjectCard.Create;
    }

    /// <summary>
    /// The cards shown: the projects that match the search, then the new project card. A new list each time, not an
    /// ObservableCollection: trimming removes what WinUI needs to follow its changes, and the published app crashes.
    /// </summary>
    public IReadOnlyList<object> Cards
    {
        get => _cards;
        private set => Set(ref _cards, value);
    }

    /// <summary>"8 projects in C:\…\projects".</summary>
    public string Subtitle
    {
        get => _subtitle;
        private set => Set(ref _subtitle, value);
    }

    public RelayCommand NewProject { get; }

    /// <summary>Asks whether to delete a project, given what deleting it does; the page shows the question.</summary>
    public Func<DeletePlan, Task<bool>>? AskToDelete { get; set; }

    public async Task LoadAsync(object? parameter)
    {
        if (parameter is PageMessage message)
        {
            Message = message;
        }

        ProjectList list;
        try
        {
            list = await AppSession.ReadAsync(ct => ProjectWorkflow.ListAsync(Services, ct));
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
            Cards = new List<object> { _newProjectCard };
            return;
        }

        _projectsDirectory = list.ProjectsDirectory;
        _projects = list.Projects.Select(p => new ProjectCardViewModel(p, OpenAsync, DeleteAsync)).ToList();
        Subtitle = _projects.Count switch
        {
            0 => $"No projects yet in {list.ProjectsDirectory}",
            1 => $"1 project in {list.ProjectsDirectory}",
            int count => $"{count} projects in {list.ProjectsDirectory}",
        };
        ShowCards();

        // Progress and titles come in card by card, after the cards show.
        foreach (ProjectCardViewModel card in _projects)
        {
            _ = card.LoadDetailsAsync();
        }
    }

    /// <summary>Shows only the projects whose name, engine, game folder or title contains the text.</summary>
    public void Filter(string search)
    {
        _search = search.Trim();
        ShowCards();
    }

    public override string Describe() => $"{_projects.Count} projects in {_projectsDirectory}";

    private void ShowCards()
    {
        var cards = new List<object>(_projects.Where(p => p.Matches(_search)));
        cards.Add(_newProjectCard);
        Cards = cards;
    }

    private async Task OpenAsync(ProjectCardViewModel card)
    {
        try
        {
            await Session.OpenProjectAsync(card.Name);
            App.Shell.Navigate(AppPage.Overview);
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
    }

    private async Task DeleteAsync(ProjectCardViewModel card)
    {
        try
        {
            if (await ProjectDeletion.RunAsync(Session, card.Name, AskToDelete) is { } outcome)
            {
                await LoadAsync(outcome.Message);
            }
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
    }
}

/// <summary>The dashed card after the projects, which starts a new project.</summary>
public sealed partial class NewProjectCardViewModel
{
    public RelayCommand Create { get; } = new(() => App.Shell.Navigate(AppPage.NewProject));
}
