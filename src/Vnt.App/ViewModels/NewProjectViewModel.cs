using Microsoft.UI.Xaml.Controls;
using Vnt.Core.Projects;
using Vnt.Workflows.Projects;

namespace Vnt.App.ViewModels;

/// <summary>
/// The new project page, <c>vnt init</c>: the game folder, its engine recognized at once, and the project's name,
/// filled in from the folder and cleaned as it's typed. A game that already has a project offers to open it.
/// </summary>
public sealed partial class NewProjectViewModel : PageViewModel
{
    private string _folder = "";
    private bool _isFolderChosen;
    private bool _isChecking;
    private InitPlan? _plan;
    private int _folderCheck;
    private string _engineTitle = "";
    private string _engineDetail = "";
    private PageMessage? _folderMessage;
    private PageMessage? _folderWarning;
    private string _existingText = "";
    private string _name = "";
    private string _nameNote = "";
    private string _nameProblem = "";
    private int _nameCheck;
    private string _projectsDirectory = "";

    public NewProjectViewModel(AppSession session)
        : base(session)
    {
        Browse = new AsyncCommand(BrowseAsync);
        Create = new AsyncCommand(CreateAsync, () => CanCreate);
        ShowProjects = new RelayCommand(() => App.Shell.GoBackOr(AppPage.Projects));
        List<string> engines = session.Services.Engines.Engines.Select(e => e.DisplayName).ToList();
        EnginesText = $"vnt works with {string.Join(", ", engines.SkipLast(1))}{(engines.Count > 1 ? " and " : "")}{engines[^1]} games.";
    }

    /// <summary>"vnt works with KiriKiri 2 and Shiina Rio games."</summary>
    public string EnginesText { get; }

    /// <summary>The game folder, as typed or picked.</summary>
    public string Folder
    {
        get => _folder;
        set => Set(ref _folder, value);
    }

    /// <summary>A folder was picked or dropped; until then, the page shows where to drop one.</summary>
    public bool IsFolderChosen
    {
        get => _isFolderChosen;
        private set => Set(ref _isFolderChosen, value);
    }

    public bool IsChecking
    {
        get => _isChecking;
        private set => Set(ref _isChecking, value);
    }

    /// <summary>"KiriKiri 2 game", once the engine is recognized.</summary>
    public string EngineTitle
    {
        get => _engineTitle;
        private set => Set(ref _engineTitle, value);
    }

    /// <summary>"2 archives: data.xp3 and patch.xp3."</summary>
    public string EngineDetail
    {
        get => _engineDetail;
        private set => Set(ref _engineDetail, value);
    }

    public bool HasEngine => EngineTitle.Length > 0;

    /// <summary>Why the folder can't be used: not found, or not a game vnt supports.</summary>
    public PageMessage? FolderMessage
    {
        get => _folderMessage;
        private set => Set(ref _folderMessage, value);
    }

    /// <summary>The engine's warning about the folder, such as a game that reads its files from another folder.</summary>
    public PageMessage? FolderWarning
    {
        get => _folderWarning;
        private set => Set(ref _folderWarning, value);
    }

    /// <summary>Says which project the game already has; empty when it has none.</summary>
    public string ExistingText
    {
        get => _existingText;
        private set => Set(ref _existingText, value);
    }

    public bool HasExisting => ExistingText.Length > 0;

    public bool CanEditName => _plan is { Existing: null };

    public string Name
    {
        get => _name;
        set
        {
            if (Set(ref _name, value))
            {
                _ = CheckNameAsync();
            }
        }
    }

    /// <summary>Where the project will be saved.</summary>
    public string NameNote
    {
        get => _nameNote;
        private set => Set(ref _nameNote, value);
    }

    /// <summary>Why the name can't be used: another project has it.</summary>
    public string NameProblem
    {
        get => _nameProblem;
        private set => Set(ref _nameProblem, value);
    }

    public string CreateText => HasExisting ? "Open project" : "Create project";

    public AsyncCommand Browse { get; }

    public AsyncCommand Create { get; }

    public RelayCommand ShowProjects { get; }

    private bool CanCreate =>
        _plan is { } plan && !IsChecking && (plan.Existing is not null || (Name.Trim().Length > 0 && NameProblem.Length == 0));

    /// <summary>The characters a folder name can't have, replaced as they're typed.</summary>
    public static string CleanAsTyped(string text) => ProjectNames.ReplaceInvalidChars(text);

    public async Task LoadAsync(object? parameter)
    {
        try
        {
            _projectsDirectory = (await AppSession.ReadAsync(ct => ProjectWorkflow.ListAsync(Services, ct))).ProjectsDirectory;
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }

        if (parameter is string folder && folder.Length > 0)
        {
            await CheckFolderAsync(folder);
        }
    }

    /// <summary>Uses a folder picked, dropped or typed, and recognizes its engine.</summary>
    public void UseFolder(string folder) => _ = CheckFolderAsync(folder);

    public override string Describe() => _plan is { } plan
        ? $"{plan.GameDirectory}: {(plan.Existing is { } existing ? $"the project {existing.Name}" : EngineTitle)}"
        : "no folder chosen";

