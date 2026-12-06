using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;

namespace Vnt.App.Views;

/// <summary>Speaker names: each name the lines show, with its English.</summary>
public sealed partial class NamesPage : Page, IAppPage, IEditorPage
{
    private readonly PageLoad _load = new();
    private readonly LeaveGuard _guard;

    public NamesPage()
    {
        InitializeComponent();
        _guard = new LeaveGuard(this, ViewModel);
    }

    public NamesViewModel ViewModel { get; } = new(App.Session);

    EditorViewModel IEditorPage.Editor => ViewModel;

    Task IAppPage.Ready => _load.Ready;

    string? IAppPage.Problem => ViewModel.Message is { Severity: InfoBarSeverity.Error } message ? message.Text : null;

    string IAppPage.Describe() => ViewModel.Describe();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.OpenAt(e.Parameter as NamesTarget);
        ViewModel.Attach();
        _load.Start(ViewModel.LoadAsync);
    }

    protected override void OnNavigatingFrom(NavigatingCancelEventArgs e)
    {
        base.OnNavigatingFrom(e);
        _guard.OnNavigatingFrom(e);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        ViewModel.Detach();
    }

    private void OnSaveInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (ViewModel.Save.CanExecute(null))
        {
            ViewModel.Save.Execute(null);
        }
    }

    /// <summary>Opens the lines editor on the lines this name speaks.</summary>
    private void OnShowLines(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string speaker })
        {
            App.Shell.Navigate(AppPage.Lines, new LinesTarget(Speaker: speaker));
        }
    }
}
