using Vnt.Core.Projects;
using Vnt.Translation;
using Vnt.Translation.Context;
using Vnt.Workflows.Context;

namespace Vnt.App.ViewModels;

/// <summary>
/// Game context (<c>vnt context search</c> and <c>fetch</c>): the game's story and characters from VNDB, which go into
/// every request to the AI model. Only the title or the ID is sent to VNDB, and only when asked.
/// </summary>
public sealed partial class GameContextViewModel : PageViewModel
{
    private Project? _project;
    private string _current = "";
    private string _searchText = "";
    private bool _isWorking;
    private IReadOnlyList<VndbResultViewModel> _results = Array.Empty<VndbResultViewModel>();
    private PageMessage? _searchMessage;
    private PageMessage? _fetchMessage;
    private bool _hasStory;
    private bool _hasCharacters;
    private bool _justFetched;

    public GameContextViewModel(AppSession session)
        : base(session)
    {
        Search = new AsyncCommand(SearchAsync, () => !IsWorking && _project is not null && SearchText.Trim().Length > 0);
        OpenStory = new RelayCommand(() => App.Shell.Navigate(AppPage.Brief, new BriefTarget(Workflows.Editing.ProjectTextFile.Story)));
        OpenCharacters = new RelayCommand(() => App.Shell.Navigate(AppPage.Brief, new BriefTarget(Workflows.Editing.ProjectTextFile.Characters)));
        OpenContextFolder = new RelayCommand(
            () => Ui.OpenFolder(ContextFolder()),
            () => _project is not null && Directory.Exists(ContextFolder()));
        ShowTranslate = new RelayCommand(() => App.Shell.Navigate(AppPage.Translate));
    }

    /// <summary>
    /// Asks whether to replace the project's own story.md and characters.md: true to replace them, false to keep
    /// them (the speaker names are still filled), null to fetch nothing.
    /// </summary>
    public Func<Task<bool?>>? AskToReplace { get; set; }

    /// <summary>"BLOODY RONDO (2007, 3rdEye), from VNDB", "Written by hand", "None yet".</summary>
    public string Current
    {
        get => _current;
        private set => Set(ref _current, value);
    }

