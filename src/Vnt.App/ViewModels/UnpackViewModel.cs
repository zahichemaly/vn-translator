using Vnt.Core;
using Vnt.Core.Pipeline;
using Vnt.Workflows.Pipeline;

namespace Vnt.App.ViewModels;

/// <summary>
/// Unpack (<c>vnt unpack</c>): from the game's archives or from files another tool extracted, every file or just the
/// ones vnt translates. Encrypted archives whose keys vnt can work out ask first, since the search takes a while.
/// </summary>
public sealed partial class UnpackViewModel : PageViewModel
{
    private const int FromArchives = 0;
    private const int FromExtractedFiles = 1;

    private int _sourceIndex = FromArchives;
    private string _extractedFolder = "";
    private bool? _allFiles = false;
    private string _state = "";
    private bool _isUnpacked;
    private bool _isWorking;
    private string _progress = "";
    private PageMessage? _result;
    private PageMessage? _warnings;
    private PageMessage? _wrap;
    private bool _justUnpacked;

    public UnpackViewModel(AppSession session)
        : base(session)
    {
        Unpack = new AsyncCommand(UnpackAsync, () => !IsWorking && Session.Project is not null);
        Browse = new AsyncCommand(BrowseAsync);
        Export = new AsyncCommand(ExportAsync, () => IsUnpacked && !IsWorking);
    }

    /// <summary>
    /// Asks whether vnt may work out the archives' keys, given what the encryption is; the page shows the question.
    /// </summary>
    public Func<string, Task<bool>>? AskToFindKeys { get; set; }

    /// <summary>0: the game's archives; 1: files extracted by another tool.</summary>
    public int SourceIndex
    {
        get => _sourceIndex;
        set
        {
            if (Set(ref _sourceIndex, value))
            {
                OnPropertyChanged(nameof(IsFromExtractedFiles));
            }
        }
    }

    public bool IsFromExtractedFiles => SourceIndex == FromExtractedFiles;

    public string ExtractedFolder
    {
        get => _extractedFolder;
        set => Set(ref _extractedFolder, value);
    }

    /// <summary>Every file, not just scripts and interface images (<c>--all</c>).</summary>
    public bool? AllFiles
    {
        get => _allFiles;
        set => Set(ref _allFiles, value);
    }

    /// <summary>"Unpacked: 50,373 lines in 108 scripts." or "Not unpacked yet."</summary>
    public string State
    {
        get => _state;
        private set => Set(ref _state, value);
    }

    public bool IsUnpacked
    {
        get => _isUnpacked;
        private set
        {
            if (Set(ref _isUnpacked, value))
            {
                OnPropertyChanged(nameof(UnpackText));
                Export.Refresh();
            }
        }
    }

    public string UnpackText => IsUnpacked ? "Unpack again" : "Unpack";

    public bool IsWorking
    {
        get => _isWorking;
        private set
        {
            if (Set(ref _isWorking, value))
            {
                Unpack.Refresh();
                Export.Refresh();
            }
        }
    }

    /// <summary>"Unpacking…", or "Working out the keys…".</summary>
    public string Progress
    {
        get => _progress;
        private set => Set(ref _progress, value);
    }

    /// <summary>What the last unpack found.</summary>
    public PageMessage? Result
    {
        get => _result;
        private set => Set(ref _result, value);
    }

    public PageMessage? Warnings
    {
        get => _warnings;
        private set => Set(ref _warnings, value);
    }

    /// <summary>Word wrap detected from files that couldn't be read when the project was created.</summary>
    public PageMessage? Wrap
    {
        get => _wrap;
        private set => Set(ref _wrap, value);
    }

    /// <summary>The next step's button shows once the game is unpacked.</summary>
    public bool JustUnpacked
    {
        get => _justUnpacked;
        private set => Set(ref _justUnpacked, value);
    }

    public AsyncCommand Unpack { get; }

    public AsyncCommand Browse { get; }

    public AsyncCommand Export { get; }

