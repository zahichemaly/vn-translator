namespace Vnt.App.ViewModels;

/// <summary>
/// What every editor's view-model has: the changes not saved yet, Save and Reload. Changes stay in the app until Save
/// writes them; leaving the page or closing the window with some asks first (<see cref="Views.UnsavedChanges"/>).
/// </summary>
public abstract partial class EditorViewModel : PageViewModel
{
    private bool _isLoading;

    protected EditorViewModel(AppSession session)
        : base(session)
    {
        Save = new AsyncCommand(async () => await SaveAsync(), () => HasUnsavedChanges && !IsLoading && !Session.IsBusy);
        Reload = new AsyncCommand(ReloadAsync, () => !IsLoading);
    }

    /// <summary>
    /// Why Save is greyed out while there are changes: a translation or another change is running, and the files
    /// are written once it's done.
    /// </summary>
    public string SaveWaitText => HasUnsavedChanges && Session.IsBusy
        ? Session.Translation.IsRunning ? "Save waits for the translation to finish." : "Save waits for the change being made."
        : "";

    /// <summary>
    /// True for an editor of files a translation writes, such as the lines, which are read again when it finishes.
    /// </summary>
    protected virtual bool ReadsTranslations => false;

    /// <summary>
    /// Asks whether to drop the changes not saved yet, with the words of <see cref="UnsavedText"/>: true to drop
    /// them. Set by the page, which shows the dialog.
    /// </summary>
    public Func<string, Task<bool>>? AskToDiscard { get; set; }

    public bool IsLoading
    {
        get => _isLoading;
        protected set
        {
            if (Set(ref _isLoading, value))
            {
                Save.Refresh();
                Reload.Refresh();
            }
        }
    }

    /// <summary>How many changes aren't saved yet.</summary>
    public abstract int UnsavedCount { get; }

    public bool HasUnsavedChanges => UnsavedCount > 0;

    /// <summary>"3 lines not saved", or empty when everything is saved.</summary>
    public virtual string UnsavedText => UnsavedCount == 0 ? "" : $"{PipelineText.Count(UnsavedCount, UnsavedNoun)} not saved";

    /// <summary>What a change is, for <see cref="UnsavedText"/>: "line", "name"…</summary>
    protected virtual string UnsavedNoun => "change";

    public AsyncCommand Save { get; }

    public AsyncCommand Reload { get; }

    /// <summary>Reads the files and shows them; any changes not saved are lost, so callers ask first.</summary>
    public abstract Task LoadAsync();

    /// <summary>Saves the changes; false when they couldn't be saved, and the page says why.</summary>
    public async Task<bool> SaveAsync()
    {
        if (!HasUnsavedChanges)
        {
            return true;
        }

        try
        {
            Message = await SaveChangesAsync();
            return true;
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
            return false;
        }
    }

    /// <summary>Forgets the changes not saved yet, as when the user leaves without saving.</summary>
    public abstract void DiscardChanges();

    /// <summary>Writes the changes, through the session's gate, and says what was saved.</summary>
    protected abstract Task<PageMessage?> SaveChangesAsync();

    /// <summary>Follows the session while the page shows: Save waits for a change to finish.</summary>
    public void Attach()
    {
        Session.PropertyChanged -= OnSessionChanged;
        Session.PropertyChanged += OnSessionChanged;
        Session.Translation.Finished -= OnTranslationFinished;
        Session.Translation.Finished += OnTranslationFinished;
    }

    /// <summary>Stops following the session, when the page is left.</summary>
    public void Detach()
    {
        Session.PropertyChanged -= OnSessionChanged;
        Session.Translation.Finished -= OnTranslationFinished;
    }

    /// <summary>Tells the bindings and the Save button that the changes not saved yet changed.</summary>
    protected void OnUnsavedChanged()
    {
        OnPropertyChanged(nameof(UnsavedCount));
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(UnsavedText));
        OnPropertyChanged(nameof(SaveWaitText));
        Save.Refresh();
    }

    private void OnSessionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSession.IsBusy))
        {
            OnPropertyChanged(nameof(SaveWaitText));
            Save.Refresh();
        }
    }

    /// <summary>
    /// A translation wrote new lines: they're read again at once, or, with changes not saved, once the user saves
    /// and reads again, since reading drops the changes.
    /// </summary>
    private async void OnTranslationFinished(object? sender, EventArgs e)
    {
        if (!ReadsTranslations || IsLoading)
        {
            return;
        }

        if (HasUnsavedChanges)
        {
            Message = PageMessage.Info("A translation finished. Save your changes, then select Read again to see its lines.");
            return;
        }

        await LoadAsync();
    }

    /// <summary>Reads the files again, after asking whether to drop the changes not saved yet.</summary>
    private async Task ReloadAsync()
    {
        if (HasUnsavedChanges)
        {
            if (AskToDiscard is null || !await AskToDiscard(UnsavedText))
            {
                return;
            }

            DiscardChanges();
        }

        Message = null;
        await LoadAsync();
    }
}
