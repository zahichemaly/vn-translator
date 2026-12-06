using Vnt.Core.Projects;
using Vnt.Workflows.Editing;

namespace Vnt.App.ViewModels;

/// <summary>The image the images page opens on, as Review asks: its path under <c>images/</c>.</summary>
internal sealed record ImagesTarget(string Path);

/// <summary>
/// The interface images: each picture of the game's interface with the copy the translator edits. The pictures are
/// edited in an image editor; here they're found, compared, replaced and restored. Each action writes the copy at
/// once, so there's nothing to save.
/// </summary>
public sealed partial class ImagesViewModel : PageViewModel
{
    private readonly List<ImageViewModel> _all = [];
    private Project? _project;
    private ImagesTarget? _target;
    private IReadOnlyList<ImageViewModel> _images = Array.Empty<ImageViewModel>();
    private ImageViewModel? _current;
    private object? _selectedItem;
    private int _statusIndex;
    private string _searchText = "";
    private bool _isLoading;
    private bool _loaded;

    public ImagesViewModel(AppSession session)
        : base(session)
    {
        Reload = new AsyncCommand(LoadAsync, () => !IsLoading);
        Replace = new AsyncCommand(ReplaceAsync, () => _current is not null);
        Restore = new AsyncCommand(RestoreAsync, () => _current is { CanRestore: true });
        OpenCopy = new RelayCommand(() => Ui.OpenFile(_current!.Item.CopyPath), () => _current is { HasCopy: true });
        OpenFolder = new RelayCommand(() => Ui.OpenFolder(Path.GetDirectoryName(_current!.Item.CopyPath)!), () => _current is { HasCopy: true });
        CheckAgain = new AsyncCommand(CheckAgainAsync, () => _current is not null);
    }

    /// <summary>Asks for a picture of one of these types; set by the page, which owns the window.</summary>
    public Func<IReadOnlyList<string>, Task<string?>>? PickFile { get; set; }

    public static IReadOnlyList<string> StatusOptions { get; } = new[]
    {
        "Every image", "Edited", "Not edited", "With problems",
    };

    public IReadOnlyList<ImageViewModel> Images
    {
        get => _images;
        private set
        {
            Set(ref _images, value);
            OnPropertyChanged(nameof(ShownText));
            OnPropertyChanged(nameof(EmptyText));
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (Set(ref _isLoading, value))
            {
                Reload.Refresh();
            }
        }
    }

