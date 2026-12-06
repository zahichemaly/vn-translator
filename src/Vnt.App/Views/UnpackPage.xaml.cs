using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;

namespace Vnt.App.Views;

/// <summary>Unpack: the source, every file or not, and the question about encrypted archives.</summary>
public sealed partial class UnpackPage : Page, IAppPage
{
    private readonly PageLoad _load = new();

    public UnpackPage()
    {
        InitializeComponent();
        ViewModel.AskToFindKeys = AskToFindKeysAsync;
    }

    public UnpackViewModel ViewModel { get; } = new(App.Session);

    Task IAppPage.Ready => _load.Ready;

    string? IAppPage.Problem => ViewModel.Message is { Severity: InfoBarSeverity.Error } message ? message.Text : null;

    string IAppPage.Describe() => ViewModel.Describe();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _load.Start(() => ViewModel.LoadAsync(e.Parameter));
    }

    /// <summary>Encrypted archives: vnt can work out the keys from the game's own files, which takes a while.</summary>
    private async Task<bool> AskToFindKeysAsync(string encryption)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "The archives are encrypted",
            Content = new TextBlock
            {
                Text = $"{encryption}\n\nvnt can work out the keys from the game's own files. It takes a while, often a few minutes, " +
                    "and the game folder isn't changed. The keys are saved in the project, so it's done once.",
                TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
            },
            PrimaryButtonText = "Work out the keys",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
