using System.Globalization;
using Microsoft.UI.Xaml.Controls;
using Vnt.Core;
using Vnt.Core.Projects;
using Vnt.Core.Text;
using Vnt.Translation;
using Vnt.Workflows.Projects;
using Vnt.Workflows.Translation;

namespace Vnt.App.ViewModels;

/// <summary>
/// The open project's settings, as <c>vnt config</c> changes them: the game folder, word wrap, and the AI model.
/// </summary>
public sealed partial class ProjectSettingsViewModel : PageViewModel
{
    private Project? _project;

    // The game folder.
    private string _gameFolder = "";
    private PageMessage? _gameMessage;

    // Word wrap.
    private string _wrapDescription = "";
    private string _wrapNote = "";
    private bool _isWrapOn;
    private string _widthHeader = "Text width";
    private double _wrapWidth = double.NaN;
    private double _minScale = 100;
    private PageMessage? _wrapMessage;

    // The model.
    private string _currentModel = "";
    private int _providerIndex = -1;
    private string _serverAddress = "";
    private double _contextTokens = ModelWorkflow.DefaultLocalContextTokens;
    private PageMessage? _keyMessage;
    private ModelMenu? _menu;
    private IReadOnlyList<ModelRowViewModel> _models = Array.Empty<ModelRowViewModel>();
    private object? _selectedModel;
    private bool? _showAllModels = false;
    private string _typedModel = "";
    private PageMessage? _modelMessage;

    // Deleting the project.
    private PageMessage? _deleteMessage;

    public ProjectSettingsViewModel(AppSession session)
        : base(session)
    {
        Providers = session.Services.Providers.Providers;
        ProviderNames = Providers.Select(p => p.DisplayName).ToList();
        ChangeGameFolder = new AsyncCommand(ChangeGameFolderAsync, () => _project is not null);
        OpenGameFolder = new RelayCommand(() => Ui.OpenFolder(GameFolder), () => Directory.Exists(GameFolder));
        DetectWrap = new AsyncCommand(DetectWrapAsync, () => _project is not null);
        TurnWrapOff = new AsyncCommand(TurnWrapOffAsync, () => IsWrapOn);
        SaveWrap = new AsyncCommand(SaveWrapAsync, () => IsWrapOn);
        LoadModels = new AsyncCommand(LoadModelsAsync, () => _project is not null && ProviderIndex >= 0);
        SaveModel = new AsyncCommand(SaveModelAsync, () => _project is not null && ProviderIndex >= 0);
        DeleteProject = new AsyncCommand(DeleteProjectAsync, () => _project is not null);
    }

    /// <summary>Asks whether to delete the project, given what deleting it does; the page shows the question.</summary>
    public Func<DeletePlan, Task<bool>>? AskToDelete { get; set; }

    public PageMessage? DeleteMessage
    {
        get => _deleteMessage;
        private set => Set(ref _deleteMessage, value);
    }

    public string GameFolder
    {
        get => _gameFolder;
        private set => Set(ref _gameFolder, value);
    }

    public PageMessage? GameMessage
    {
        get => _gameMessage;
        private set => Set(ref _gameMessage, value);
    }

    /// <summary>"612 px with font8_24.tft at 24 px (pitch 0), up to 3 lines."</summary>
    public string WrapDescription
    {
        get => _wrapDescription;
        private set => Set(ref _wrapDescription, value);
    }

    /// <summary>Whether the width was checked in the game.</summary>
    public string WrapNote
    {
        get => _wrapNote;
        private set => Set(ref _wrapNote, value);
    }

    public bool IsWrapOn
    {
        get => _isWrapOn;
        private set => Set(ref _isWrapOn, value);
    }

    /// <summary>"Text width, in pixels" or "Text width, in columns".</summary>
    public string WidthHeader
    {
        get => _widthHeader;
        private set => Set(ref _widthHeader, value);
    }

    public double WrapWidth
    {
        get => _wrapWidth;
        set => Set(ref _wrapWidth, value);
    }

    public double MinScale
    {
        get => _minScale;
        set => Set(ref _minScale, value);
    }

