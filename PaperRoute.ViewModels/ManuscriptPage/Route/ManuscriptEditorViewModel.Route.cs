using ManuscriptPipeline;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage;

// The frame's part of the Route section (#429, build 14, ROUTE): the record
// the Route shows, the day its map is drawn to, and a waypoint's section.
public sealed partial class ManuscriptEditorViewModel
{
    // The saved record the page shows, which the Route draws (#161 question
    // 6, its default: the saved record, as today's window, which the header's
    // View Route opened with the board's record); null while none shows.
    public Manuscript? RouteRecord => _shownId is Guid id ? _store.Find(id) : null;

    // Today, as the library's session counts it (the map's ongoing stretches
    // run to it, as today's RouteMapService.Build(manuscript, DateTime.Today)).
    public DateTime RouteToday => _session?.Today.Date ?? CoreClock.Now.Date;

    // The section a waypoint refers to (RouteNavigationService, the core's
    // rule today's page follows, EditManuscriptForm.vb:895-951): a version's
    // is Versions, a submission's or a decision's Submissions, any other the
    // Overview, where today's page scrolled to its Manuscript card.
    public static string WaypointSectionKey(ManuscriptRouteWaypoint waypoint)
    {
        ArgumentNullException.ThrowIfNull(waypoint);
        return RouteNavigationService.SectionForWaypoint(waypoint) switch
        {
            ManuscriptDetailsSection.VersionHistory => ManuscriptSectionKeys.Versions,
            ManuscriptDetailsSection.JournalSubmissions => ManuscriptSectionKeys.Submissions,
            _ => ManuscriptSectionKeys.Overview,
        };
    }

    // A waypoint opened from the Route: the page shows the section it refers
    // to, or the Overview while that section is not built, through the one
    // way to move (GoAsync), as a section of the manuscript shown, so the
    // unsaved edits stay and nothing is asked; then the section is asked to
    // show the waypoint's own item (IManuscriptSection.TryShow). False, with
    // nothing changed, while library work runs or when no record shows.
    public async Task<bool> ShowWaypointAsync(ManuscriptRouteWaypoint waypoint)
    {
        ArgumentNullException.ThrowIfNull(waypoint);
        if (_shownId is not Guid id || !IsLoaded)
        {
            return false;
        }

        IManuscriptSection? section = SectionWithKey(WaypointSectionKey(waypoint)) ?? SectionWithKey(ManuscriptSectionKeys.Overview);
        if (section is null || !await GoAsync(PageRequest.ManuscriptAt(id, section.Key)))
        {
            return false;
        }

        // The navigator shows a new section of the page shown; the same
        // section asked again changes nothing there, so it is selected here.
        ShowSection(section.Key);
        section.TryShow(waypoint);
        return true;
    }

    private IManuscriptSection? SectionWithKey(string key) =>
        Sections.FirstOrDefault(section => string.Equals(section.Key, key, StringComparison.Ordinal));
}
