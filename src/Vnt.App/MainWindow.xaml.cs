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
        _ = StartAsync();
    }

    /// <summary>The page shown now.</summary>
    internal IAppPage? CurrentPage => ContentFrame.Content as IAppPage;

    /// <summary>Shows a page. A project's pages need an open project; without one, the projects page shows.</summary>
    /// <param name="replaceCurrent">Back skips the page shown now, such as the new project page once it's created.</param>
    internal void Navigate(AppPage page, object? parameter = null, bool replaceCurrent = false)
    {
        if (page is AppPage.Overview or AppPage.ProjectSettings && _session.Project is null)
        {
            page = AppPage.Projects;
        }

        ContentFrame.Navigate(PageType(page), parameter);
        if (replaceCurrent && ContentFrame.BackStack.Count > 0)
        {
            ContentFrame.BackStack.RemoveAt(ContentFrame.BackStack.Count - 1);
        }

        AppTitleBar.IsBackButtonEnabled = ContentFrame.CanGoBack;
    }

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

    private async Task StartAsync()
    {
        AppPage page = _options.Page;
        object? parameter = page == AppPage.NewProject ? _options.Game : null;
        if (page is AppPage.Overview or AppPage.ProjectSettings)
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
        if (e.PropertyName != nameof(AppSession.Project))
        {
            return;
        }

        string? name = _session.Project?.Name;
        Visibility shown = name is null ? Visibility.Collapsed : Visibility.Visible;
        ProjectHeader.Content = name;
        ProjectHeader.Visibility = shown;
        OverviewItem.Visibility = shown;
        ProjectSettingsItem.Visibility = shown;
        if (!string.Equals(name, _projectShown, StringComparison.OrdinalIgnoreCase))
        {
            // Back never returns to another project's pages.
            IList<PageStackEntry> back = ContentFrame.BackStack;
            for (int i = back.Count - 1; i >= 0; i--)
            {
                if (back[i].SourcePageType == typeof(OverviewPage) || back[i].SourcePageType == typeof(ProjectSettingsPage))
                {
                    back.RemoveAt(i);
                }
            }

            _projectShown = name;
            AppTitleBar.IsBackButtonEnabled = ContentFrame.CanGoBack;
        }
    }

    private void OnNavigated(object sender, NavigationEventArgs e)
    {
        AppTitleBar.IsBackButtonEnabled = ContentFrame.CanGoBack;
        SelectPageItem();
    }

    /// <summary>Highlights the page shown in the navigation pane.</summary>
    private void SelectPageItem()
    {
        Type? type = ContentFrame.SourcePageType;
        Navigation.SelectedItem =
            type == typeof(OverviewPage) ? OverviewItem
            : type == typeof(ProjectSettingsPage) ? ProjectSettingsItem
            : type == typeof(SettingsPage) ? Navigation.SettingsItem
            : ProjectsItem;
    }

    /// <summary>The pane's Settings item exists only once the pane is loaded, after the first page may have shown.</summary>
    private void OnNavigationLoaded(object sender, RoutedEventArgs e) => SelectPageItem();

    private void OnItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        AppPage? page = args.IsSettingsInvoked ? AppPage.Settings
            : args.InvokedItemContainer == ProjectsItem ? AppPage.Projects
            : args.InvokedItemContainer == OverviewItem ? AppPage.Overview
            : args.InvokedItemContainer == ProjectSettingsItem ? AppPage.ProjectSettings
            : null;
        if (page is { } target && ContentFrame.SourcePageType != PageType(target))
        {
            Navigate(target);
        }
    }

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
        AppPage.ProjectSettings => typeof(ProjectSettingsPage),
        AppPage.Settings => typeof(SettingsPage),
        _ => typeof(ProjectsPage),
    };

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetDpiForWindow(IntPtr window);
}
