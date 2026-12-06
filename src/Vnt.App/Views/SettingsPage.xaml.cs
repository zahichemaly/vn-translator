using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;
using Vnt.Core;

namespace Vnt.App.Views;

/// <summary>The app's settings: the projects folder, API keys, and about.</summary>
public sealed partial class SettingsPage : Page, IAppPage
{
    private readonly PageLoad _load = new();

    public SettingsPage()
    {
        InitializeComponent();
    }

    public SettingsViewModel ViewModel { get; } = new(App.Session);

    Task IAppPage.Ready => _load.Ready;

    string? IAppPage.Problem => ViewModel.Message is { Severity: InfoBarSeverity.Error } message ? message.Text : null;

    string IAppPage.Describe() => ViewModel.Describe();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _load.Start(async () =>
        {
            await ViewModel.LoadAsync();
            if (e.Parameter is VntFix { Action: VntFixAction.SetApiKey })
            {
                KeysSection.StartBringIntoView();
            }
        });
    }
}
