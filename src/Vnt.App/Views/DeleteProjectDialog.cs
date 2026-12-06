using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Vnt.App.ViewModels;
using Vnt.Workflows.Projects;

namespace Vnt.App.Views;

/// <summary>The question before a project is deleted, from its card or its settings.</summary>
internal static class DeleteProjectDialog
{
    /// <summary>True to delete; Cancel is the default button.</summary>
    public static async Task<bool> AskAsync(XamlRoot root, DeletePlan plan)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = $"Delete {plan.Project.Name}?",
            Content = new TextBlock
            {
                Text = ProjectDeletion.Describe(plan),
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            },
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        try
        {
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
        catch (COMException)
        {
            return false; // Another dialog is open: the user answers that one first.
        }
    }
}
