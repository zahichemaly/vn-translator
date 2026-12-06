using Vnt.Workflows;

namespace Vnt.App.ViewModels;

/// <summary>What every page's view-model has: the session, and the message shown at the top of the page.</summary>
public abstract partial class PageViewModel : ObservableObject
{
    private PageMessage? _message;

    protected PageViewModel(AppSession session)
    {
        Session = session;
    }

    /// <summary>The message at the top of the page: an error, or what the last action did.</summary>
    public PageMessage? Message
    {
        get => _message;
        set => Set(ref _message, value);
    }

    protected AppSession Session { get; }

    protected VntServices Services => Session.Services;

    /// <summary>A line about what the page shows, for the smoke test's report.</summary>
    public abstract string Describe();
}
