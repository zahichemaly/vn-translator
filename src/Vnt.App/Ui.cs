using System.Diagnostics;
using Microsoft.UI.Xaml;

namespace Vnt.App;

/// <summary>Small conversions for <c>x:Bind</c> function bindings, and opening folders and files.</summary>
public static class Ui
{
    /// <summary>Visible when there's text to show.</summary>
    public static Visibility Shown(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Visible when the value is false.</summary>
    public static Visibility Hidden(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static bool Not(bool value) => !value;

    /// <summary>Opens a folder in File Explorer, as <c>vnt open</c> does.</summary>
    internal static void OpenFolder(string folder)
    {
        if (Directory.Exists(folder))
        {
            Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true })?.Dispose();
        }
    }
}
