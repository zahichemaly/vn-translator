using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;

namespace Vnt.App.Views;

/// <summary>Interface images: each picture with text in it, its copy to edit, and the game's original.</summary>
public sealed partial class ImagesPage : Page, IAppPage
{
    private readonly PageLoad _load = new();

    public ImagesPage()
    {
        InitializeComponent();
        ViewModel.PickFile = types => App.Shell.PickFileAsync(types);
    }

    public ImagesViewModel ViewModel { get; } = new(App.Session);

    Task IAppPage.Ready => _load.Ready;

    string? IAppPage.Problem => ViewModel.Message is { Severity: InfoBarSeverity.Error } message ? message.Text : null;

    string IAppPage.Describe() => ViewModel.Describe();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.OpenAt(e.Parameter as ImagesTarget);
        _load.Start(LoadAsync);
    }

    /// <summary>Reads the images, then shows the one chosen, which may be far down the grid.</summary>
    private async Task LoadAsync()
    {
        await ViewModel.LoadAsync();
        if (ViewModel.SelectedItem is { } item)
        {
            ImageGrid.ScrollIntoView(item);
        }
    }
}
