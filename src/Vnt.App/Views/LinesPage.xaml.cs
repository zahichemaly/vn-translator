using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Vnt.App.ViewModels;
using Windows.System;

namespace Vnt.App.Views;

/// <summary>Lines: every line to translate, filtered, with the selected one edited below the list.</summary>
public sealed partial class LinesPage : Page, IAppPage, IEditorPage
{
    private readonly PageLoad _load = new();
    private readonly LeaveGuard _guard;

    public LinesPage()
    {
        InitializeComponent();
        _guard = new LeaveGuard(this, ViewModel);
        ViewModel.SelectionMoved += OnSelectionMoved;
    }

    public LinesViewModel ViewModel { get; } = new(App.Session);

    EditorViewModel IEditorPage.Editor => ViewModel;

    Task IAppPage.Ready => _load.Ready;

    string? IAppPage.Problem => ViewModel.Message is { Severity: InfoBarSeverity.Error } message ? message.Text : null;

    string IAppPage.Describe() => ViewModel.Describe();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.OpenAt(e.Parameter as LinesTarget);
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

    /// <summary>Enter in the list goes to the English of the selected line.</summary>
    private void OnListKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && ViewModel.HasCurrent)
        {
            e.Handled = true;
            FocusEnglish();
        }
    }

    /// <summary>Ctrl+Enter approves and goes on; Ctrl+Up and Ctrl+Down go to the line before or after.</summary>
    private void OnEnglishKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!IsControlDown())
        {
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Enter:
                e.Handled = true;
                ViewModel.ApproveAndNext();
                FocusEnglish();
                break;
            case VirtualKey.Up:
                e.Handled = true;
                ViewModel.Move(-1);
                FocusEnglish();
                break;
            case VirtualKey.Down:
                e.Handled = true;
                ViewModel.Move(1);
                FocusEnglish();
                break;
        }
    }

    private void OnApproveAndNext(object sender, RoutedEventArgs e)
    {
        ViewModel.ApproveAndNext();
        FocusEnglish();
    }

    /// <summary>Puts a placeholder into the English where the cursor is, in place of any selected text.</summary>
    private void OnPlaceholderClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string placeholder })
        {
            return;
        }

        int start = Math.Min(EnglishBox.SelectionStart, EnglishBox.Text.Length);
        EnglishBox.SelectedText = placeholder;
        EnglishBox.Focus(FocusState.Programmatic);
        EnglishBox.Select(start + placeholder.Length, 0);
    }

    private void OnSelectionMoved(object? sender, EventArgs e)
    {
        if (ViewModel.SelectedItem is { } item)
        {
            LineList.ScrollIntoView(item);
        }
    }

    /// <summary>Puts the cursor at the end of the English, once the box shows the new line's text.</summary>
    private void FocusEnglish()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            EnglishBox.Focus(FocusState.Keyboard);
            EnglishBox.Select(EnglishBox.Text.Length, 0);
        });
    }

    private static bool IsControlDown() =>
        Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
}