    /// <param name="parameter">A fix that opened the page: files extracted by another tool start chosen.</param>
    public async Task LoadAsync(object? parameter)
    {
        if (parameter is VntFix { Action: VntFixAction.UnpackFromFolder })
        {
            SourceIndex = FromExtractedFiles;
        }

        try
        {
            await Session.ReloadProjectAsync();
            await ShowStateAsync();
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
    }

    public override string Describe() => State;

    private async Task ShowStateAsync()
    {
        if (Session.Project is not { } project)
        {
            return;
        }

        try
        {
            StatusResult status = await AppSession.ReadAsync(ct => PipelineWorkflow.StatusAsync(project, ct));
            string images = status.ImageCount > 0 ? $" and {PipelineText.Count(status.ImageCount, "interface image")}" : "";
            State = $"Unpacked: {PipelineText.Count(status.Lines, "line")} in {PipelineText.Count(status.Scripts.Count, "script")}{images}. " +
                "Unpacking again reads the game's text afresh and keeps the translations already imported.";
            IsUnpacked = true;
        }
        catch (VntException ex) when (ex.Fix?.Action == VntFixAction.Unpack)
        {
            State = "Not unpacked yet.";
            IsUnpacked = false;
        }
    }

    private async Task BrowseAsync()
    {
        if (await App.Shell.PickFolderAsync() is { } folder)
        {
            ExtractedFolder = folder;
            SourceIndex = FromExtractedFiles;
        }
    }

    private async Task UnpackAsync()
    {
        if (Session.Project is not { } project)
        {
            return;
        }

        string? fromFolder = null;
        if (IsFromExtractedFiles)
        {
            fromFolder = ExtractedFolder.Trim();
            if (fromFolder.Length == 0 || !Directory.Exists(fromFolder))
            {
                Message = PageMessage.Warning(fromFolder.Length == 0
                    ? "Choose the folder of the files another tool extracted first."
                    : $"Folder not found: {fromFolder}");
                return;
            }
        }

        Message = null;
        Result = null;
        Warnings = null;
        Wrap = null;
        JustUnpacked = false;
        IsWorking = true;
        Progress = "Unpacking…";
        var progress = new Progress<UnpackProgress>(report => Progress = report switch
        {
            FindingKeys => "Working out the keys… This takes a while; the game folder isn't changed.",
            KeysFound found => $"{found.Message} Unpacking…",
            _ => Progress,
        });
        try
        {
            var request = new UnpackRequest(fromFolder, AllFiles == true);
            UnpackOutcome outcome = await Session.RunAsync(ct => UnpackWorkflow.RunAsync(Services, project, request, progress, ct));
            if (outcome.NeedsKeys is { } encryption)
            {
                if (AskToFindKeys is null || !await AskToFindKeys(encryption))
                {
                    Message = PageMessage.Info(
                        "Nothing was unpacked. To unpack without vnt working out the keys, extract the game's files with another tool, " +
                        "then choose their folder under \"Files extracted by another tool\".");
                    return;
                }

                outcome = await Session.RunAsync(ct => UnpackWorkflow.RunAsync(Services, project, request with { FindKeys = true }, progress, ct));
            }

            UnpackResult result = outcome.Result!;
            Result = PageMessage.Success(PipelineText.Lines(PipelineText.Unpacked(project, result, fromFolder)));
            List<string> warnings = result.Warnings.ToList();
            if (result.PatchEncryption is { Ready: false } patchEncryption)
            {
                warnings.Add(patchEncryption.Message);
            }

            Warnings = warnings.Count > 0 ? PageMessage.Warning(PipelineText.Lines(warnings)) : null;
            Wrap = PipelineText.WrapDetected(outcome.Wrap) is { } wrap
                ? outcome.Wrap!.Settings is not null ? PageMessage.Info(wrap) : PageMessage.Warning(wrap)
                : null;
            JustUnpacked = true;
            await ShowStateAsync();
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
        finally
        {
            IsWorking = false;
            Progress = "";
        }
    }

    private async Task ExportAsync()
    {
        IsWorking = true;
        try
        {
            PageMessage message = await PipelineActions.ExportAsync(Session);
            if (message.Severity == Microsoft.UI.Xaml.Controls.InfoBarSeverity.Success)
            {
                App.Shell.Navigate(AppPage.Overview, message);
            }
            else
            {
                Message = message;
            }
        }
        finally
        {
            IsWorking = false;
        }
    }
}
