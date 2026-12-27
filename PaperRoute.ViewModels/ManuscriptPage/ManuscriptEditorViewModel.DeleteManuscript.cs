using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage;

// Delete Manuscript... in the page's More menu (X1; #423's item on the page,
// built at the second wave's join). Today's page asks the card's typed-DELETE
// window for the working copy's title (EditManuscriptForm.vb:4175-4193),
// removes the record it shows, saves the library, says 'Deleted "<title>".'
// and goes back to the page the manuscript was opened from, asking nothing
// more: "The manuscript is gone, so there is nothing left to ask about"
// (Form1.ManuscriptPage.vb:1218-1246).
//
// Here the store removes that one record by reference
// (IManuscriptStore.DeleteManuscriptRecordAsync), never every record that
// shares its Id, and only after the library was written (D6): a failed write
// keeps the record and the page, edits included, and says why, as the
// Board's Delete... does. The item is on while the library may be written
// now; off, with the read-only rule's line or the busy line, otherwise
// (WhyNoDelete), checked again when it runs and after the window closes.
public sealed partial class ManuscriptEditorViewModel
{
    // A delete runs: the item is off until it has ended.
    private bool _deletingRecord;

    // CanDeleteManuscript and WhyNoDelete as the More menu was last told them.
    private bool _deleteSaid;
    private string _whyNoDeleteSaid = string.Empty;

    // Why Delete Manuscript is off now, empty when the library may be
    // written now: the read-only line (WhyReadOnly), then the busy line while
    // a save, a delete or other library work runs.
    public string WhyNoDelete =>
        WhyReadOnly is { Length: > 0 } line ? line
        : _deletingRecord || IsSaving || IsLibraryBusy || _store.IsBusy ? LibrarySaveReport.SavingText
        : string.Empty;

    [RelayCommand(CanExecute = nameof(CanDeleteManuscript))]
    private async Task DeleteManuscriptAsync()
    {
        if (_shownId is not Guid id || !IsLoaded || Copy.IsNew)
        {
            return;
        }

        // The menu is a popup the window's input gate does not hold, and the
        // page's own save does not turn the item off (RefreshDeleteManuscript).
        if (!CanDeleteManuscript)
        {
            if (WhyNoDelete is { Length: > 0 } off)
            {
                _interactions.Notice(off);
            }

            return;
        }

        if (_store.Find(id) is not { } record)
        {
            _interactions.Notice(BoardViewModel.NoLongerInLibrary);
            return;
        }

        if (!await PageInteractions.ConfirmDeleteManuscriptAsync(Copy.Working.Title ?? string.Empty))
        {
            return;
        }

        // Again after the window: the library may have become busy, or the
        // page shown another record, meanwhile.
        if (!CanDeleteManuscript || _shownId != id)
        {
            if (WhyNoDelete is { Length: > 0 } why)
            {
                _interactions.Notice(why);
            }

            return;
        }

        string title = FilingSteps.ResultTitle(record);
        ManuscriptSaveResult result;
        SetDeletingRecord(true);
        try
        {
            result = await _store.DeleteManuscriptRecordAsync(record, CancellationToken.None);
        }
        finally
        {
            SetDeletingRecord(false);
        }

        switch (result.Outcome)
        {
            case ManuscriptSaveOutcome.Saved:
                _interactions.Notice(LibrarySaveReport.WithWarning(BoardViewModel.DeletedStart + title + "\".", result.Warning));

                // The record is gone: the working copy goes with no question,
                // and the page the manuscript was opened from shows, not
                // recorded in the history (Form1.ManuscriptPage.vb:1232-1244).
                Abandon();
                if (_navigator is { } navigator)
                {
                    await navigator.GoAsync(new PageRequest(navigator.Origin), recordHistory: false);
                }

                return;

            case ManuscriptSaveOutcome.Failed:
                _interactions.Notice(LibrarySaveReport.CouldNotSave(result.Message));
                return;

            default:
                _interactions.Notice(_store.IsBusy || IsLibraryBusy || _store.Manuscripts.Any(item => ReferenceEquals(item, record))
                    ? BoardViewModel.BusyTryAgain
                    : BoardViewModel.NoLongerInLibrary);
                return;
        }
    }

    // UpdateCanSave's line: the item and the More button follow what may be
    // written now (the store's state, library work, a load). While the page's
    // own save or delete writes nothing on the page changes but the bar's hint
    // (F-9): the item is read again when the write has ended, and the command
    // checks again when it runs.
    private void RefreshDeleteManuscript()
    {
        if (_writing || IsSaving || _deletingRecord)
        {
            return;
        }

        string why = WhyNoDelete;
        if (!string.Equals(why, _whyNoDeleteSaid, StringComparison.Ordinal))
        {
            _whyNoDeleteSaid = why;
            OnPropertyChanged(nameof(WhyNoDelete));
        }

        bool now = CanDeleteManuscript;
        if (now == _deleteSaid)
        {
            return;
        }

        _deleteSaid = now;
        OnPropertyChanged(nameof(CanDeleteManuscript));
        OnPropertyChanged(nameof(ShowsMoreActions));
        DeleteManuscriptCommand.NotifyCanExecuteChanged();
    }

    private void SetDeletingRecord(bool deleting)
    {
        _deletingRecord = deleting;
        UpdateCanSave();
    }
}
