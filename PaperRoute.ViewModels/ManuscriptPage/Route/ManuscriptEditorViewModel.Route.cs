using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline;
using PaperRoute.ViewModels.ManuscriptPage.Route;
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

    // == The header's View Route (#435, build 20, SMALLGAPS; the target map's row 37) ==
    // Today's button beside Copy Citation (Form1.ManuscriptPage.vb:802-814)
    // opened the Route window over the page, and closing it, by its Close
    // button, Enter or Esc, came back to the page as it was. Now the button
    // shows the Route section, as the card's View route does, and reads
    // Close Route while the Route shows because of it; Close Route, or Esc,
    // goes back to the section shown before, and the view puts the keyboard
    // back. It only changes the section shown: nothing is read again, saved
    // or asked, so what is unsaved, half typed too, stays as it is.
    public const string ViewRouteText = "View Route";

    public const string CloseRouteText = "Close Route";

    public const string ViewRouteHelp = "Shows where the saved manuscript has been. Esc comes back to where you were.";

    public const string CloseRouteHelp = "Goes back to where you were on this page.";

    // The section shown before View Route, while IsRouteOpenedHere.
    private string _routeOpenedFrom = string.Empty;

    // The Route shows because of the header's button.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RouteButtonText))]
    [NotifyPropertyChangedFor(nameof(RouteButtonHelp))]
    private bool _isRouteOpenedHere;

    // Raised once the button has shown the Route, and once the Route it
    // opened is closed again: the view moves the keyboard.
    public event EventHandler? RouteOpened;

    public event EventHandler? RouteClosed;

    public string RouteButtonText => IsRouteOpenedHere ? CloseRouteText : ViewRouteText;

    public string RouteButtonHelp => IsRouteOpenedHere ? CloseRouteHelp : ViewRouteHelp;

    // As Copy Citation: a saved record shows and no library work runs.
    private bool CanViewRoute() => IsLoaded && Header is not null && !IsLibraryBusy && SectionWithKey(ManuscriptSectionKeys.Route) is not null;

    [RelayCommand(CanExecute = nameof(CanViewRoute))]
    private void ViewRoute()
    {
        if (IsRouteOpenedHere)
        {
            CloseRoute();
            return;
        }

        // The route, not a report left open over it: what the card opens.
        CloseRouteReport();
        string from = SelectedSection?.Key ?? string.Empty;
        ShowSection(ManuscriptSectionKeys.Route);
        if (from.Length > 0 && from != ManuscriptSectionKeys.Route)
        {
            _routeOpenedFrom = from;
            IsRouteOpenedHere = true;
        }

        RouteOpened?.Invoke(this, EventArgs.Empty);
    }

    // Esc on the page: closes the Route the header's button opened. False,
    // with nothing changed, for a Route shown another way, and while a Route
    // Report covers it, which Esc and its own buttons close first.
    public bool CloseRouteOnEsc()
    {
        if (!IsRouteOpenedHere || Sections.OfType<RouteSection>().Any(section => section.HasReport))
        {
            return false;
        }

        CloseRoute();
        return true;
    }

    private void CloseRoute()
    {
        ShowSection(_routeOpenedFrom);
        RouteClosed?.Invoke(this, EventArgs.Empty);
    }

    // Another section shown, by a tab, a waypoint or anything else: there is
    // no Route of the button's to close.
    partial void OnSelectedSectionChanged(IManuscriptSection? value)
    {
        if (value is not RouteSection)
        {
            IsRouteOpenedHere = false;
        }
    }

    private IManuscriptSection? SectionWithKey(string key) =>
        Sections.FirstOrDefault(section => string.Equals(section.Key, key, StringComparison.Ordinal));
}
