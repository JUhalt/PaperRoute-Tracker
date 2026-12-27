using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Reports;

namespace PaperRoute.ViewModels.Insights;

// Pipeline Report... on the Insights page (#433, build 18, REPORT): today's
// button at the page header's right (Form1.Insights.vb:130-136) and what it
// opens (SavePipelineReport, Form1.Reports.vb:22-42), as a panel in the page
// in place of its figures and views until it is closed (target map row 47).
//
// The report is given what today's is: every manuscript, by shelf and then
// by title; the session's day; and "Prepared by" the author the library
// marks as the person. A library with no manuscript opens nothing and says
// today's line. While library work runs the button is off. A visit that
// ends closes the panel, as leaving today's page was not possible while its
// window was open.
public sealed partial class InsightsViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReport))]
    [NotifyCanExecuteChangedFor(nameof(OpenPipelineReportCommand))]
    private ReportPanelViewModel? _report;

    // Raised as the panel closes, while it still shows, so the view sees
    // where the keyboard is and gives it back to the button that opened the
    // panel once it has gone.
    public event EventHandler? ReportClosing;

    public string PipelineReportText => ReportWords.PipelineButton;

    public string PipelineReportHelp => ReportWords.PipelineButtonHelp;

    // The panel shows in place of the figures and the views.
    public bool HasReport => Report is not null;

    [RelayCommand(CanExecute = nameof(CanOpenPipelineReport))]
    private void OpenPipelineReport()
    {
        if (!CanOpenPipelineReport())
        {
            return;
        }

        IReadOnlyList<Manuscript> choices = ReportChoices();
        if (choices.Count == 0)
        {
            _services.Interactions.Notice(ReportWords.AddAManuscriptFirst);
            return;
        }

        DateTime today = _services.Session.Today;
        string preparedBy = PreparedBy();
        var panel = new ReportPanelViewModel(
            ReportWords.PipelineTitle,
            () => ReportWords.PipelineFileName(today),
            ReportWords.SavedPipelineStart,
            choices,
            (chosen, deadlines) => ReportService.PipelineReport(chosen, today, preparedBy, deadlines),
            _services.Interactions,
            _services.Busy,
            _services.Debouncer,
            OnReportClosed);
        Report = panel;
        panel.RequestFocus();
    }

    private bool CanOpenPipelineReport() => Report is null && !_services.Busy.IsLibraryBusy;

    // Every manuscript, by shelf and then by title (Form1.Reports.vb:29-31).
    private List<Manuscript> ReportChoices() =>
        [.. _services.Session.Manuscripts
            .Where(item => item is not null)
            .OrderBy(item => item.Location)
            .ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)];

    // The author the library marks as the person (PreparedByName, Form1.Reports.vb:15-19).
    private string PreparedBy() =>
        (_services.Session.AuthorLibrary?.Authors ?? []).FirstOrDefault(author => author is not null && author.IsMe)?.DisplayName ?? string.Empty;

    // The panel goes with nothing saved: a visit begins or ends.
    private void DismissReport()
    {
        if (Report is { } panel)
        {
            panel.Dismiss();
            Report = null;
        }
    }

    // The library changed while the panel shows: its list follows, and with
    // no manuscript left the panel closes.
    private void ReportFollowsLibrary()
    {
        if (Report is not { } panel || _services.Busy.IsLibraryBusy)
        {
            return;
        }

        IReadOnlyList<Manuscript> choices = ReportChoices();
        if (choices.Count == 0)
        {
            ReportClosing?.Invoke(this, EventArgs.Empty);
            DismissReport();
            return;
        }

        panel.SetChoices(choices);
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
