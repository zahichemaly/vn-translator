using Vnt.Translation;
using Vnt.Workflows;
using Vnt.Workflows.Projects;
using Vnt.Workflows.Translation;

namespace Vnt.App.ViewModels;

/// <summary>
/// The app's settings, shared with <c>vnt.exe</c>: the projects folder (<c>vnt config workspace</c>), the providers' API
/// keys (<c>vnt config api-key</c>), and about.
/// </summary>
public sealed partial class SettingsViewModel : PageViewModel
{
    private const string Repository = "https://github.com/zahichemaly/vn-translator";

    private string _projectsFolder = "";
    private PageMessage? _folderMessage;
    private IReadOnlyList<ApiKeyViewModel> _keys = Array.Empty<ApiKeyViewModel>();

    public SettingsViewModel(AppSession session)
        : base(session)
    {
        ChangeProjectsFolder = new AsyncCommand(ChangeProjectsFolderAsync);
        OpenProjectsFolder = new RelayCommand(() => Ui.OpenFolder(ProjectsFolder), () => Directory.Exists(ProjectsFolder));
        KeysFileText = $"Saved keys are kept in {ApiKeyWorkflow.KeysFile(session.Services)}, encrypted for your Windows account.";
        AboutText = $"Translates Japanese visual novels with an AI model or by hand. It shares its projects and settings with "
            + $"vnt.exe, the command-line tool, in {session.ToolDirectory}.";
        string app = SmokeTest.Version();
        VersionText = ToolFolder.CliVersion(session.ToolDirectory) switch
        {
            null => $"Version {app}. There's no vnt.exe in {session.ToolDirectory}.",
            string cli when cli == app => $"Version {app}, the same as vnt.exe's.",
            string cli => $"Version {app}, but vnt.exe is {cli}: they come from different releases. Unzip one release for both.",
        };
    }

    public string ProjectsFolder
    {
        get => _projectsFolder;
        private set => Set(ref _projectsFolder, value);
    }

    public PageMessage? FolderMessage
    {
        get => _folderMessage;
        private set => Set(ref _folderMessage, value);
    }

    public IReadOnlyList<ApiKeyViewModel> Keys
    {
        get => _keys;
        private set => Set(ref _keys, value);
    }

    public string KeysFileText { get; }

    /// <summary>
    /// The footer: "Version 0.7.0, the same as vnt.exe's.", or what's wrong when the vnt.exe the app shares its projects
    /// with is missing or from another release.
    /// </summary>
    public string VersionText { get; }

    public string AboutText { get; }

    public Uri DocsUri { get; } = new("https://zahichemaly.github.io/vn-translator/");

    public Uri LicenseUri { get; } = new($"{Repository}/blob/main/LICENSE");

    public Uri NoticesUri { get; } = new($"{Repository}/blob/main/THIRD-PARTY-NOTICES.md");

    public AsyncCommand ChangeProjectsFolder { get; }

    public RelayCommand OpenProjectsFolder { get; }

