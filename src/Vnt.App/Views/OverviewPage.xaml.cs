using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;

namespace Vnt.App.Views;

/// <summary>The open project at a glance: its steps, its facts and its status per script.</summary>
public sealed partial class OverviewPage : Page, IAppPage
{
    private readonly PageLoad _load = new();

    public OverviewPage()
    {
        InitializeComponent();
    }

    public OverviewViewModel ViewModel { get; } = new(App.Session);

    Task IAppPage.Ready => _load.Ready;

    string? IAppPage.Problem => ViewModel.Message is { Severity: InfoBarSeverity.Error } message ? message.Text : null;

    string IAppPage.Describe() => ViewModel.Describe();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _load.Start(() => ViewModel.LoadAsync(e.Parameter));
    }
}