    public double SmallestScale => TextFitter.SmallestScale;

    public PageMessage? WrapMessage
    {
        get => _wrapMessage;
        private set => Set(ref _wrapMessage, value);
    }

    /// <summary>The model chosen now, with its price.</summary>
    public string CurrentModel
    {
        get => _currentModel;
        private set => Set(ref _currentModel, value);
    }

    public IReadOnlyList<ITranslationProvider> Providers { get; }

    public List<string> ProviderNames { get; }

    public int ProviderIndex
    {
        get => _providerIndex;
        set
        {
            if (Set(ref _providerIndex, value))
            {
                ProviderChanged();
            }
        }
    }

    public bool IsLocal => Provider?.IsLocal == true;

    /// <summary>A local server's address, such as http://localhost:1234/v1.</summary>
    public string ServerAddress
    {
        get => _serverAddress;
        set => Set(ref _serverAddress, value);
    }

    /// <summary>A local model's context size in tokens.</summary>
    public double ContextTokens
    {
        get => _contextTokens;
        set => Set(ref _contextTokens, value);
    }

    /// <summary>The provider has no API key yet.</summary>
    public PageMessage? KeyMessage
    {
        get => _keyMessage;
        private set => Set(ref _keyMessage, value);
    }

    /// <summary>What getting the list sends where.</summary>
    public string ModelsNote => Provider is not { } provider ? ""
        : provider.IsLocal ? "Asks the server for the models it has loaded. Nothing leaves this computer."
        : $"Asks {ModelWorkflow.ShortName(provider)} for the models your API key can use. Only the key is sent.";

    public IReadOnlyList<ModelRowViewModel> Models
    {
        get => _models;
        private set => Set(ref _models, value);
    }

    public bool HasModels => Models.Count > 0;

    /// <summary>The model picked in the list; typing an ID instead clears it.</summary>
    public object? SelectedModel
    {
        get => _selectedModel;
        set
        {
            if (Set(ref _selectedModel, value) && value is ModelRowViewModel row)
            {
                TypedModel = "";
                if (IsLocal && row.Choice.ContextTokens is { } tokens)
                {
                    ContextTokens = tokens;
                }
            }
        }
    }

    public bool? ShowAllModels
    {
        get => _showAllModels;
        set
        {
            if (Set(ref _showAllModels, value))
            {
                ShowModels();
            }
        }
    }

    public bool HasHiddenModels => _menu?.HasHidden == true;

    public string ShowAllText => $"Show all {_menu?.All.Count ?? 0} models, including ones that can't translate";

    /// <summary>A model's ID typed by hand, for one the list doesn't have; picking one in the list clears it.</summary>
    public string TypedModel
    {
        get => _typedModel;
        set
        {
            if (Set(ref _typedModel, value) && value.Length > 0)
            {
                SelectedModel = null;
            }
        }
    }

    public PageMessage? ModelMessage
    {
        get => _modelMessage;
        private set => Set(ref _modelMessage, value);
    }

    public AsyncCommand ChangeGameFolder { get; }

    public RelayCommand OpenGameFolder { get; }

    public AsyncCommand DetectWrap { get; }

    public AsyncCommand TurnWrapOff { get; }

    public AsyncCommand SaveWrap { get; }

    public AsyncCommand LoadModels { get; }

    public AsyncCommand SaveModel { get; }

    public AsyncCommand DeleteProject { get; }

    private ITranslationProvider? Provider => ProviderIndex >= 0 && ProviderIndex < Providers.Count ? Providers[ProviderIndex] : null;

    public async Task LoadAsync()
    {
        try
        {
            _project = await Session.ReloadProjectAsync();
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
            return;
        }

        ShowGameFolder();
        ShowWrap(_project.Config.Wrap);
        ShowModel(_project.Config.Translation);
        string? providerId = _project.Config.Translation?.Provider;
        int index = providerId is null ? 0 : Providers.ToList().FindIndex(p => string.Equals(p.Id, providerId, StringComparison.OrdinalIgnoreCase));
        ProviderIndex = Math.Max(index, 0);
        ContextTokens = _project.Config.Translation?.ModelInfo?.ContextTokens ?? ModelWorkflow.DefaultLocalContextTokens;
        foreach (AsyncCommand command in new[] { ChangeGameFolder, DetectWrap, LoadModels, SaveModel, DeleteProject })
        {
            command.Refresh();
        }
    }

