using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.ManuscriptPage.Route;
using PaperRoute.ViewModels.Reports;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage;

// Route Report... in the page's More menu (#433, build 18, REPORT), today's
// first item there (Form1.ManuscriptPage.vb:816): the page shows its Route
// section, as a section of the manuscript shown, so unsaved edits stay and
// nothing is asked, and the section opens the report of the saved record
// (RouteSection.OpenReport). The item is on while a saved record shows and
// no library work runs; a report writes nothing to the library, so it is on
// for a library that cannot be saved too. A new manuscript the library does
// not hold yet has no saved record to report, as today's item did nothing
// for one (FindManuscript answered Nothing, Form1.Reports.vb:47).
public sealed partial class ManuscriptEditorViewModel
{
    // CanRouteReport as the More menu was last told it.
    private bool _routeReportSaid;

    public string RouteReportText => ReportWords.RouteMenuItem;

    // A saved record shows, the page has its Route section, and no save or
    // library work runs.
    public bool CanRouteReport =>
        IsLoaded && !Copy.IsNew && Header is not null && !IsSaving && !IsLibraryBusy && !_store.IsBusy
        && Sections.Any(section => section is RouteSection);

    // What a report's panel says its result through, and the flag it waits on.
    internal IInteractions ReportInteractions => _interactions;

    internal LibraryBusy? ReportBusy => _busy;

    [RelayCommand(CanExecute = nameof(CanRouteReport))]
    private async Task RouteReportAsync()
    {
        // The menu is a popup the window's input gate does not hold.
        if (_shownId is not Guid id || !CanRouteReport)
        {
            if (IsLoaded && (IsSaving || IsLibraryBusy || _store.IsBusy))
            {
                _interactions.Notice(LibrarySaveReport.SavingText);
            }

            return;
        }

        if (!await GoAsync(PageRequest.ManuscriptAt(id, ManuscriptSectionKeys.Route)))
        {
            return;
        }

        // The navigator shows a new section of the page shown; the same
        // section asked again changes nothing there, so it is selected here.
        if (_shownId != id || !ShowSection(ManuscriptSectionKeys.Route))
        {
            return;
        }

        Sections.OfType<RouteSection>().FirstOrDefault()?.OpenReport();
    }

    // Hidden's line: the page is left, and its report closes with it, as the
    // Insights page's does, so the Route shows the route when it is next
    // opened there (from the Board's View route or the Route Map).
    private void CloseRouteReport()
    {
        foreach (RouteSection section in Sections.OfType<RouteSection>())
        {
            section.DismissReport();
        }
    }

    // UpdateCanSave's line: the item and the More button follow what shows
    // and whether library work runs. While the page's own save or delete
    // writes nothing on the page changes but the bar's hint (F-9), as for
    // Delete Manuscript: the item is read again when the write has ended,
    // and the command checks again when it runs.
    private void RefreshRouteReport()
    {
        if (_writing || IsSaving || _deletingRecord)
        {
            return;
        }

        bool now = CanRouteReport;
        if (now == _routeReportSaid)
        {
            return;
        }

        _routeReportSaid = now;
        OnPropertyChanged(nameof(CanRouteReport));

        // Delete Manuscript's refresh, which follows this one, tells the More
        // button itself when its own item changes: told once, not twice.
        if (CanDeleteManuscript == _deleteSaid)
        {
            OnPropertyChanged(nameof(ShowsMoreActions));
        }

        RouteReportCommand.NotifyCanExecuteChanged();
    }
}
