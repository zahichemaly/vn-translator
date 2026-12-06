using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;

namespace Vnt.App.Views;

/// <summary>The home page: a card per project, a search box, and new project.</summary>
public sealed partial class ProjectsPage : Page, IAppPage
{
    private readonly PageLoad _load = new();

    public ProjectsPage()
    {
        InitializeComponent();
        ViewModel.AskToDelete = plan => DeleteProjectDialog.AskAsync(XamlRoot, plan);
    }

    public ProjectsViewModel ViewModel { get; } = new(App.Session);

    Task IAppPage.Ready => _load.Ready;

    string? IAppPage.Problem => ViewModel.Message is { Severity: InfoBarSeverity.Error } message ? message.Text : null;

    string IAppPage.Describe() => ViewModel.Describe();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _load.Start(() => ViewModel.LoadAsync(e.Parameter));
    }

    private void OnSearchChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => ViewModel.Filter(sender.Text);
}
