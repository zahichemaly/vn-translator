using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;
using Vnt.Core;

namespace Vnt.App.Views;

/// <summary>The open project's settings: the game folder, word wrap and the AI model.</summary>
public sealed partial class ProjectSettingsPage : Page, IAppPage
{
    private readonly PageLoad _load = new();

    public ProjectSettingsPage()
    {
        InitializeComponent();
        ViewModel.AskToDelete = plan => DeleteProjectDialog.AskAsync(XamlRoot, plan);
    }

    public ProjectSettingsViewModel ViewModel { get; } = new(App.Session);

    Task IAppPage.Ready => _load.Ready;

    string? IAppPage.Problem => ViewModel.Message is { Severity: InfoBarSeverity.Error } message ? message.Text : null;

    string IAppPage.Describe() => ViewModel.Describe();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _load.Start(async () =>
        {
            await ViewModel.LoadAsync();

            // A fix button opened the page: show the section where the fix is made.
            FrameworkElement? section = (e.Parameter as VntFix)?.Action switch
            {
                VntFixAction.SetGameFolder => GameSection,
                VntFixAction.DetectWrap => WrapSection,
                VntFixAction.ChooseModel => ModelSection,
                _ => null,
            };
            section?.StartBringIntoView();
        });
    }
}