    public async Task LoadAsync()
    {
        try
        {
            ProjectsFolder = (await AppSession.ReadAsync(ct => ProjectWorkflow.ListAsync(Services, ct))).ProjectsDirectory;
            OpenProjectsFolder.Refresh();
            IReadOnlyList<ApiKeyState> states = await AppSession.ReadAsync(_ => Task.FromResult(ApiKeyWorkflow.List(Services)));
            Keys = states.Select(s => new ApiKeyViewModel(Session, s)).ToList();
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
    }

    public override string Describe() =>
        $"projects in {ProjectsFolder}; API keys: {string.Join(", ", Keys.Select(k => $"{k.Name} {k.State.ToLowerInvariant()}"))}; "
        + VersionText;

    private async Task ChangeProjectsFolderAsync()
    {
        if (await App.Shell.PickFolderAsync() is not { } folder)
        {
            return;
        }

        try
        {
            ProjectsFolderChange change = await Session.RunAsync(ct => SettingsWorkflow.SetProjectsFolderAsync(Services, folder, ct));
            ProjectsFolder = change.Folder;
            OpenProjectsFolder.Refresh();
            FolderMessage = change.LeftBehind > 0
                ? PageMessage.Warning(
                    $"Projects are now stored in {change.Folder}. The {(change.LeftBehind == 1 ? "project" : $"{change.LeftBehind} projects")} "
                    + $"in {change.Previous} weren't moved. Move their folders here to keep using them.")
                : PageMessage.Success($"Projects are now stored in {change.Folder}.");
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            FolderMessage = PageMessage.Error(ex);
        }
    }
}

/// <summary>A provider's API key: none, saved, or from an environment variable. Set in a password box, or removed.</summary>
public sealed partial class ApiKeyViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly ITranslationProvider _provider;
    private string _state = "";
    private string _note = "";
    private bool _canRemove;
    private string _newKey = "";
    private PageMessage? _message;

    public ApiKeyViewModel(AppSession session, ApiKeyState state)
    {
        _session = session;
        _provider = state.Provider;
        Name = ModelWorkflow.ShortName(_provider);
        Save = new AsyncCommand(SaveAsync, () => NewKey.Trim().Length > 0);
        Remove = new AsyncCommand(RemoveAsync, () => CanRemove);
        Show(state.Key);
    }

    public string Name { get; }

    /// <summary>"No key", "Saved (…abcd)" or "From ANTHROPIC_API_KEY (…abcd)": only the last 4 characters show.</summary>
    public string State
    {
        get => _state;
        private set => Set(ref _state, value);
    }

    /// <summary>Says when an environment variable is used instead of the saved key.</summary>
    public string Note
    {
        get => _note;
        private set => Set(ref _note, value);
    }

    public bool CanRemove
    {
        get => _canRemove;
        private set => Set(ref _canRemove, value);
    }

    /// <summary>The key being pasted; cleared once it's saved.</summary>
    public string NewKey
    {
        get => _newKey;
        set
        {
            if (Set(ref _newKey, value))
            {
                Save.Refresh();
            }
        }
    }

    public string PasswordBoxName => $"New {Name} API key";

    public PageMessage? Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    public AsyncCommand Save { get; }

    public AsyncCommand Remove { get; }

    private void Show(ApiKey? key)
    {
        State = key switch
        {
            null => "No key",
            { Source: ApiKeySource.Environment } => $"From {key.Variable} ({key.Masked})",
            _ => $"Saved ({key.Masked})",
        };
        bool saved;
        try
        {
            saved = _session.Services.Keys.Saved().ContainsKey(_provider.Id);
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            saved = false;
        }

        CanRemove = saved;
        string? variable = ApiKeyWorkflow.OverridingVariable(_session.Services, _provider);
        Note = variable is null ? ""
            : saved ? $"{variable} is set, so it's used instead of the saved key until you remove the variable."
            : $"{variable} is set, so it's used until you remove it.";
        Remove.Refresh();
    }

    private async Task SaveAsync()
    {
        string key = NewKey;
        try
        {
            await _session.RunAsync(_ => Task.FromResult(ApiKeyWorkflow.Save(_session.Services, _provider, key)));
            NewKey = "";
            Show(ApiKeyWorkflow.Find(_session.Services, _provider, null));
            Message = PageMessage.Success($"Saved the {Name} API key.");
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
    }

    private async Task RemoveAsync()
    {
        try
        {
            bool removed = await _session.RunAsync(_ => Task.FromResult(ApiKeyWorkflow.Remove(_session.Services, _provider)));
            Show(ApiKeyWorkflow.Find(_session.Services, _provider, null));
            Message = PageMessage.Success(removed ? $"Removed the saved {Name} API key." : $"No {Name} API key was saved.");
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
    }
}
