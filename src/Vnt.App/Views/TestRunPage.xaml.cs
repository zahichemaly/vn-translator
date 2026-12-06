using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;

namespace Vnt.App.Views;

/// <summary>Test patch: the cases of test-run.json.</summary>
public sealed partial class TestRunPage : Page, IAppPage, IEditorPage
{
    private readonly PageLoad _load = new();
    private readonly LeaveGuard _guard;

    public TestRunPage()
    {
        InitializeComponent();
        _guard = new LeaveGuard(this, ViewModel);
        ViewModel.CaseAdded += OnCaseAdded;
    }

    public TestRunViewModel ViewModel { get; } = new(App.Session);

    EditorViewModel IEditorPage.Editor => ViewModel;

    Task IAppPage.Ready => _load.Ready;

    string? IAppPage.Problem => ViewModel.Message is { Severity: InfoBarSeverity.Error } message ? message.Text : null;

    string IAppPage.Describe() => ViewModel.Describe();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.Attach();
        _load.Start(ViewModel.LoadAsync);
    }

    protected override void OnNavigatingFrom(NavigatingCancelEventArgs e)
    {
        base.OnNavigatingFrom(e);
        _guard.OnNavigatingFrom(e);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        ViewModel.Detach();
    }

    private void OnSaveInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (ViewModel.Save.CanExecute(null))
        {
            ViewModel.Save.Execute(null);
        }
    }

    private void OnMoveUp(object sender, RoutedEventArgs e) => MoveCase(sender, -1);

    private void OnMoveDown(object sender, RoutedEventArgs e) => MoveCase(sender, 1);

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TestCaseViewModel test })
        {
            ViewModel.Remove(test);
        }
    }

    private void MoveCase(object sender, int step)
    {
        if (sender is FrameworkElement { DataContext: TestCaseViewModel test })
        {
            ViewModel.Move(test, step);
        }
    }

    /// <summary>Scrolls to a new case and puts the cursor in its text, once the list shows it.</summary>
    private void OnCaseAdded(object? sender, TestCaseViewModel test)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            int index = ViewModel.Cases.Count - 1;
            if (index >= 0 && CaseList.GetOrCreateElement(index) is Grid card)
            {
                card.UpdateLayout();
                card.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
                if (card.Children.OfType<TextBox>().FirstOrDefault() is { } text)
                {
                    text.Focus(FocusState.Keyboard);
                }
            }
        });
    }
}
