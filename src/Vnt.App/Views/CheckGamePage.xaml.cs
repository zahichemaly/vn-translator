using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;

namespace Vnt.App.Views;

/// <summary>Check the game: what <c>vnt inspect</c> reports, in cards.</summary>
public sealed partial class CheckGamePage : Page, IAppPage
{
    private readonly PageLoad _load = new();

    public CheckGamePage()
    {
        InitializeComponent();
    }

    public CheckGameViewModel ViewModel { get; } = new(App.Session);

    Task IAppPage.Ready => _load.Ready;

    string? IAppPage.Problem => ViewModel.Message is { Severity: InfoBarSeverity.Error } message ? message.Text : null;

    string IAppPage.Describe() => ViewModel.Describe();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _load.Start(ViewModel.LoadAsync);
    }
}
