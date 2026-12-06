using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;
using Windows.System;

namespace Vnt.App.Views;

/// <summary>A new project: the game folder, then the project's name.</summary>
public sealed partial class NewProjectPage : Page, IAppPage
{
    private readonly PageLoad _load = new();

    public NewProjectPage()
    {
        InitializeComponent();
    }

    public NewProjectViewModel ViewModel { get; } = new(App.Session);

    Task IAppPage.Ready => _load.Ready;

    string? IAppPage.Problem => ViewModel.Message is { Severity: InfoBarSeverity.Error } message ? message.Text : null;

    string IAppPage.Describe() => ViewModel.Describe();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _load.Start(() => ViewModel.LoadAsync(e.Parameter));
    }

    /// <summary>A folder typed into the box is checked on Enter, or when the box is left.</summary>
    private void OnFolderKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            UseTypedFolder();
            e.Handled = true;
        }
    }

    private void OnFolderLostFocus(object sender, RoutedEventArgs e) => UseTypedFolder();

    private void UseTypedFolder()
    {
        string typed = FolderBox.Text.Trim();
        if (typed.Length > 0 && typed != ViewModel.Folder)
        {
            ViewModel.UseFolder(typed);
        }
    }

    /// <summary>Replaces the characters a folder name can't have as they're typed, keeping the caret where it was.</summary>
    private void OnNameChanging(TextBox sender, TextBoxTextChangingEventArgs args)
    {
        string cleaned = NewProjectViewModel.CleanAsTyped(sender.Text);
        if (cleaned != sender.Text)
        {
            int caret = sender.SelectionStart;
            sender.Text = cleaned;
            sender.SelectionStart = caret;
        }
    }
}