    private async Task DeleteProjectAsync()
    {
        if (_project is not { } project)
        {
            return;
        }

        try
        {
            if (await ProjectDeletion.RunAsync(Session, project.Name, AskToDelete) is not { } outcome)
            {
                return;
            }

            if (outcome.Deleted)
            {
                // Back doesn't return to the deleted project's settings.
                App.Shell.Navigate(AppPage.Projects, outcome.Message, replaceCurrent: true);
            }
            else
            {
                DeleteMessage = outcome.Message;
            }
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            DeleteMessage = PageMessage.Error(ex);
        }
    }

    public override string Describe() => _project is { } project
        ? $"{project.Name}: word wrap {(project.Config.Wrap?.Mode ?? WrapMode.Off).ToString().ToLowerInvariant()}, {CurrentModel}"
        : "not loaded";

    private void ShowGameFolder()
    {
        GameFolder = _project!.Config.GameDirectory;
        if (!Directory.Exists(GameFolder) && GameMessage is null)
        {
            GameMessage = PageMessage.Warning("The game folder wasn't found. If the game moved, choose its new folder.");
        }

        OpenGameFolder.Refresh();
    }

    private async Task ChangeGameFolderAsync()
    {
        if (_project is not { } project || await App.Shell.PickFolderAsync() is not { } folder)
        {
            return;
        }

        try
        {
            string? warning = await Session.RunAsync(ct => SettingsWorkflow.SetGameFolderAsync(Services, project, folder, ct));
            GameMessage = null;
            ShowGameFolder();
            GameMessage = warning is null ? PageMessage.Success($"The game folder is now {project.Config.GameDirectory}.") : PageMessage.Warning(warning);
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            GameMessage = PageMessage.Error(ex);
        }
    }

    private void ShowWrap(WrapSettings? wrap)
    {
        IsWrapOn = wrap is { Mode: not WrapMode.Off };
        WrapDescription = wrap switch
        {
            null => "Not set up: no settings were detected from the game.",
            { Mode: WrapMode.Off } => "Off: lines are left as the translation breaks them.",
            _ => wrap.Describe() + ".",
        };
        WrapNote = wrap switch
        {
            { Mode: WrapMode.Off } or null => "Detect the settings again to turn word wrap on.",
            { Calibrated: true } => "The width was checked in the game.",
            _ => "Detected from the game; the width hasn't been checked in the game yet.",
        };
        WidthHeader = wrap?.Mode == WrapMode.Fixed ? "Text width, in columns" : "Text width, in pixels";
        WrapWidth = wrap is { Mode: not WrapMode.Off } ? wrap.Width : double.NaN;
        MinScale = wrap?.MinScale ?? 100;
        TurnWrapOff.Refresh();
        SaveWrap.Refresh();
    }

    private async Task DetectWrapAsync()
    {
        if (_project is not { } project)
        {
            return;
        }

        try
        {
            WrapSetup setup = await Session.RunAsync(ct => SettingsWorkflow.DetectWrapAsync(Services, project, ct));
            ShowWrap(project.Config.Wrap);
            WrapMessage = setup switch
            {
                { Problem: { } problem } => PageMessage.Warning($"Word wrap couldn't be detected: {problem}"),
                { Settings: { } settings } => PageMessage.Success($"Detected from the game: {settings.Describe()}."),
                _ => PageMessage.Warning("No word-wrap settings were found in the game. The settings stay as they were."),
            };
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            WrapMessage = PageMessage.Error(ex);
        }
    }

