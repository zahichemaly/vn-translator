using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Vnt.App.ViewModels;
using Vnt.Core;

namespace Vnt.App.Controls;

/// <summary>
/// Shows a <see cref="PageMessage"/>: an error, a warning or what an action did, with the error's fix as a button that
/// opens the page where it's made. Takes no room when there's no message.
/// </summary>
public sealed partial class NoticeBar : UserControl
{
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(PageMessage), typeof(NoticeBar), new PropertyMetadata(null, (d, _) => ((NoticeBar)d).Update()));

    public static readonly DependencyProperty IsClosableProperty = DependencyProperty.Register(
        nameof(IsClosable), typeof(bool), typeof(NoticeBar), new PropertyMetadata(true, (d, _) => ((NoticeBar)d).Update()));

    public NoticeBar()
    {
        InitializeComponent();
    }

    public PageMessage? Message
    {
        get => GetValue(MessageProperty) as PageMessage;
        set => SetValue(MessageProperty, value);
    }

    /// <summary>The message can be closed; false for a message that stays while its cause does.</summary>
    public bool IsClosable
    {
        get => (bool)GetValue(IsClosableProperty);
        set => SetValue(IsClosableProperty, value);
    }

    private void Update()
    {
        PageMessage? message = Message;
        Bar.IsClosable = IsClosable;
        if (message is null)
        {
            Bar.IsOpen = false;
            Visibility = Visibility.Collapsed;
            return;
        }

        Bar.Severity = message.Severity;
        Bar.Message = message.Text;
        Bar.ActionButton = message.Fix is { } fix && Fixes.ButtonText(fix.Action) is { } text ? FixButton(fix, text)
            : message.Link is { } link ? LinkButton(link)
            : null;
        Bar.IsOpen = true;
        Visibility = Visibility.Visible;
    }

    private static Button FixButton(VntFix fix, string text)
    {
        var button = new Button { Content = text };
        button.Click += (_, _) => App.Shell.Fix(fix);
        return button;
    }

    private static Button LinkButton(PageLink link)
    {
        var button = new Button { Content = link.Text };
        button.Click += (_, _) => App.Shell.Navigate(link.Page, link.Parameter);
        return button;
    }

    private void OnClosed(InfoBar sender, InfoBarClosedEventArgs args) => Visibility = Visibility.Collapsed;
}
