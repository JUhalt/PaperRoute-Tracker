using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.Reports;

namespace PaperRoute.ViewModels.ManuscriptPage.Route;

// The Route Report in the Route section (#433, build 18, REPORT; target map
// row 47): what Route Report... of the page's More menu opens
// (SaveRouteReport, Form1.Reports.vb:45-58), as a panel in place of the
// route until it is closed. It reports the saved record, as today's did
// (FindManuscript, Form1.ManuscriptPage.vb:816): unsaved edits on the page
// are not in it, and after the page's Save the preview follows the record
// saved. A page that is left, or shows another manuscript or none, closes it.
public sealed partial class RouteSection
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReport))]
    [NotifyPropertyChangedFor(nameof(ShowsRoute))]
    private ReportPanelViewModel? _report;

    // The manuscript the open report is about.
    private Guid _reportOf;

    // Raised as the panel closes, while it still shows, so the view sees
    // where the keyboard is and gives it back to the page once the panel has
    // gone.
    public event EventHandler? ReportClosing;

    public bool HasReport => Report is not null;

    // The route itself shows while no report does.
    public bool ShowsRoute => Report is null;

    // Opens the report of the saved record the page shows; false when the
    // page shows none. A report already open stays as it is.
    internal bool OpenReport()
    {
        if (_frame.RouteRecord is not { } saved)
        {
            return false;
        }

        if (Report is { } open && _reportOf == saved.Id)
        {
            open.RequestFocus();
            return true;
        }

        DismissReport();
        Guid id = saved.Id;
        DateTime today = _frame.RouteToday;
        var panel = new ReportPanelViewModel(
            ReportWords.RouteTitle,
            () => _frame.RouteRecord is { } record && record.Id == id ? ReportWords.RouteFileName(record) : ReportWords.RouteFileName(saved),
            ReportWords.SavedRouteStart,
            choices: null,
            (_, _) => _frame.RouteRecord is { } record && record.Id == id ? ReportService.RouteReport(record, today) : null,
            _frame.ReportInteractions,
            _frame.ReportBusy,
            previewWait: null,
            OnReportClosed);
        _reportOf = id;
        Report = panel;
        panel.RequestFocus();
        return true;
    }

    // The section read its record anew (a load, a discard, a save, a library
    // changed elsewhere): an open report follows the saved record, and goes
    // when the page shows another manuscript or none.
    private void ReportFollowsRecord()
    {
        if (Report is not { } panel)
        {
            return;
        }

        if (_frame.RouteRecord is not { } saved || saved.Id != _reportOf)
        {
            ReportClosing?.Invoke(this, EventArgs.Empty);
            DismissReport();
            return;
        }

        panel.Refresh();
    }

    // The panel goes with nothing saved: another report opens, or the page is left.
    internal void DismissReport()
    {
        if (Report is { } panel)
        {
            panel.Dismiss();
            Report = null;
        }
    }

    private void OnReportClosed(ReportPanelViewModel panel)
    {
        if (ReferenceEquals(Report, panel))
        {
            ReportClosing?.Invoke(this, EventArgs.Empty);
            Report = null;
        }
    }
}