    private async Task TurnWrapOffAsync()
    {
        if (_project is not { } project)
        {
            return;
        }

        try
        {
            await Session.RunAsync(ct => SettingsWorkflow.TurnWrapOffAsync(project, ct));
            ShowWrap(project.Config.Wrap);
            WrapMessage = PageMessage.Success("Word wrap is off. The other settings are kept for when it's detected again.");
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            WrapMessage = PageMessage.Error(ex);
        }
    }

    private async Task SaveWrapAsync()
    {
        if (_project is not { Config.Wrap: { } wrap } project)
        {
            return;
        }

        bool widthChanged = !double.IsNaN(WrapWidth) && WrapWidth != wrap.Width;
        bool scaleChanged = !double.IsNaN(MinScale) && (int)Math.Round(MinScale) != wrap.MinScale;
        if (!widthChanged && !scaleChanged)
        {
            WrapMessage = PageMessage.Info("Nothing to save: the width and smallest size are as they were.");
            return;
        }

        double width = 0;
        int scale = 0;
        string? error = null;
        bool valid = (!widthChanged || SettingsWorkflow.TryParseWrapWidth(WrapWidth.ToString(CultureInfo.InvariantCulture), out width, out error))
            && (!scaleChanged || SettingsWorkflow.TryParseWrapMinScale(Math.Round(MinScale).ToString(CultureInfo.InvariantCulture), out scale, out error));
        if (!valid)
        {
            WrapMessage = PageMessage.Error(new VntException(error ?? "The value isn't valid."));
            return;
        }

        try
        {
            WrapSettings saved = await Session.RunAsync(async ct =>
            {
                if (widthChanged)
                {
                    await SettingsWorkflow.SetWrapWidthAsync(project, width, ct);
                }

                if (scaleChanged)
                {
                    await SettingsWorkflow.SetWrapMinScaleAsync(project, scale, ct);
                }

                return project.Config.Wrap!;
            });
            ShowWrap(saved);
            WrapMessage = PageMessage.Success($"Saved: {saved.Describe()}.");
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            WrapMessage = PageMessage.Error(ex);
        }
    }

    private void ShowModel(TranslationSettings? settings)
    {
        if (settings is not { Provider: not null, Model: not null })
        {
            CurrentModel = "No model chosen yet.";
            return;
        }

        string name = settings.ModelInfo?.DisplayName is { } display && display != settings.Model ? $"{display} ({settings.Model})" : settings.Model;
        string provider = Session.Services.Providers.Find(settings.Provider) is { } found ? ModelWorkflow.ShortName(found) : settings.Provider;
        CurrentModel = settings.Provider == "local"
            ? $"Now: {name}, on the local server at {settings.BaseUrl}. Free."
            : $"Now: {name}, from {provider}. {Capitalized(PriceTable.Describe(settings.Prices))}.";
    }

    private void ProviderChanged()
    {
        _menu = null;
        Models = Array.Empty<ModelRowViewModel>();
        SelectedModel = null;
        ModelMessage = null;
        if (Provider is { } provider && _project is { } project)
        {
            ServerAddress = provider.IsLocal ? ModelWorkflow.SuggestedBaseUrl(project, provider) : "";
            try
            {
                KeyMessage = provider.ApiKeyVariable is not null && ApiKeyWorkflow.Find(Services, provider, project.Config.Translation) is null
                    ? PageMessage.Error(ApiKeyWorkflow.Missing(provider), InfoBarSeverity.Warning)
                    : null;
            }
            catch (Exception ex) when (PageMessage.IsExpected(ex))
            {
                KeyMessage = PageMessage.Error(ex, InfoBarSeverity.Warning);
            }
        }

        OnPropertyChanged(nameof(IsLocal));
        OnPropertyChanged(nameof(ModelsNote));
        OnPropertyChanged(nameof(HasModels));
        OnPropertyChanged(nameof(HasHiddenModels));
        LoadModels.Refresh();
        SaveModel.Refresh();
    }

