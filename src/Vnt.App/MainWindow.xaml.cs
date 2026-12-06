using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;
using Vnt.App.Views;
using Vnt.Core;
using Vnt.Workflows.Projects;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace Vnt.App;

/// <summary>
/// The window: the title bar with its back button, the navigation pane, and the frame that shows the pages. A game
/// folder dropped anywhere on it opens the new project page for it.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly AppSession _session;
    private readonly AppOptions _options;
    private string? _projectShown;
    private bool _closing;

    internal MainWindow(AppSession session, AppOptions options)
    {
        _session = session;
        _options = options;
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "icon.ico"));
        PlaceWindow();
        session.PropertyChanged += OnSessionChanged;
        AppWindow.Closing += OnClosing;
        _ = StartAsync();
    }

    /// <summary>The app's version, beside its name in the title bar.</summary>
    public string AppVersion { get; } = SmokeTest.Version();

    /// <summary>The page shown now.</summary>
    internal IAppPage? CurrentPage => ContentFrame.Content as IAppPage;

    /// <summary>Shows a page. A project's pages need an open project; without one, the projects page shows.</summary>
    /// <param name="replaceCurrent">Back skips the page shown now, such as the new project page once it's created.</param>
    internal void Navigate(AppPage page, object? parameter = null, bool replaceCurrent = false)
    {
        if (AppPages.IsProjectPage(page) && _session.Project is null)
        {
            page = AppPage.Projects;
        }

        if (!ContentFrame.Navigate(PageType(page), parameter))
        {
            // An editor with changes not saved asks first, and goes on with Resume once they're settled.
            SelectPageItem();
            return;
        }

        if (replaceCurrent && ContentFrame.BackStack.Count > 0)
        {
            ContentFrame.BackStack.RemoveAt(ContentFrame.BackStack.Count - 1);
        }

        AppTitleBar.IsBackButtonEnabled = ContentFrame.CanGoBack;
    }

    /// <summary>Goes where the user was going before an editor asked about its changes not saved yet.</summary>
    internal void Resume(Type page, object? parameter, NavigationMode mode)
    {
        if (mode == NavigationMode.Back && ContentFrame.CanGoBack)
        {
            ContentFrame.GoBack();
        }
        else if (mode == NavigationMode.Forward && ContentFrame.CanGoForward)
        {
            ContentFrame.GoForward();
        }
        else
        {
            ContentFrame.Navigate(page, parameter);
        }

        AppTitleBar.IsBackButtonEnabled = ContentFrame.CanGoBack;
    }

    /// <summary>Highlights the page shown in the pane again, after leaving it was called off.</summary>
    internal void ShowPageInPane() => SelectPageItem();

    /// <summary>Goes back, or to the page when there's nothing to go back to.</summary>
    internal void GoBackOr(AppPage page)
    {
        if (ContentFrame.CanGoBack)
        {
            ContentFrame.GoBack();
        }
        else
        {
            Navigate(page);
        }
    }

    /// <summary>Opens the page where an error's fix is made.</summary>
    internal void Fix(VntFix fix)
    {
        if (Fixes.Page(fix.Action) is { } page)
        {
            Navigate(page, fix);
        }
    }

    /// <summary>Starts a new project for a game folder, as dropping it on the window does.</summary>
    internal void ShowNewProject(string folder)
    {
        if (ContentFrame.Content is NewProjectPage page)
        {
            page.ViewModel.UseFolder(folder);
        }
        else
        {
            Navigate(AppPage.NewProject, folder);
        }
    }

    /// <summary>Asks for a folder; null when the user cancels.</summary>
    internal async Task<string?> PickFolderAsync()
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        StorageFolder? folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    /// <summary>Asks for a file of one of these types, such as ".png"; null when the user cancels.</summary>
    internal async Task<string?> PickFileAsync(IReadOnlyList<string> types)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.PicturesLibrary, ViewMode = PickerViewMode.Thumbnail };
        foreach (string type in types)
        {
            picker.FileTypeFilter.Add(type);
        }

        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        StorageFile? file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    private async Task StartAsync()
    {
        AppPage page = _options.Page;
        object? parameter = page == AppPage.NewProject ? _options.Game : null;
        if (AppPages.IsProjectPage(page))
        {
            // The active project, or the one named, shown without changing which project is active.
            try
            {
                _session.Show(await AppSession.ReadAsync(ct => ProjectWorkflow.OpenAsync(_session.Services, _options.Project, ct)));
            }
            catch (Exception ex) when (PageMessage.IsExpected(ex))
            {
                page = AppPage.Projects;
                parameter = PageMessage.Error(ex);
            }
        }

        Navigate(page, parameter);
        if (_options.SmokeTestReport is { } report)
        {
            await SmokeTest.RunAsync(this, _session, report);
            Application.Current.Exit();
        }
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSession.IsBusy))
        {
            WorkingIndicator.Visibility = _session.IsBusy ? Visibility.Visible : Visibility.Collapsed;
            WorkingRing.IsActive = _session.IsBusy;
            return;
        }

        if (e.PropertyName == nameof(AppSession.BusyText))
        {
            WorkingText.Text = _session.BusyText;
            return;
        }

        if (e.PropertyName != nameof(AppSession.Project))
        {
            return;
        }

        string? name = _session.Project?.Name;
        Visibility shown = name is null ? Visibility.Collapsed : Visibility.Visible;
        ProjectHeader.Content = name;
        ProjectHeader.Visibility = shown;
        EditItem.Visibility = shown;
        foreach ((AppPage page, NavigationViewItem item) in PaneItems())
        {
            if (AppPages.IsProjectPage(page))
            {
                item.Visibility = shown;
            }
        }

        if (!string.Equals(name, _projectShown, StringComparison.OrdinalIgnoreCase))
        {
            // Back never returns to another project's pages.
            IList<PageStackEntry> back = ContentFrame.BackStack;
            for (int i = back.Count - 1; i >= 0; i--)
            {
                if (PageOf(back[i].SourcePageType) is { } page && AppPages.IsProjectPage(page))
                {
                    back.RemoveAt(i);
                }
            }

            _projectShown = name;
            AppTitleBar.IsBackButtonEnabled = ContentFrame.CanGoBack;
        }
    }

    /// <summary>
    /// Closing while a translation runs asks first, then cancels it and waits for it to stop, so no translation file
    /// is left half written.
    /// </summary>
    private async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        // An editor's changes not saved yet: save them, drop them, or keep the window open.
        if (!_closing && CurrentPage is IEditorPage { Editor.HasUnsavedChanges: true } editor)
        {
            args.Cancel = true;
            if (await UnsavedChanges.SettleAsync(Content.XamlRoot, editor.Editor))
            {
                Close();
            }

            return;
        }

        TranslationRun run = _session.Translation;
        if (_closing || !run.IsRunning)
        {
            return;
        }

        args.Cancel = true;
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = "A translation is running",
            Content = new TextBlock
            {
                Text = "Closing cancels it. The lines translated so far are saved; translate again to carry on where it stopped.",
                TextWrapping = TextWrapping.Wrap,
            },
            PrimaryButtonText = "Cancel it and close",
            CloseButtonText = "Keep translating",
            DefaultButton = ContentDialogButton.Close,
        };
        try
        {
            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }
        }
        catch (COMException)
        {
            return; // Another dialog is open: the user answers that one first.
        }

        _closing = true;
        if (run.IsRunning)
        {
            var stopped = new TaskCompletionSource();
            run.Finished += (_, _) => stopped.TrySetResult();
            run.CancelRun();
            await Task.WhenAny(stopped.Task, Task.Delay(TimeSpan.FromSeconds(10)));
        }

        Close();
    }

    private void OnNavigated(object sender, NavigationEventArgs e)
    {
        AppTitleBar.IsBackButtonEnabled = ContentFrame.CanGoBack;
        SelectPageItem();
    }

    /// <summary>Highlights the page shown in the navigation pane.</summary>
    private void SelectPageItem()
    {
        AppPage? page = PageOf(ContentFrame.SourcePageType);
        Navigation.SelectedItem = page == AppPage.Settings
            ? Navigation.SettingsItem
            : PaneItems().Where(p => p.Page == page).Select(p => p.Item).FirstOrDefault() ?? ProjectsItem;
    }

    /// <summary>The pane's Settings item exists only once the pane is loaded, after the first page may have shown.</summary>
    private void OnNavigationLoaded(object sender, RoutedEventArgs e) => SelectPageItem();

    private void OnItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        AppPage? page = args.IsSettingsInvoked
            ? AppPage.Settings
            : PaneItems().Where(p => p.Item == args.InvokedItemContainer).Select(p => (AppPage?)p.Page).FirstOrDefault();
        if (page is { } target && ContentFrame.SourcePageType != PageType(target))
        {
            Navigate(target);
        }
    }

    /// <summary>The pages the pane lists, apart from Settings, which the pane draws itself.</summary>
    private IEnumerable<(AppPage Page, NavigationViewItem Item)> PaneItems() => new[]
    {
        (AppPage.Projects, ProjectsItem),
        (AppPage.Overview, OverviewItem),
        (AppPage.CheckGame, CheckGameItem),
        (AppPage.Unpack, UnpackItem),
        (AppPage.GameContext, GameContextItem),
        (AppPage.Translate, TranslateItem),
        (AppPage.Lines, LinesItem),
        (AppPage.Names, NamesItem),
        (AppPage.Glossary, GlossaryItem),
        (AppPage.Brief, BriefItem),
        (AppPage.Images, ImagesItem),
        (AppPage.TestRun, TestRunItem),
        (AppPage.Review, ReviewItem),
        (AppPage.Build, BuildItem),
        (AppPage.ProjectSettings, ProjectSettingsItem),
    };

    private void OnBackRequested(TitleBar sender, object args)
    {
        if (ContentFrame.CanGoBack)
        {
            ContentFrame.GoBack();
        }
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Link;
            e.DragUIOverride.Caption = "New project for this game";
        }
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        DragOperationDeferral deferral = e.GetDeferral();
        try
        {
            // A folder, or a file in it such as the game's exe.
            IReadOnlyList<IStorageItem> items = await e.DataView.GetStorageItemsAsync();
            string? folder = items.FirstOrDefault() switch
            {
                StorageFolder dropped => dropped.Path,
                StorageFile file => Path.GetDirectoryName(file.Path),
                _ => null,
            };
            if (!string.IsNullOrEmpty(folder))
            {
                ShowNewProject(folder);
            }
        }
        catch (COMException)
        {
            // The drop's source went away, or what was dropped isn't on disk.
        }
        finally
        {
            deferral.Complete();
        }
    }

    /// <summary>Opens the window at 1200 × 800, centered, or smaller on a small screen.</summary>
    private void PlaceWindow()
    {
        double scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        RectInt32 work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int width = Math.Min((int)(1200 * scale), work.Width);
        int height = Math.Min((int)(800 * scale), work.Height);
        AppWindow.MoveAndResize(new RectInt32(work.X + (work.Width - width) / 2, work.Y + (work.Height - height) / 2, width, height));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(800 * scale);
            presenter.PreferredMinimumHeight = (int)(500 * scale);
        }
    }

    private static Type PageType(AppPage page) => page switch
    {
        AppPage.NewProject => typeof(NewProjectPage),
        AppPage.Overview => typeof(OverviewPage),
        AppPage.CheckGame => typeof(CheckGamePage),
        AppPage.Unpack => typeof(UnpackPage),
        AppPage.GameContext => typeof(GameContextPage),
        AppPage.Translate => typeof(TranslatePage),
        AppPage.Lines => typeof(LinesPage),
        AppPage.Names => typeof(NamesPage),
        AppPage.Glossary => typeof(GlossaryPage),
        AppPage.Brief => typeof(BriefPage),
        AppPage.Images => typeof(ImagesPage),
        AppPage.TestRun => typeof(TestRunPage),
        AppPage.Review => typeof(ReviewPage),
        AppPage.Build => typeof(BuildPage),
        AppPage.ProjectSettings => typeof(ProjectSettingsPage),
        AppPage.Settings => typeof(SettingsPage),
        _ => typeof(ProjectsPage),
    };

    private static AppPage? PageOf(Type? type) =>
        type is null ? null : Enum.GetValues<AppPage>().Select(p => (AppPage?)p).FirstOrDefault(p => PageType(p!.Value) == type);

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetDpiForWindow(IntPtr window);
}