    public int StatusIndex
    {
        get => _statusIndex;
        set
        {
            if (value >= 0 && Set(ref _statusIndex, value))
            {
                Filter();
            }
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value ?? ""))
            {
                Filter();
            }
        }
    }

    /// <summary>"2,705 images, 12 edited", or how many the filters show.</summary>
    public string ShownText
    {
        get
        {
            if (!_loaded || _all.Count == 0)
            {
                return "";
            }

            string all = $"{PipelineText.Count(_all.Count, "image")}, {_all.Count(i => i.IsEdited):N0} edited";
            return _images.Count == _all.Count ? all : $"Showing {_images.Count:N0} of {all}";
        }
    }

    public string EmptyText => !_loaded ? ""
        : _all.Count == 0 ? "This game has no interface images vnt can translate, or the game isn't unpacked yet."
        : _images.Count == 0 ? "No images match. Change the filters to see more."
        : "";

    public object? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (Set(ref _selectedItem, value))
            {
                Current = value as ImageViewModel;
            }
        }
    }

    /// <summary>The image shown beside the grid, with its original.</summary>
    public ImageViewModel? Current
    {
        get => _current;
        private set
        {
            if (Set(ref _current, value))
            {
                OnPropertyChanged(nameof(HasCurrent));
                RefreshImageCommands();
            }
        }
    }

    public bool HasCurrent => _current is not null;

    public AsyncCommand Reload { get; }

    public AsyncCommand Replace { get; }

    public AsyncCommand Restore { get; }

    public RelayCommand OpenCopy { get; }

    public RelayCommand OpenFolder { get; }

    public AsyncCommand CheckAgain { get; }

    /// <summary>Selects an image once the images are read, as Review asks.</summary>
    internal void OpenAt(ImagesTarget? target) => _target = target;

    public async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            _project = await Session.ReloadProjectAsync();
            Project project = _project;
            string? selected = _target?.Path ?? _current?.Item.Image.Path;
            _target = null;
            (IReadOnlyList<ImageItem> items, long[] stamps) = await AppSession.ReadAsync(async ct =>
            {
                IReadOnlyList<ImageItem> found = await ImagesWorkflow.LoadAsync(project, ct);
                return (found, found.Select(i => ImageViewModel.Stamp(i)).ToArray());
            });
            _all.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                _all.Add(new ImageViewModel(items[i], stamps[i]));
            }

            _loaded = true;
            Filter();
            SelectedItem = _images.FirstOrDefault(i => i.Item.Image.Path == selected) ?? _images.FirstOrDefault();
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex, Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational);
        }
        finally
        {
            IsLoading = false;
        }
    }

    public override string Describe() =>
        _loaded ? $"{PipelineText.Count(_all.Count, "image")}, {_all.Count(i => i.IsEdited):N0} edited" : Message?.Text ?? "not loaded";

    private async Task ReplaceAsync()
    {
        if (_current is not { } image || _project is not { } project || PickFile is null)
        {
            return;
        }

        string extension = Path.GetExtension(image.Item.Image.Path);
        string? file = await PickFile(extension.Length > 0 ? new[] { extension } : new[] { ".png" });
        if (file is null)
        {
            return;
        }

        await RunAsync(image, async ct => await ImagesWorkflow.ReplaceAsync(project, image.Item.Image, file, ct),
            $"Replaced {image.Item.Name} with {Path.GetFileName(file)}. Build and install puts it into the patch.");
    }

    private async Task RestoreAsync()
    {
        if (_current is not { } image || _project is not { } project)
        {
            return;
        }

        await RunAsync(image, _ => Task.FromResult(ImagesWorkflow.Restore(project, image.Item.Image)),
            $"Put the game's picture back in {image.Item.Name}. Build and install takes the edit out of the patch.");
    }

    /// <summary>Looks at the copy again, after it was edited in an image editor.</summary>
    private async Task CheckAgainAsync()
    {
        if (_current is not { } image || _project is not { } project)
        {
            return;
        }

        await RunAsync(image, _ => Task.FromResult(ImagesWorkflow.Inspect(project, image.Item.Image)), message: null);
    }

    private async Task RunAsync(ImageViewModel image, Func<CancellationToken, Task<ImageItem>> work, string? message)
    {
        try
        {
            (ImageItem item, long stamp) = await Session.RunAsync(async ct =>
            {
                ImageItem done = await work(ct);
                return (done, ImageViewModel.Stamp(done));
            });
            image.Update(item, stamp);
            Message = message is null ? null : PageMessage.Success(message).WithLink("Build and install", AppPage.Build);
            OnPropertyChanged(nameof(ShownText));
            RefreshImageCommands();
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
    }

    private void Filter()
    {
        if (!_loaded)
        {
            return;
        }

        string search = _searchText.Trim();
        Images = _all.Where(i =>
            (_statusIndex switch
            {
                1 => i.IsEdited,
                2 => !i.IsEdited,
                3 => i.HasProblem,
                _ => true,
            })
            && (search.Length == 0 || i.Item.Image.Path.Contains(search, StringComparison.OrdinalIgnoreCase))).ToList();
        if (_current is not null && !_images.Contains(_current))
        {
            SelectedItem = _images.FirstOrDefault();
        }
    }

    private void RefreshImageCommands()
    {
        Replace.Refresh();
        Restore.Refresh();
        OpenCopy.Refresh();
        OpenFolder.Refresh();
        CheckAgain.Refresh();
    }
}

/// <summary>One interface image: its copy's state, and the pictures to show.</summary>
public sealed partial class ImageViewModel : ObservableObject
{
    private long _stamp;

    internal ImageViewModel(ImageItem item, long stamp)
    {
        Item = item;
        _stamp = stamp;
    }

    public ImageItem Item { get; private set; }

    public string Name => Item.Image.Path;

    public string SizeText => $"{Item.Image.Width} × {Item.Image.Height}";

    public bool HasCopy => Item.State != ImageEditState.NoCopy;

    public bool IsEdited => Item.State == ImageEditState.Edited;

    public bool CanRestore => Item.State != ImageEditState.NotEdited;

    public bool HasProblem => Item.Error is not null || Item.Warning is not null;

    public bool HasError => Item.Error is not null;

    public bool HasWarningOnly => Item.Error is null && Item.Warning is not null;

    public string StateText => Item.State switch
    {
        ImageEditState.Edited => "Edited",
        ImageEditState.NoCopy => "No copy to edit",
        _ => "Not edited",
    };

    public string ProblemText => Item.Error is { } error ? Sentence(error) : Item.Warning is { } warning ? Sentence(warning) : "";

    /// <summary>The copy when there is one, otherwise the game's picture; with its time, so an edited file shows again.</summary>
    public string Thumbnail => HasCopy ? $"{Item.CopyPath}|{_stamp}" : Item.OriginalPath;

    public string CopySource => HasCopy ? $"{Item.CopyPath}|{_stamp}" : "";

    public string OriginalSource => Item.OriginalPath;

    public string AccessibleName => $"{Name}, {StateText}{(HasError ? ", has an error" : HasWarningOnly ? ", has a warning" : "")}";

    /// <summary>The copy's last change, read off the UI thread.</summary>
    internal static long Stamp(ImageItem item) =>
        item.State == ImageEditState.NoCopy ? 0 : File.GetLastWriteTimeUtc(item.CopyPath).Ticks;

    internal void Update(ImageItem item, long stamp)
    {
        Item = item;
        _stamp = stamp;
        OnPropertyChanged(string.Empty);
    }

    private static string Sentence(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..] + ".";
}
