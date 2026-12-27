using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage;

// Check for Publication... in the page's More menu (#422, build 7, PUBCHECK),
// today's second item there (Form1.ManuscriptPage.vb:817, 1196-1215): "A
// check can mark the saved manuscript published, so the page must match the
// library first; afterwards it shows the saved version." With unsaved work
// the page says today's sentence in the window's line and stays. Otherwise
// Import & Export shows with Check for Publications open for this one
// manuscript, listed first and alone checked, and when that panel closes
// this page shows again with the record as it was saved
// (ImportExportViewModel.OpenPublicationCheckFor). Both are moves like any
// other, so Back from here then leads to Import & Export, as its link says.
//
// The item is on while a saved record shows and the library may be written
// now, since what a check finds is saved at once; off, with the read-only
// rule's line or the busy line, otherwise. What else stops the check (Work
// offline, the service turned off, another panel of that page at work) is
// said when the item is chosen, and the page stays.
public sealed partial class ManuscriptEditorViewModel
{
    // Today's item (:817) and its box (:1203-1204).
    public const string CheckForPublicationText = "Check for Publication...";

    public const string SaveOrDiscardFirst = "Save or discard your changes to this manuscript first, then check for a publication.";

    // CanCheckForPublication and WhyNoCheckForPublication as the More menu was last told them.
    private bool _checkForPublicationSaid;
    private string _whyNoCheckForPublicationSaid = string.Empty;

    // Why the item is off now, empty when the library may be written now.
    public string WhyNoCheckForPublication =>
        WhyReadOnly is { Length: > 0 } line ? line
        : _deletingRecord || IsSaving || IsLibraryBusy || _store.IsBusy ? LibrarySaveReport.SavingText
        : string.Empty;

    public bool CanCheckForPublication =>
        IsLoaded && !Copy.IsNew && Header is not null && _navigator is not null && WhyNoCheckForPublication.Length == 0;

    [RelayCommand(CanExecute = nameof(CanCheckForPublication))]
    private async Task CheckForPublicationAsync()
    {
        if (_shownId is not Guid id || !IsLoaded || Copy.IsNew || _navigator is not { } navigator)
        {
            return;
        }

        // The menu is a popup the window's input gate does not hold.
        if (!CanCheckForPublication)
        {
            if (WhyNoCheckForPublication is { Length: > 0 } off)
            {
                _interactions.Notice(off);
            }

            return;
        }

        if (HasUnsavedWork)
        {
            _interactions.Notice(SaveOrDiscardFirst);
            return;
        }

        if (navigator.KeptPage(PageKey.ImportExport) is not ImportExportViewModel page)
        {
            return;
        }

        if (page.WhyNoPublicationCheckNow() is { Length: > 0 } why)
        {
            _interactions.Notice(why);
            return;
        }

        if (!await navigator.GoAsync(PageRequest.ForPage(PageKey.ImportExport)))
        {
            return;
        }

        if (page.OpenPublicationCheckFor(id) is { Length: > 0 } whyNot)
        {
            _interactions.Notice(whyNot);
        }
    }

    // UpdateCanSave's line, before Route Report's and Delete Manuscript's:
    // the item and the More button follow what shows and what may be written
    // now. While the page's own save or delete writes nothing on the page
    // changes but the bar's hint (F-9), as for those two.
    private void RefreshCheckForPublication()
    {
        if (_writing || IsSaving || _deletingRecord)
        {
            return;
        }

        string why = WhyNoCheckForPublication;
        if (!string.Equals(why, _whyNoCheckForPublicationSaid, StringComparison.Ordinal))
        {
            _whyNoCheckForPublicationSaid = why;
            OnPropertyChanged(nameof(WhyNoCheckForPublication));
        }

        bool now = CanCheckForPublication;
        if (now == _checkForPublicationSaid)
        {
            return;
        }

        _checkForPublicationSaid = now;
        OnPropertyChanged(nameof(CanCheckForPublication));

        // The two refreshes that follow tell the More button themselves when
        // their own item changes: told once, not twice.
        if (CanRouteReport == _routeReportSaid && CanDeleteManuscript == _deleteSaid)
        {
            OnPropertyChanged(nameof(ShowsMoreActions));
        }

        CheckForPublicationCommand.NotifyCanExecuteChanged();
    }
}
