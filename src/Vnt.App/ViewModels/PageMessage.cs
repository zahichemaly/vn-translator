using Microsoft.UI.Xaml.Controls;
using Vnt.Core;
using Vnt.Translation;

namespace Vnt.App.ViewModels;

/// <summary>
/// A message shown above a page or one of its sections: an error with its fix as a button, a warning, or what an
/// action did. A class rather than a record, so the same words shown twice still count as a new message.
/// </summary>
public sealed partial class PageMessage
{
    public PageMessage(InfoBarSeverity severity, string text, VntFix? fix = null)
    {
        Severity = severity;
        Text = text;
        Fix = fix;
    }

    public InfoBarSeverity Severity { get; }

    public string Text { get; }

    /// <summary>What the user can do about it, shown as a button when the app has a page for it.</summary>
    public VntFix? Fix { get; }

    /// <summary>A page to go to next, shown as a button when there's no fix: the lines a translation left for review, say.</summary>
    internal PageLink? Link { get; private init; }

    /// <summary>The same message with a button that opens a page.</summary>
    internal PageMessage WithLink(string text, AppPage page, object? parameter = null) =>
        new(Severity, Text, Fix) { Link = new PageLink(text, page, parameter) };

    public static PageMessage Success(string text) => new(InfoBarSeverity.Success, text);

    public static PageMessage Warning(string text) => new(InfoBarSeverity.Warning, text);

    public static PageMessage Info(string text) => new(InfoBarSeverity.Informational, text);

    /// <summary>
    /// An error: the problem with its fix as a button when the app has a page for the fix; otherwise the whole message,
    /// which says what to do in the command line's words.
    /// </summary>
    public static PageMessage Error(Exception ex, InfoBarSeverity severity = InfoBarSeverity.Error) =>
        ex switch
        {
            VntException { Fix: { } fix } vnt when Fixes.ButtonText(fix.Action) is not null => new PageMessage(severity, vnt.Problem, fix),
            ProviderException { Fix: { } fix } provider when Fixes.ButtonText(fix.Action) is not null => new PageMessage(severity, provider.Problem, fix),
            _ => new PageMessage(severity, ex.Message),
        };

    /// <summary>The errors a page shows instead of closing the app: problems with the user's files, game or settings.</summary>
    public static bool IsExpected(Exception ex) =>
        ex is VntException or IOException or UnauthorizedAccessException or ProviderException or ArgumentException;
}

/// <summary>A button on a message that opens a page, with what the page needs to show, such as the lines to review.</summary>
internal sealed record PageLink(string Text, AppPage Page, object? Parameter);
