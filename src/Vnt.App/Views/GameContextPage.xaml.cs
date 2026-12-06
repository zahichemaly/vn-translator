using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;
using Windows.System;

namespace Vnt.App.Views;

/// <summary>Game context: what the project has, a VNDB search, and the question before replacing the user's files.</summary>
public sealed partial class GameContextPage : Page, IAppPage
{
    private readonly PageLoad _load = new();

    public GameContextPage()
    {
        InitializeComponent();
        ViewModel.AskToReplace = AskToReplaceAsync;
    }

    public GameContextViewModel ViewModel { get; } = new(App.Session);

    Task IAppPage.Ready => _load.Ready;

    string? IAppPage.Problem => ViewModel.Message is { Severity: InfoBarSeverity.Error } message ? message.Text : null;

    string IAppPage.Describe() => ViewModel.Describe();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _load.Start(ViewModel.LoadAsync);
    }

    private void OnSearchKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && ViewModel.Search.CanExecute(null))
        {
            e.Handled = true;
            ViewModel.Search.Execute(null);
        }
    }

    private async Task<bool?> AskToReplaceAsync()
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Replace your game context?",
            Content = new TextBlock
            {
                Text = "The project already has story.md or characters.md. Replace them with VNDB's, or keep yours? " +
                    "The speaker names are filled from VNDB either way.",
                TextWrapping = TextWrapping.Wrap,
            },
            PrimaryButtonText = "Replace them",
            SecondaryButtonText = "Keep mine",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Secondary,
        };
        return await dialog.ShowAsync() switch
        {
            ContentDialogResult.Primary => true,
            ContentDialogResult.Secondary => false,
            _ => null,
        };
    }
}
