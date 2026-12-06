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

    /// <summary>Visible when the value is true and there's text to show.</summary>
    public static Visibility ShownWhen(bool value, string? text) => value ? Shown(text) : Visibility.Collapsed;

    public static bool Not(bool value) => !value;

    /// <summary>The accent button's style for the step to take now, the standard one otherwise.</summary>
    public static Style ButtonStyle(bool accent) =>
        (Style)Application.Current.Resources[accent ? "AccentButtonStyle" : "DefaultButtonStyle"];

    /// <summary>Opens a file in the program Windows uses for it, or in Notepad when there's none.</summary>
    internal static void OpenFile(string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // No program is set for the file's type.
            Process.Start(new ProcessStartInfo { FileName = "notepad.exe", ArgumentList = { path }, UseShellExecute = false })?.Dispose();
        }
    }

    /// <summary>Opens a folder in File Explorer, as <c>vnt open</c> does.</summary>
    internal static void OpenFolder(string folder)
    {
        if (Directory.Exists(folder))
        {
            Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true })?.Dispose();
        }
    }
}
