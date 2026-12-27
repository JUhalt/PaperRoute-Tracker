using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Route;

// One waypoint of the Route section (ManuscriptRouteViewForm.vb:421-472,
// 717-990): its date, its marker on the line (drawn above unless it is the
// first, below unless it is the last), and its card: the kind's word, the
// badges, Open in Manuscript, the title, the details, the resulting state and
// the related versions. The current waypoint's card is drawn as today's, in
// the accent. Open, and a double-click on the card, show the section the
// waypoint refers to (RouteSection.OpenAsync).
public sealed class WaypointRow
{
    public WaypointRow(Manuscript manuscript, ManuscriptRouteWaypoint waypoint, bool first, bool last, Func<WaypointRow, Task<bool>> open)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        ArgumentNullException.ThrowIfNull(waypoint);
        ArgumentNullException.ThrowIfNull(open);
        Waypoint = waypoint;
        KindText = RouteTexts.KindText(waypoint.Kind);
        DateText = RouteTexts.DateText(waypoint.EventDate);
        Title = RouteTexts.Title(manuscript, waypoint);
        Detail = RouteTexts.Detail(manuscript, waypoint);
        ResultingState = WorkflowPresentationService.ResultingStateText(manuscript, waypoint) ?? string.Empty;
        VersionsText = RouteTexts.RelatedVersions(manuscript, waypoint);
        Badges = RouteTexts.Badges(waypoint);
        InkKey = RouteTexts.InkKey(waypoint);
        LineAbove = !first;
        LineBelow = !last;

        // Today's link name (:798-812): it says which waypoint it opens.
        OpenName = "Open in Manuscript: " + Title + ", " + DateText;
        OpenCommand = new AsyncRelayCommand(() => open(this));
    }

    // The waypoint as the core projected it, for the section it refers to.
    public ManuscriptRouteWaypoint Waypoint { get; }

    public ManuscriptRouteWaypointKind Kind => Waypoint.Kind;

    public string KindText { get; }

    public string DateText { get; }

    public string Title { get; }

    public string Detail { get; }

    public bool HasDetail => !string.IsNullOrWhiteSpace(Detail);

    public string ResultingState { get; }

    public bool HasResultingState => !string.IsNullOrWhiteSpace(ResultingState);

    public string VersionsText { get; }

    public bool HasVersions => !string.IsNullOrWhiteSpace(VersionsText);

    public IReadOnlyList<WaypointBadge> Badges { get; }

    public bool IsCurrent => Waypoint.IsCurrent;

    // The brush token of the marker and of the kind's word.
    public string InkKey { get; }

    public bool LineAbove { get; }

    public bool LineBelow { get; }

    public string OpenName { get; }

    public IAsyncRelayCommand OpenCommand { get; }
}
