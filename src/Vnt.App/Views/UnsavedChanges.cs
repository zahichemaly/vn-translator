using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;

namespace Vnt.App.Views;

/// <summary>The questions an editor asks about changes not saved yet: when it's left, closed or read again.</summary>
internal static class UnsavedChanges
{
    /// <summary>
    /// Asks whether to save the changes first, then saves or drops them. True when it's fine to go on: they were
    /// saved, the user chose not to save them, or there were none.
    /// </summary>
    public static async Task<bool> SettleAsync(XamlRoot root, EditorViewModel editor)
    {
        if (!editor.HasUnsavedChanges)
        {
            return true;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = "Save your changes?",
            Content = new TextBlock { Text = $"{Sentence(editor.UnsavedText)} Save them before leaving?", TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = "Save",
            SecondaryButtonText = "Don't save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        ContentDialogResult answer;
        try
        {
            answer = await dialog.ShowAsync();
        }
        catch (COMException)
        {
            return false; // Another dialog is open: the user answers that one first.
        }

        switch (answer)
        {
            case ContentDialogResult.Primary:
                return await editor.SaveAsync();
            case ContentDialogResult.Secondary:
                editor.DiscardChanges();
                return true;
            default:
                return false;
        }
    }

    /// <summary>Asks whether to drop the changes not saved yet, before the files are read again.</summary>
    public static async Task<bool> AskToDiscardAsync(XamlRoot root, string unsaved)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = "Read the files again?",
            Content = new TextBlock { Text = $"{Sentence(unsaved)} Reading the files again drops them.", TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = "Drop my changes",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        try
        {
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
        catch (COMException)
        {
            return false;
        }
    }

    /// <summary>"3 lines not saved" as a sentence.</summary>
    private static string Sentence(string unsaved) => unsaved.Length == 0 ? "" : char.ToUpperInvariant(unsaved[0]) + unsaved[1..] + ".";
}

/// <summary>
/// Stops an editor page from being left while it has changes not saved yet, asks, and then goes where the user was
/// going. Each editor page calls it from <c>OnNavigatingFrom</c>.
/// </summary>
internal sealed class LeaveGuard
{
    private readonly Page _page;
    private readonly EditorViewModel _editor;
    private bool _settled;

    public LeaveGuard(Page page, EditorViewModel editor)
    {
        _page = page;
        _editor = editor;
        editor.AskToDiscard = unsaved => UnsavedChanges.AskToDiscardAsync(page.XamlRoot, unsaved);
    }

    public void OnNavigatingFrom(NavigatingCancelEventArgs e)
    {
        if (_settled || !_editor.HasUnsavedChanges)
        {
            return;
        }

        e.Cancel = true;
        _ = AskThenLeaveAsync(e.SourcePageType, e.Parameter, e.NavigationMode);
    }

    private async Task AskThenLeaveAsync(Type page, object? parameter, NavigationMode mode)
    {
        if (await UnsavedChanges.SettleAsync(_page.XamlRoot, _editor))
        {
            _settled = true;
            App.Shell.Resume(page, parameter, mode);
        }
        else
        {
            App.Shell.ShowPageInPane();
        }
    }
}
