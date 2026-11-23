using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
namespace Vnt.Application;
public partial class App : Microsoft.UI.Xaml.Application
{
    private Window? _window;
    public App()
    {
        InitializeComponent();
        UnhandledException += (_, args) => MessageBoxW(0,
            "An unexpected desktop error occurred. Saved project files remain available through vnt.exe.\n\n" + args.Exception,
            "VN Translator — unexpected error", 0x10);
    }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try { _window = new MainWindow(); _window.Activate(); }
        catch (Exception ex)
        {
            MessageBoxW(0, "The graphical application could not start. Run vnt.exe from this folder to use the CLI.\n\n" + ex,
                "VN Translator — startup error", 0x10);
            throw;
        }
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(nint window, string text, string caption, uint type);
}
