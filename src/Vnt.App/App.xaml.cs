using Microsoft.UI.Xaml;

namespace Vnt.App;

/// <summary>Starts the app: reads the command line and opens the main window.</summary>
public partial class App : Application
{
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        AppOptions options = AppOptions.Parse(Environment.GetCommandLineArgs().Skip(1).ToList());
        _window = new MainWindow(options);
        _window.Activate();
    }
}
