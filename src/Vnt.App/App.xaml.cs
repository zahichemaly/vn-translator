using Microsoft.UI.Xaml;
using Vnt.Workflows;

namespace Vnt.App;

/// <summary>Starts the app: reads the command line, finds vnt's tool folder and opens the main window.</summary>
public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    /// <summary>What the pages share: the services and the open project.</summary>
    internal static AppSession Session { get; private set; } = null!;

    /// <summary>The window, which navigates between the pages.</summary>
    internal static MainWindow Shell { get; private set; } = null!;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        AppOptions options = AppOptions.Parse(Environment.GetCommandLineArgs().Skip(1).ToList());
        if (options.SmokeTestReport is { } report)
        {
            // A crash still leaves a report, saying what went wrong.
            UnhandledException += (_, e) => SmokeTest.WriteCrash(report, e.Exception);
        }

        string toolDirectory = ToolFolder.Find(AppContext.BaseDirectory, options.ToolDirectory);
        Session = new AppSession(VntServices.CreateDefault(toolDirectory), toolDirectory);
        Shell = new MainWindow(Session, options);
        Shell.Activate();
    }
}
