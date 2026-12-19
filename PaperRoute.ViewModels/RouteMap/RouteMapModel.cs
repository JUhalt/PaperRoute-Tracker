using System.Globalization;

namespace PaperRoute.ViewModels.RouteMap;

// One kind's line of the map's key (RouteMapStyle.DayTotals): its kind, for
// its swatch, and its words, "105 days with the journal".
public sealed record RouteLegendItem(RouteSegmentKind Kind, string Text);

// One numbered line of the map's key (RouteMapBar's key): the marker's
// number, "Submitted to Journal A, Jan 5", and the step's note.
public sealed record RouteKeyItem(string Number, string Heading, string Note)
{
    public bool HasNote => !string.IsNullOrWhiteSpace(Note);
}

// One manuscript's route drawn to scale (#82; RouteMapControls.vb's
// RouteMapStyle and RouteMapBar, and ManuscriptRouteViewForm.vb:485-599): the
// words the drawn map and its card show and read, from the core's map
// (RouteMapService.Build) and its numbered steps (RouteMapService.Steps).
// The drawing itself is PaperRoute.Desktop.RouteMap's; the Route section
// shows it now, and the Insights page can show the same control.
public sealed class RouteMapModel
{
    public const string EmptySummary = "No submissions are recorded yet, so there is no route to draw.";

    public const string HatchNote =
        "A hatched stretch is time the record does not assign, such as a revision whose resubmission date was never entered. It is shown as not recorded, never estimated.";

    public RouteMapModel(ManuscriptPipeline.Services.RouteMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        Map = map;
        Steps = RouteMapService.Steps(map);
        Legend = DayTotals(map);
        Title = TitleOf(map);
        Summary = SummaryOf(map);
        AccessibleName = "Route drawn to scale. " + Summary;
        AccessibleDescription = string.Join(". ", Steps.Select(item =>
            item.Number.ToString(CultureInfo.CurrentCulture) + ": " + item.Title + ", " + ShortDate(item.Marker.MarkerDate) +
            (string.IsNullOrWhiteSpace(item.Note) ? string.Empty : ", " + item.Note)));
        LegendName = string.Join(", ", Legend.Select(item => item.Text));
        Key = [.. Steps.Select(item => new RouteKeyItem(
            item.Number.ToString(CultureInfo.CurrentCulture), item.Title + ", " + ShortDate(item.Marker.MarkerDate), item.Note))];
    }

    // The numbered key under the bar, in the steps' order.
    public IReadOnlyList<RouteKeyItem> Key { get; }

    public ManuscriptPipeline.Services.RouteMap Map { get; }

    public IReadOnlyList<RouteStep> Steps { get; }

    public bool IsEmpty => Map.IsEmpty;

    // "142 days from first submission to today, and counting" (ManuscriptRouteViewForm.vb:536-559).
    public string Title { get; }

    // The key's lines, one per kind on the route, in the kinds' order.
    public IReadOnlyList<RouteLegendItem> Legend { get; }

    // The key's name for a screen reader: its lines, joined.
    public string LegendName { get; }

    // "142 days from first submission to today: 98 days with the journal, 44 days with you."
    public string Summary { get; }

    // The drawn map's name and description for a screen reader (RouteMapBar.Map).
    public string AccessibleName { get; }

    public string AccessibleDescription { get; }

    // A stretch is drawn hatched, so the note under the key shows.
    public bool HasNotRecorded => Map.Segments.Any(segment => segment.Kind == RouteSegmentKind.NotRecorded);

    // "Oct 16", the key's and the description's date.
    public static string ShortDate(DateTime value) => value.ToString("MMM d", CultureInfo.CurrentCulture);

    // A stretch's count on the route: "44 days", or "44d" where that does not fit.
    public static string DaysLabel(int days) => days.ToString(CultureInfo.CurrentCulture) + (days == 1 ? " day" : " days");

    public static string ShortDaysLabel(int days) => days.ToString(CultureInfo.CurrentCulture) + "d";

    public static string TitleOf(ManuscriptPipeline.Services.RouteMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return map.TotalDays.ToString(CultureInfo.CurrentCulture) +
            (map.TotalDays == 1 ? " day from first submission to " : " days from first submission to ") +
            (map.Ongoing ? "today, and counting" : IsPublished(map) ? "publication" : "the last decision");
    }

    // RouteMapStyle.Summary.
    public static string SummaryOf(ManuscriptPipeline.Services.RouteMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (map.IsEmpty)
        {
            return EmptySummary;
        }

        string ending = map.Ongoing ? "today" : IsPublished(map) ? "publication" : "the last decision";
        return map.TotalDays.ToString(CultureInfo.CurrentCulture) +
            (map.TotalDays == 1 ? " day from first submission to " : " days from first submission to ") + ending + ": " +
            string.Join(", ", DayTotals(map).Select(item => item.Text)) + ".";
    }

    // RouteMapStyle.DayTotals: "105 days with the journals" when more than
    // one journal held it, else the kind's own words (RouteMapService.KindName).
    public static IReadOnlyList<RouteLegendItem> DayTotals(ManuscriptPipeline.Services.RouteMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var result = new List<RouteLegendItem>();
        foreach (RouteSegmentKind kind in Enum.GetValues<RouteSegmentKind>())
        {
            int days = map.DaysOf(kind);
            if (days > 0)
            {
                result.Add(new RouteLegendItem(kind, days.ToString(CultureInfo.CurrentCulture) + (days == 1 ? " day " : " days ") +
                    (kind == RouteSegmentKind.Journal && map.Journals.Count > 1 ? "with the journals" : RouteMapService.KindName(kind))));
            }
        }

        return result;
    }

    private static bool IsPublished(ManuscriptPipeline.Services.RouteMap map) =>
        map.Markers.Any(marker => marker.Kind == RouteMarkerKind.Published);
}