    /// <summary>A title, or a VNDB ID such as v17 or its link.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value))
            {
                Search.Refresh();
            }
        }
    }

    public bool IsWorking
    {
        get => _isWorking;
        private set
        {
            if (Set(ref _isWorking, value))
            {
                Search.Refresh();
                foreach (VndbResultViewModel result in Results)
                {
                    result.Use.Refresh();
                }
            }
        }
    }

    public IReadOnlyList<VndbResultViewModel> Results
    {
        get => _results;
        private set => Set(ref _results, value);
    }

    /// <summary>VNDB found nothing, or couldn't be reached.</summary>
    public PageMessage? SearchMessage
    {
        get => _searchMessage;
        private set => Set(ref _searchMessage, value);
    }

    /// <summary>What the fetch wrote, and the speaker names it filled.</summary>
    public PageMessage? FetchMessage
    {
        get => _fetchMessage;
        private set => Set(ref _fetchMessage, value);
    }

    public bool HasStory
    {
        get => _hasStory;
        private set
        {
            if (Set(ref _hasStory, value))
            {
                OpenStory.Refresh();
            }
        }
    }

    public bool HasCharacters
    {
        get => _hasCharacters;
        private set
        {
            if (Set(ref _hasCharacters, value))
            {
                OpenCharacters.Refresh();
            }
        }
    }

    /// <summary>The next step's button is the accent one once the context is fetched.</summary>
    public bool JustFetched
    {
        get => _justFetched;
        private set => Set(ref _justFetched, value);
    }

    public AsyncCommand Search { get; }

    public RelayCommand OpenStory { get; }

    public RelayCommand OpenCharacters { get; }

    public RelayCommand OpenContextFolder { get; }

    public RelayCommand ShowTranslate { get; }

    public async Task LoadAsync()
    {
        try
        {
            _project = await Session.ReloadProjectAsync();
            await ShowCurrentAsync();
            if (SearchText.Length == 0)
            {
                SearchText = ContextWorkflow.DefaultTitle(_project);
            }
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }

        Search.Refresh();
        OpenContextFolder.Refresh();
    }

    public override string Describe() => $"{Current}; story.md {(HasStory ? "written" : "missing")}";

    private async Task ShowCurrentAsync()
    {
        Project project = _project!;
        VndbGame? game = await AppSession.ReadAsync(ct => ContextWorkflow.LoadGameAsync(project, ct));
        HasStory = File.Exists(ContextFile(PromptInputs.StoryFile));
        HasCharacters = File.Exists(ContextFile(PromptInputs.CharactersFile));
        if (game is null)
        {
            Current = HasStory || HasCharacters
                ? "Written by hand. Fetching from VNDB asks before replacing it."
                : "None yet. Search VNDB for the game, or write context/story.md and context/characters.md by hand.";
            return;
        }

        string year = game.Released is { Length: >= 4 } released ? released[..4] : "";
        string about = string.Join(", ", new[] { year, string.Join(", ", game.Developers) }.Where(s => s.Length > 0));
        Current = $"{game.Title}{(about.Length > 0 ? $" ({about})" : "")}, from VNDB ({game.Id}).";
    }

    /// <summary>Searches VNDB for the title, or fetches the game when an ID is typed.</summary>
    private async Task SearchAsync()
    {
        string text = SearchText.Trim();
        if (VndbClient.NormalizeId(text) is { } id)
        {
            await FetchAsync(id);
            return;
        }

        IsWorking = true;
        SearchMessage = null;
        FetchMessage = null;
        try
        {
            IReadOnlyList<VndbEntry> entries = await AppSession.ReadAsync(ct => ContextWorkflow.SearchAsync(Services, text, ct));
            Results = entries.Select(e => new VndbResultViewModel(e, FetchAsync, () => !IsWorking)).ToList();
            if (entries.Count == 0)
            {
                SearchMessage = PageMessage.Info($"VNDB found nothing for \"{text}\". Try another title, the Japanese one, or the game's VNDB ID.");
            }
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Results = Array.Empty<VndbResultViewModel>();
            SearchMessage = PageMessage.Error(ex);
        }
        finally
        {
            IsWorking = false;
        }
    }

    /// <summary>Fetches the game, asks before replacing the project's own files, and saves.</summary>
    private async Task FetchAsync(string id)
    {
        Project project = _project!;
        IsWorking = true;
        SearchMessage = null;
        FetchMessage = null;
        try
        {
            VndbFetch fetch = await AppSession.ReadAsync(ct => ContextWorkflow.FetchAsync(Services, id, ct));
            bool replace = true;
            if (ContextWorkflow.HasContextFiles(project))
            {
                if (AskToReplace is null || await AskToReplace() is not { } answer)
                {
                    return;
                }

                replace = answer;
            }

            ContextSaved saved = await Session.RunAsync(ct => ContextWorkflow.SaveAsync(project, fetch, replace, ct));
            _project = await Session.ReloadProjectAsync();
            await ShowCurrentAsync();
            FetchMessage = PageMessage.Success(PipelineText.Lines(Fetched(fetch, saved)));
            JustFetched = true;
            OpenContextFolder.Refresh();
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            FetchMessage = PageMessage.Error(ex);
        }
        finally
        {
            IsWorking = false;
        }
    }

    /// <summary>What a fetch did, as <c>vnt context fetch</c> says it.</summary>
    private static IEnumerable<string> Fetched(VndbFetch fetch, ContextSaved saved)
    {
        yield return saved.WroteFiles
            ? $"Wrote story.md and characters.md ({PipelineText.Count(fetch.Characters.Count, "character")}) for {fetch.Game.Title}. " +
                "Read them once: VNDB is written by its users, and parts that give away the story are marked."
            : $"Kept your story.md and characters.md, and saved VNDB's entry for {fetch.Game.Title}.";

        if (saved.Names is not { } names)
        {
            yield return "Export first, then fetch again to fill the speaker names from VNDB.";
            yield break;
        }

        if (names.Filled.Count > 0)
        {
            yield return $"Filled {PipelineText.Count(names.Filled.Count, "speaker name")} in names.json:";
            foreach (FilledName name in names.Filled)
            {
                yield return $"   {name.Speaker} → {name.English} ({name.Match} of {name.Character})";
            }
        }

        if (names.Ambiguous.Count > 0)
        {
            yield return $"Left empty, since more than one character matches: {string.Join(", ", names.Ambiguous)}";
        }

        if (names.StillEmpty > 0)
        {
            yield return $"{PipelineText.Count(names.StillEmpty, "speaker name")} still {(names.StillEmpty == 1 ? "has" : "have")} no translation: " +
                "translate them on the Translate page, then check them in names.json.";
        }
    }

    private string ContextFolder() => Path.Combine(_project?.Root ?? "", PromptInputs.ContextFolder);

    private string ContextFile(string name) => Path.Combine(ContextFolder(), name);
}

/// <summary>A game VNDB found: its titles, year and developers, and the button that fetches it.</summary>
public sealed partial class VndbResultViewModel
{
    public VndbResultViewModel(VndbEntry entry, Func<string, Task> fetch, Func<bool> canFetch)
    {
        Id = entry.Id;
        Title = entry.Title;
        Original = entry.Original is { } original && original != entry.Title ? original : "";
        string year = entry.Released is { Length: >= 4 } released ? released[..4] : "";
        Details = string.Join(" · ", new[] { year, string.Join(", ", entry.Developers), entry.Id }.Where(s => s.Length > 0));
        Use = new AsyncCommand(() => fetch(entry.Id), canFetch);
    }

    public string Id { get; }

    public string Title { get; }

    /// <summary>The Japanese title, when it differs.</summary>
    public string Original { get; }

    /// <summary>"2007 · 3rdEye · v1234".</summary>
    public string Details { get; }

    public AsyncCommand Use { get; }

    public string AccessibleName => Original.Length > 0 ? $"{Title}, {Original}, {Details}" : $"{Title}, {Details}";
}
