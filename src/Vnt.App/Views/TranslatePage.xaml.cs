using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;

namespace Vnt.App.Views;

/// <summary>Translate: the model, the scope and options, the actions, and the run as it goes.</summary>
public sealed partial class TranslatePage : Page, IAppPage
{
    private readonly PageLoad _load = new();

    public TranslatePage()
    {
        InitializeComponent();
        ViewModel.ShowText = ShowTextAsync;
    }

    public TranslateViewModel ViewModel { get; } = new(App.Session);

    Task IAppPage.Ready => _load.Ready;

    string? IAppPage.Problem => ViewModel.Message is { Severity: InfoBarSeverity.Error } message ? message.Text : null;

    string IAppPage.Describe() => ViewModel.Describe();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _load.Start(ViewModel.LoadAsync);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        ViewModel.Detach();
    }

    /// <summary>The log follows its last line as the run adds to it.</summary>
    private void OnLogSizeChanged(object sender, SizeChangedEventArgs e) =>
        LogScroller.ChangeView(null, LogScroller.ScrollableHeight, null, disableAnimation: true);

    /// <summary>A long text in a dialog, selectable, such as the instructions the model gets.</summary>
    private async Task ShowTextAsync(string title, string text)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = title,
            Content = new ScrollViewer
            {
                MaxHeight = 520,
                Content = new TextBlock
                {
                    Text = text,
                    TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true,
                    FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                    FontSize = 12,
                },
            },
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Close,
        };
        dialog.Resources["ContentDialogMaxWidth"] = 900.0;
        await dialog.ShowAsync();
    }
}
