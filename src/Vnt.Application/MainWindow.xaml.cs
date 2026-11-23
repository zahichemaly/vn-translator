using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Vnt.Application.ViewModels;
using Vnt.Core.Pipeline;
using Vnt.Translation;
using Vnt.Translation.Context;
using Vnt.Workflows;
using Windows.Storage.Pickers;

namespace Vnt.Application;

/// <summary>Window-only concerns: navigation, dialogs, pickers, focus and process activation.</summary>
public sealed partial class MainWindow : Window
{
    public ShellViewModel Vm { get; }
    private bool _syncing = true, _closing, _allowClose, _refreshOnActivation, _dialogOpen;
    private ProjectItem? _currentProject;
    private string? _currentScript;
    private FrameworkElement? _currentPanel;
    private string _currentDocument = "prompt.md";
    private string _currentSection = "Overview";
    private readonly string _themePath;

    public MainWindow()
    {
        Vm = new(DesktopWorkspace.CreateDefault(), action => DispatcherQueue.TryEnqueue(() => action()));
        InitializeComponent();
        Title = Strings.Get("Ui1/Title");
        ExtendsContentIntoTitleBar = true; SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        double scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96d;
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int width = Math.Min((int)(1360 * scale), workArea.Width);
        int height = Math.Min((int)(900 * scale), workArea.Height);
        AppWindow.Resize(new Windows.Graphics.SizeInt32(width, height));
        AppWindow.Move(new Windows.Graphics.PointInt32(workArea.X + (workArea.Width - width) / 2,
            workArea.Y + (workArea.Height - height) / 2));
        _themePath = Path.Combine(Vm.Backend.Paths.KeysDirectory, "desktop-theme.txt");
        if (File.Exists(_themePath) && Enum.TryParse<ElementTheme>(File.ReadAllText(_themePath), out var theme)) Root.RequestedTheme = theme;
        ThemePicker.SelectedIndex = Root.RequestedTheme switch { ElementTheme.Light => 1, ElementTheme.Dark => 2, _ => 0 };
        Root.ActualThemeChanged += (_, _) => UpdateTitleBarTheme();
        UpdateTitleBarTheme();
        AppWindow.Closing += OnClosing;
        Activated += OnActivated;
        Vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Vm.Busy) or nameof(Vm.HasProgress)) RunProgress.IsIndeterminate = Vm.Busy && !Vm.HasProgress;
        };
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateTitleBarTheme();
        await Vm.RunAsync(ct => Vm.RefreshAsync(ct));
        SyncSelection();
        Navigation.SelectedItem = Navigation.MenuItems[0];
        ShowPanel("Overview"); _syncing = false;
    }

    private void SyncSelection()
    {
        bool prior = _syncing; _syncing = true;
        ProjectPicker.SelectedItem = Vm.SelectedProject; _currentProject = Vm.SelectedProject;
        DocumentPicker.SelectedItem = Vm.DocumentName; _currentDocument = Vm.DocumentName;
        _syncing = prior;
    }

    private async void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated || _syncing || Vm.Busy) return;
        if (_refreshOnActivation)
        {
            _refreshOnActivation = false;
            await RefreshAsync();
        }
    }

    private async Task<ContentDialogResult> DialogAsync(string title, string body, string primary, string? secondary = null)
    {
        if (_dialogOpen) return ContentDialogResult.None;
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.ActualTheme,
            Title = title, Content = body, PrimaryButtonText = primary,
            SecondaryButtonText = secondary ?? "", CloseButtonText = Strings.Get("Cancel"),
            DefaultButton = ContentDialogButton.Close
        };
        _dialogOpen = true;
        try { return await dialog.ShowAsync(); }
        finally { _dialogOpen = false; }
    }
    private async Task<bool> ConfirmAsync(string key) => await DialogAsync(Strings.Get("ConfirmTitle"), Strings.Get(key), Strings.Get("Continue")) == ContentDialogResult.Primary;

    private async Task<bool> SaveAsync(bool lineOnly = false)
    {
        bool saved = false;
        await Vm.RunAsync(async ct =>
        {
            try { if (lineOnly) await Vm.SaveLineAsync(ct); else await Vm.SaveAsync(ct); saved = true; }
            catch (DocumentConflictException)
            {
                var answer = await DialogAsync(Strings.Get("ConflictTitle"), Strings.Get("ConflictBody"), Strings.Get("SaveCopy"), Strings.Get("Reload"));
                if (answer == ContentDialogResult.Primary) { await Vm.SaveCopiesAsync(ct); }
                if (answer is ContentDialogResult.Primary or ContentDialogResult.Secondary)
                { await Vm.RefreshAsync(ct); SyncSelection(); _currentScript = null; saved = true; }
            }
        });
        return saved;
    }

    private async Task<bool> ResolveDirtyAsync()
    {
        if (Vm.Busy) return false;
        if (!Vm.Dirty) return true;
        var answer = await DialogAsync(Strings.Get("UnsavedTitle"), Strings.Get("UnsavedBody"), Strings.Get("Save"), Strings.Get("Discard"));
        if (answer == ContentDialogResult.Primary) return await SaveAsync();
        if (answer != ContentDialogResult.Secondary) return false;
        await Vm.RunAsync(ct => Vm.RefreshAsync(ct)); SyncSelection(); return true;
    }

    private async void OnProjectChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || ProjectPicker.SelectedItem is not ProjectItem item || item.Root == _currentProject?.Root) return;
        if (!await ResolveDirtyAsync())
        { _syncing = true; ProjectPicker.SelectedItem = _currentProject; _syncing = false; return; }
        _syncing = true;
        await Vm.RunAsync(ct => Vm.LoadProjectAsync(item, ct)); SyncSelection(); _currentScript = null; _syncing = false;
    }

    private async void OnScriptChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || Vm.Busy || ScriptList.SelectedItem is not ScriptStatus item || item.Script == _currentScript) return;
        if (!await ResolveDirtyAsync()) return;
        _syncing = true; await Vm.RunAsync(ct => Vm.LoadScriptAsync(item.Script, ct)); _currentScript = item.Script; _syncing = false;
    }

    private async void OnNavigationChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (_syncing || args.SelectedItem is not NavigationViewItem item) return;
        if (Vm.Busy) return;
        if (!await ResolveDirtyAsync())
        {
            _syncing = true;
            Navigation.SelectedItem = Navigation.MenuItems.Concat(Navigation.FooterMenuItems)
                .OfType<NavigationViewItem>().FirstOrDefault(i => i.Tag?.ToString() == _currentSection);
            _syncing = false;
            return;
        }
        ShowPanel(item.Tag?.ToString() ?? "Overview");
    }
    private void ShowPanel(string name)
    {
        _currentSection = name;
        if (_currentPanel is not null) _currentPanel.Visibility = Visibility.Collapsed;
        _currentPanel = name switch
        {
            "Translate" => TranslatePanel, "Editor" => EditorPanel, "Context" => ContextPanel,
            "Build" => BuildPanel, "Settings" => SettingsPanel, "Help" => HelpPanel, _ => OverviewPanel
        };
        _currentPanel.Visibility = Visibility.Visible;
    }

    private async void OnOperation(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string operation } || Vm.Busy) return;
        if (operation == "settings") { await SaveAsync(); return; }
        if (operation == "build") { if (!await SaveAsync()) return; }
        else if (!await ResolveDirtyAsync()) return;
        if ((operation is "translate" or "batch") && Vm.IncludeReviewed && !await ConfirmAsync("ReviewedWarning")) return;
        if (operation == "install" && !await ConfirmAsync("InstallWarning")) return;
        if (operation == "uninstall" && !await ConfirmAsync("UninstallWarning")) return;
        if (operation == "fetch" && Vm.ReplaceContext && !await ConfirmAsync("ReplaceWarning")) return;
        _syncing = true;
        await Vm.ExecuteCommand.ExecuteAsync(operation);
        SyncSelection(); if (Vm.SelectedLine is null) _currentScript = null; _syncing = false;
    }

    private async void OnSave(object sender, RoutedEventArgs e) => await SaveAsync();
    private async void OnSaveLine(object sender, RoutedEventArgs e) => await SaveAsync(lineOnly: true);
    private async void OnSaveAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e)
    { e.Handled = true; if (!Vm.Busy) await SaveAsync(); }
    private async void OnReload(object sender, RoutedEventArgs e) => await RefreshAsync();
    private async void OnRefresh(object sender, RoutedEventArgs e) => await RefreshAsync();
    private async Task RefreshAsync()
    {
        if (!await ResolveDirtyAsync()) return;
        _syncing = true; await Vm.RunAsync(ct => Vm.RefreshAsync(ct)); SyncSelection(); _currentScript = null; _syncing = false;
    }

    private async void OnDocumentChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || Vm.Busy || DocumentPicker.SelectedItem is not string name || name == _currentDocument) return;
        if (!await ResolveDirtyAsync())
        { _syncing = true; DocumentPicker.SelectedItem = _currentDocument; _syncing = false; return; }
        await Vm.RunAsync(ct => Vm.LoadDocumentAsync(name, ct)); _currentDocument = name;
    }
    private void OnMatchChanged(object sender, SelectionChangedEventArgs e)
    { if (sender is ListView { SelectedItem: VndbEntry entry }) Vm.VndbId = entry.Id; }
    private void OnModelChanged(object sender, SelectionChangedEventArgs e)
    { if (sender is ComboBox { SelectedItem: ModelChoice model }) Vm.Model = model.Id; }
    private void OnAddTerm(object sender, RoutedEventArgs e) => Vm.AddTermCommand.Execute(null);
    private async void OnRemoveTerm(object sender, RoutedEventArgs e)
    { if (sender is Button { Tag: TermRow row } && await ConfirmAsync("RemoveTermWarning")) Vm.RemoveTermCommand.Execute(row); }

    private async void OnIssueClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not ValidationIssue issue || !await ResolveDirtyAsync()) return;
        _syncing = true; await Vm.RunAsync(ct => Vm.LoadScriptAsync(issue.Script, ct));
        Vm.SelectedLine = Vm.Lines.FirstOrDefault(l => l.Id == issue.UnitId); _currentScript = issue.Script;
        Navigation.SelectedItem = Navigation.MenuItems[2]; ShowPanel("Editor"); _syncing = false;
    }

    private async void OnBrowse(object sender, RoutedEventArgs e)
    {
        if (Vm.Busy || sender is not Button { Tag: string target }) return;
        try
        {
            var picker = new FolderPicker(); picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            var folder = await picker.PickSingleFolderAsync(); if (folder is null) return;
            switch (target) { case "game": Vm.GameFolder = folder.Path; break; case "extracted": Vm.ExtractedFolder = folder.Path; break; case "workspace": Vm.WorkspaceFolder = folder.Path; break; }
        }
        catch (Exception ex) { Vm.ReportError(ex); }
    }
    private async void OnSaveKey(object sender, RoutedEventArgs e)
    {
        string value = ApiKeyInput.Password; ApiKeyInput.Password = "";
        await Vm.RunAsync(_ => { Vm.SaveKey(value); return Task.CompletedTask; });
    }
    private async void OnRemoveKey(object sender, RoutedEventArgs e)
    { if (await ConfirmAsync("RemoveKeyWarning")) await Vm.RunAsync(_ => { Vm.RemoveKey(); return Task.CompletedTask; }); }

    private async void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        await Vm.RunAsync(_ =>
        {
            if (Vm.SelectedProject is { } project && Directory.Exists(project.Root))
                using (Process.Start(new ProcessStartInfo(project.Root) { UseShellExecute = true })) { }
            return Task.CompletedTask;
        });
    }
    private async void OnOpenCli(object sender, RoutedEventArgs e)
    {
        if (!await ResolveDirtyAsync()) return;
        await Vm.RunAsync(async ct =>
        {
            if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "vnt.exe"))) throw new IOException(Strings.Get("MissingCli"));
            if (Vm.SelectedProject is { } project) await (await Vm.Backend.LoadAsync(ct)).SetActiveProjectAsync(project.Name, ct);
            // Fixed shell text only. The working directory is passed as a process property, never executable text.
            var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"))
            { WorkingDirectory = AppContext.BaseDirectory, UseShellExecute = true };
            start.ArgumentList.Add("-NoExit"); start.ArgumentList.Add("-Command");
            start.ArgumentList.Add("Write-Host 'VN Translator CLI. Use .\\vnt.exe --help to list commands.'");
            using var process = Process.Start(start);
            _refreshOnActivation = true;
        });
    }
    private void OnHelp(object sender, RoutedEventArgs e)
    {
        try { using var process = Process.Start(new ProcessStartInfo("https://zahichemaly.github.io/vn-translator/commands.html") { UseShellExecute = true }); }
        catch (Exception ex) { Vm.ReportError(ex); }
    }
    private async void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || ThemePicker.SelectedItem is not ComboBoxItem { Tag: string name }) return;
        Root.RequestedTheme = Enum.Parse<ElementTheme>(name);
        await Vm.RunAsync(ct => EditableDocument.WriteTextAsync(_themePath, name, ct));
    }
    private void UpdateTitleBarTheme() => AppWindow.TitleBar.PreferredTheme =
        Root.ActualTheme == ElementTheme.Dark ? TitleBarTheme.Dark : TitleBarTheme.Light;

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (EditorGrid is null) return;
        bool narrow = e.NewSize.Width < 1150;
        ScriptsColumn.Width = new GridLength(narrow ? 160 : 220);
        DetailsColumn.Width = new GridLength(narrow ? 0 : 360);
        DetailsRow.Height = narrow ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetRow(DetailPane, narrow ? 1 : 0); Grid.SetColumn(DetailPane, narrow ? 0 : 2);
        Grid.SetColumnSpan(DetailPane, narrow ? 3 : 1);
    }
    private async void OnClosing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
    {
        if (_allowClose) return;
        args.Cancel = true; if (_closing) return; _closing = true;
        try
        {
            if (Vm.Busy)
            {
                if (await DialogAsync(Strings.Get("CloseTitle"), Strings.Get("CloseBody"), Strings.Get("CancelClose")) != ContentDialogResult.Primary) return;
                Vm.CancelCommand.Execute(null);
                if (Vm.ActiveOperation is { } operation)
                { try { await operation; } catch (Exception) { /* RunAsync reports the operation's failure. */ } }
            }
            if (!await ResolveDirtyAsync()) return;
            _allowClose = true; Close();
        }
        finally { _closing = false; }
    }
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint window);

    public static string ScriptSummary(int translated, int lines, int reviewed, int machine, int unusable) =>
        string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Get("ScriptSummary"), translated, lines, reviewed, machine, unusable);
    public static bool HasText(string text) => !string.IsNullOrEmpty(text);
    public static Visibility WhenBusy(bool busy) => busy ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility WhenPopulated(int count) => count > 0 ? Visibility.Visible : Visibility.Collapsed;
}