    private async Task BrowseAsync()
    {
        if (await App.Shell.PickFolderAsync() is { } folder)
        {
            await CheckFolderAsync(folder);
        }
    }

    private async Task CheckFolderAsync(string typed)
    {
        int check = ++_folderCheck;
        string folder = typed.Trim().Trim('"');
        Folder = folder;
        IsFolderChosen = true;
        IsChecking = true;
        _plan = null;
        ShowPlan(null);
        try
        {
            InitPlan plan = await AppSession.ReadAsync(ct => InitWorkflow.PlanAsync(Services, folder, ct));
            if (check == _folderCheck)
            {
                _plan = plan;
                Folder = plan.GameDirectory;
                ShowPlan(plan);
            }
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            if (check == _folderCheck)
            {
                FolderMessage = PageMessage.Error(ex);
            }
        }
        finally
        {
            if (check == _folderCheck)
            {
                IsChecking = false;
                Create.Refresh();
            }
        }
    }

    private void ShowPlan(InitPlan? plan)
    {
        FolderMessage = null;
        FolderWarning = plan?.FolderWarning is { } warning ? PageMessage.Warning(warning) : null;
        EngineTitle = plan is { Existing: null, Engine: { } engine } ? $"{engine.DisplayName} game" : "";
        EngineDetail = plan is { Existing: null } ? Archives(plan.Archives) : "";
        ExistingText = plan?.Existing is { } existing
            ? $"This game already has a project, {existing.Name}. Open it to carry on where you left off."
            : "";
        OnPropertyChanged(nameof(HasEngine));
        OnPropertyChanged(nameof(HasExisting));
        OnPropertyChanged(nameof(CanEditName));
        OnPropertyChanged(nameof(CreateText));
        if (plan is not null)
        {
            Set(ref _name, plan.SuggestedName, nameof(Name));
            _ = CheckNameAsync();
        }
    }

    private async Task CheckNameAsync()
    {
        int check = ++_nameCheck;
        string typed = Name;
        if (_plan is not { Existing: null } || typed.Trim().Length == 0)
        {
            NameNote = _plan?.Existing is { } existing ? $"The project is in {existing.Root}." : "";
            NameProblem = "";
            Create.Refresh();
            return;
        }

        try
        {
            ProjectNameCheck result = await AppSession.ReadAsync(ct => InitWorkflow.CheckNameAsync(Services, typed, ct));
            if (check != _nameCheck)
            {
                return;
            }

            NameProblem = result.Taken ? $"Another project is already named {result.Name}. Choose another name." : "";
            NameNote = result.Taken
                ? ""
                : $"Filled in from the folder's name and cleaned as you type. The project is saved in {Path.Combine(_projectsDirectory, result.Name)}.";
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            NameProblem = ex.Message;
        }

        Create.Refresh();
    }

    private async Task CreateAsync()
    {
        if (_plan is not { } plan)
        {
            return;
        }

        try
        {
            string? name = plan.Existing is null ? Name : null;
            InitResult result = await Session.RunAsync(ct => InitWorkflow.RunAsync(Services, plan, name, ct));
            Session.Show(result.Project);
            App.Shell.Navigate(AppPage.Overview, Created(result), replaceCurrent: true);
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
    }

    /// <summary>What creating did, shown on the overview: the project, the folder warning, and the word wrap found.</summary>
    private static PageMessage Created(InitResult result)
    {
        var text = new List<string>
        {
            result.AlreadyExisted
                ? $"{result.Project.Name} already existed for this game. It's now the active project, for vnt.exe too."
                : $"Created {result.Project.Name}. It's now the active project, for vnt.exe too.",
        };
        bool warn = false;
        if (result.FolderWarning is { } folderWarning)
        {
            text.Add(folderWarning);
            warn = true;
        }

        if (result.Wrap is { } wrap)
        {
            if (wrap.Problem is { } problem)
            {
                text.Add($"Word wrap couldn't be detected: {problem}");
                warn = true;
            }
            else
            {
                text.Add(wrap.Settings is { } settings
                    ? $"Word wrap was detected from the game: {settings.Describe()}."
                    : "Word wrap wasn't detected; it can be set up in the project settings.");
            }
        }

        return new PageMessage(
            warn ? InfoBarSeverity.Warning : result.AlreadyExisted ? InfoBarSeverity.Informational : InfoBarSeverity.Success,
            string.Join(" ", text));
    }

    /// <summary>"2 archives: data.xp3 and patch.xp3." Long lists end with how many more there are.</summary>
    private static string Archives(IReadOnlyList<string> archives)
    {
        const int Shown = 8;
        if (archives.Count == 0)
        {
            return "No archives were found in the folder.";
        }

        List<string> names = archives.Take(Shown).ToList();
        string list = archives.Count > Shown
            ? $"{string.Join(", ", names)} and {archives.Count - Shown} more"
            : names.Count == 1 ? names[0] : $"{string.Join(", ", names.SkipLast(1))} and {names[^1]}";
        return archives.Count == 1 ? $"1 archive: {list}." : $"{archives.Count} archives: {list}.";
    }
}
