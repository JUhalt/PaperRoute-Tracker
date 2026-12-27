using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.RouteMap;

namespace PaperRoute.ViewModels.ManuscriptPage.Route;

// The Route section (#429, build 14; the target map's 5c row 37): today's
// Route window (ManuscriptRouteViewForm.vb) as a section of the manuscript
// page. It shows the saved record, as today's window did (#161 question 6,
// its default): the summary line and the hint, the route drawn to scale when
// a submission is recorded (RouteMapModel), and the waypoints in route order
// (ManuscriptRouteProjectionService.Project), each with Open in Manuscript.
// It reads afresh whenever the frame's header does (a load, a discard, a
// save, a library changed elsewhere), so it follows the saved record and
// never the unsaved edits.
//
// Opening a waypoint shows the section it refers to, through the frame
// (ManuscriptEditorViewModel.ShowWaypointAsync), which keeps unsaved edits.
// The section edits nothing, so it has no pending input and no problems, and
// it works the same on a library that saves nothing.
public sealed partial class RouteSection : ObservableObject, IManuscriptSection
{
    public const string SectionKey = ManuscriptSectionKeys.Route;

    private readonly ManuscriptEditorViewModel _frame;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWaypoints))]
    [NotifyPropertyChangedFor(nameof(ShowsEmpty))]
    private IReadOnlyList<WaypointRow> _waypoints = [];

    [ObservableProperty]
    private string _summary = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMap))]
    private RouteMapModel? _map;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsEmpty))]
    private bool _hasRecord;

    public RouteSection(ManuscriptEditorViewModel frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frame = frame;
        frame.PropertyChanged += OnFrameChanged;
    }

    // The section never has pending input.
    event EventHandler? IManuscriptSection.PendingChanged
    {
        add { }
        remove { }
    }

    public string Key => SectionKey;

    public string Title => SectionKey;

    public bool HasWaypoints => Waypoints.Count > 0;

    // Today's empty route (:364-394): no waypoint at all, as for a record
    // with none, or a new manuscript the library does not hold yet (#425),
    // whose Route would otherwise show its header and nothing under it.
    public bool ShowsEmpty => Waypoints.Count == 0;

    // The map card shows only once a submission is recorded (:488-498).
    public bool HasMap => Map is { IsEmpty: false };

    public void Attach(WorkingCopy copy) => Rebuild();

    // The working copy changed: the Route shows the saved record, so nothing does.
    public void Refresh()
    {
    }

    public bool HasPendingInput() => false;

    public void ApplyPending(Manuscript target, PendingUse use)
    {
    }

    public void ClearPending()
    {
    }

    public IReadOnlyList<FieldProblem> Problems() => [];

    // Open in Manuscript, Enter on it, or a double-click on the card: the
    // section the waypoint refers to. False when nothing moved (library work
    // runs, or the record is gone).
    public Task<bool> OpenAsync(WaypointRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return _frame.ShowWaypointAsync(row.Waypoint);
    }

    // The rows, the summary and the map from the saved record, or none.
    private void Rebuild()
    {
        ReportFollowsRecord(); // REPORT (#433, build 18): an open Route Report follows the saved record
        if (_frame.RouteRecord is not { } saved)
        {
            HasRecord = false;
            Summary = string.Empty;
            Map = null;
            Waypoints = [];
            return;
        }

        ManuscriptRoute route = ManuscriptRouteProjectionService.Project(saved);
        List<ManuscriptRouteWaypoint> points = [.. route.Waypoints.Where(point => point is not null)];
        HasRecord = true;
        Summary = RouteTexts.Summary(saved);
        Map = new RouteMapModel(RouteMapService.Build(saved, _frame.RouteToday));
        Waypoints = [.. points.Select((point, index) => new WaypointRow(saved, point, index == 0, index == points.Count - 1, OpenAsync))];
    }

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ManuscriptEditorViewModel.Header))
        {
            Rebuild();
        }
    }
}
