using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;

namespace Vnt.App.Views;

/// <summary>Review: the check's problems and the status per script.</summary>
public sealed partial class ReviewPage : Page, IAppPage
{
    private readonly PageLoad _load = new();

    public ReviewPage()
    {
        InitializeComponent();
    }

    public ReviewViewModel ViewModel { get; } = new(App.Session);

    Task IAppPage.Ready => _load.Ready;

    string? IAppPage.Problem => ViewModel.Message is { Severity: InfoBarSeverity.Error } message ? message.Text : null;

    string IAppPage.Describe() => ViewModel.Describe();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _load.Start(ViewModel.LoadAsync);
    }
}
