using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;

namespace Vnt.App.Views;

/// <summary>Glossary: terms with the English they always get.</summary>
public sealed partial class GlossaryPage : Page, IAppPage, IEditorPage
{
    private readonly PageLoad _load = new();
    private readonly LeaveGuard _guard;

    public GlossaryPage()
    {
        InitializeComponent();
        _guard = new LeaveGuard(this, ViewModel);
        ViewModel.TermAdded += OnTermAdded;
    }

    public GlossaryViewModel ViewModel { get; } = new(App.Session);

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

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TermViewModel term })
        {
            ViewModel.Remove(term);
        }
    }

    /// <summary>Opens the lines editor on the lines with this term.</summary>
    private void OnShowLines(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string term } && term.Trim().Length > 0)
        {
            App.Shell.Navigate(AppPage.Lines, new LinesTarget(Search: term.Trim()));
        }
    }

    /// <summary>Scrolls to a new row and puts the cursor in its Japanese, once the list shows it.</summary>
    private void OnTermAdded(object? sender, TermViewModel term)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            int index = ViewModel.Terms.Count - 1;
            if (index >= 0 && TermList.GetOrCreateElement(index) is FrameworkElement row)
            {
                row.UpdateLayout();
                row.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
                if (row is Panel { Children.Count: > 0 } panel && panel.Children[0] is TextBox box)
                {
                    box.Focus(FocusState.Keyboard);
                }
            }
        });
    }
}