    private async Task LoadModelsAsync()
    {
        if (Provider is not { } provider || _project is not { } project)
        {
            return;
        }

        ModelMessage = null;
        try
        {
            ApiKey? key = await AppSession.ReadAsync(_ => Task.FromResult(ApiKeyWorkflow.Find(Services, provider, project.Config.Translation)));
            if (provider.ApiKeyVariable is not null && key is null)
            {
                KeyMessage = PageMessage.Error(ApiKeyWorkflow.Missing(provider), InfoBarSeverity.Warning);
                return;
            }

            string? baseUrl = provider.IsLocal ? ServerAddress.Trim() : null;
            IReadOnlyList<ModelChoice> models = await AppSession.ReadAsync(ct => ModelWorkflow.ListModelsAsync(provider, baseUrl, key, ct));
            _menu = ModelWorkflow.Menu(models);
            ShowModels();
            if (models.Count == 0)
            {
                ModelMessage = PageMessage.Warning("The list is empty. Type the model's ID instead.");
            }
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            ModelMessage = new PageMessage(InfoBarSeverity.Error, $"Couldn't get the list of models: {ex.Message}");
        }
    }

    private void ShowModels()
    {
        IReadOnlyList<ModelChoice> shown = _menu is null ? Array.Empty<ModelChoice>() : ShowAllModels == true ? _menu.All : _menu.Translating;
        bool local = IsLocal;
        Models = shown.Select(m => new ModelRowViewModel(m, local)).ToList();
        string? current = _project?.Config.Translation?.Model;
        SelectedModel = Models.FirstOrDefault(m => string.Equals(m.Choice.Id, current, StringComparison.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(HasModels));
        OnPropertyChanged(nameof(HasHiddenModels));
        OnPropertyChanged(nameof(ShowAllText));
    }

    private async Task SaveModelAsync()
    {
        if (Provider is not { } provider || _project is not { } project)
        {
            return;
        }

        ModelChoice? picked = (SelectedModel as ModelRowViewModel)?.Choice;
        string typed = TypedModel.Trim();
        if (picked is null && typed.Length == 0)
        {
            ModelMessage = PageMessage.Warning("Pick a model in the list, or type its ID.");
            return;
        }

        int? contextTokens = null;
        if (provider.IsLocal)
        {
            if (double.IsNaN(ContextTokens) || ContextTokens < 1)
            {
                ModelMessage = PageMessage.Warning("Type the model's context size in tokens, such as 8192.");
                return;
            }

            contextTokens = (int)Math.Round(ContextTokens);
        }

        string? baseUrl = provider.IsLocal ? ServerAddress.Trim() : null;
        try
        {
            (TranslationSettings saved, string? warning) = await Session.RunAsync(async ct =>
            {
                ModelCheck check = picked is not null
                    ? new ModelCheck(picked, null)
                    : await ModelWorkflow.CheckAsync(Services, project, provider, baseUrl, typed, ct);
                return (await ModelWorkflow.SaveAsync(project, provider, baseUrl, check.Choice, contextTokens, ct), check.Warning);
            });
            ShowModel(saved);
            ModelMessage = warning is null
                ? PageMessage.Success($"Saved: {saved.ModelInfo?.DisplayName ?? saved.Model}.")
                : PageMessage.Warning(warning);
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            ModelMessage = PageMessage.Error(ex);
        }
    }

    private static string Capitalized(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}

/// <summary>A model in the provider's list: its name, ID, context size and price.</summary>
public sealed partial class ModelRowViewModel
{
    public ModelRowViewModel(ModelChoice choice, bool local)
    {
        Choice = choice;
        Name = choice.DisplayName ?? choice.Id;
        Id = choice.DisplayName is { } display && display != choice.Id ? choice.Id : "";
        Context = choice.ContextTokens is { } tokens ? $"{ModelWorkflow.FormatTokens(tokens)} context" : "";
        Price = local ? "" : PriceTable.Describe(PriceTable.Find(choice.Id));
    }

    public ModelChoice Choice { get; }

    public string Name { get; }

    /// <summary>The ID, when it differs from the name.</summary>
    public string Id { get; }

    /// <summary>"200K context".</summary>
    public string Context { get; }

    /// <summary>"$3 / $15 per million tokens (input / output)", or "price unknown".</summary>
    public string Price { get; }
}
