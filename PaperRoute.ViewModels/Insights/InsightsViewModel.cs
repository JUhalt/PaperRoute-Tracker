using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.RouteMap;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Insights;

// The Insights page (#433): today's page of the same name
// (ManuscriptPipeline\Form1.Insights.vb; the User Guide's "Insights and
// Reports"), how a person's work has moved through journals, calculated on
// this computer from their own records each time the page shows, with the
// core's figures unchanged (RouteAnalyticsService.ForLibrary, and
// RouteMapService.Library for the Route Map). Nothing here changes a record,
// so nothing here asks whether the library may be written.
//
// What it keeps: the words, the four figures across the top with the
// records each rests on, the three views in today's order with their counts,
// each table's columns, values, empty line and automatic sort, Enter and a
// double-click (a journal shows the manuscripts sent there on Your Routes;
// a route opens its manuscript), the line that scopes Your Routes and the
// Route Map to a chosen journal with its Show all, the Route Map's summary,
// switch, shares, routes on one scale, shortest first, and its note, and
// each visit beginning on Your Journals with no journal chosen. What
// changes: a route on the Route Map opens on its manuscript's Route
// section, which replaces the Route window (target map 5a); the figures are
// worked out as the page shows, and while library work runs the page waits
// with today's "Calculating from your records..." and fills once it ends.
//
// Your Citations, the fourth view (CITATIONS, target map rows 14 and 48), is
// in InsightsViewModel.Citations.cs. The Pipeline Report... button and its
// panel (REPORT, target map row 47, Part/Report) are in
// Reports\InsightsViewModel.Report.cs.
public sealed partial class InsightsViewModel : ObservableObject, IPage
{
    // The views' places in Views.
    public const int JournalsIndex = 0;
    public const int RoutesIndex = 1;
    public const int MapIndex = 2;
    public const int CitationsIndex = 3; // CITATIONS (#433 build 18)

    private readonly ShellServices _services;

    private bool _listening;
    private bool _fillWhenFree;
    private bool _switching;

    // The journal chosen on Your Journals, by its name as the figures give it.
    private string? _chosenName;

    // The Route Map shows published routes unless asked for all; kept from
    // visit to visit, as today's page keeps it (insightsMapAll, :25).
    private bool _mapAll;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsJournalsView), nameof(IsRoutesView), nameof(IsMapView))]
    [NotifyPropertyChangedFor(nameof(IsCitationsView), nameof(HasFootnote), nameof(IsCitationsCardShown), nameof(IsCitationsStageShown))] // CITATIONS (#433 build 18)
    private int _selectedViewIndex;

    // The figures are in: the tiles and the view show.
    [ObservableProperty]
    private bool _hasFigures;

    // Library work runs, so the page waits to read the records.
    [ObservableProperty]
    private bool _isCalculating;

    [ObservableProperty]
    private string _scopeText = string.Empty;

    [ObservableProperty]
    private bool _hasScope;

    [ObservableProperty]
    private string _mapSummary = string.Empty;

    [ObservableProperty]
    private string _mapFootnote = string.Empty;

    [ObservableProperty]
    private string _mapChartName = InsightsWords.ChartName(0);

    [ObservableProperty]
    private IReadOnlyList<RouteLegendItem> _mapLegend = [];

    [ObservableProperty]
    private IReadOnlyList<InsightsMapRow> _mapRows = [];

    [ObservableProperty]
    private InsightsMapRow? _selectedMapRow;

    [ObservableProperty]
    private int _mapScaleDays;

    [ObservableProperty]
    private int _mapTickDays;

    public InsightsViewModel(ShellServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
        Views = [new("Journals", InsightsWords.JournalsTab), new("Routes", InsightsWords.RoutesTab), new("Map", InsightsWords.MapTab), new("Citations", InsightsWords.CitationsTab)];
        CreateCitations(); // CITATIONS (#433 build 18)
    }

    // Raised as each visit begins, so the view returns to its top.
    public event EventHandler? VisitStarted;

    public string Title => InsightsWords.PageTitle;

    public string Description => InsightsWords.Description;

    public string CalculatingText => InsightsWords.Calculating;

    public string GlanceName => InsightsWords.GlanceName;

    public string ViewsName => InsightsWords.ViewsName;

    public string Footnote => InsightsWords.Footnote;

    public string ShowAllText => InsightsWords.ShowAll;

    public string ManuscriptHeading => InsightsWords.ManuscriptHeading;

    public string DaysHeading => InsightsWords.DaysHeading;

    public string NoRoutesText => InsightsWords.NoRoutesToDraw;

    public string MapName => InsightsWords.MapName;

    public ObservableCollection<InsightsTile> Tiles { get; } = [];

    public IReadOnlyList<InsightsTabViewModel> Views { get; }

    public InsightsTable Journals { get; } = InsightsTables.Journals();

    public InsightsTable Routes { get; } = InsightsTables.Routes();

    public bool IsJournalsView => SelectedViewIndex == JournalsIndex;

    public bool IsRoutesView => SelectedViewIndex == RoutesIndex;

    public bool IsMapView => SelectedViewIndex == MapIndex;

    // The Route Map shows routes not yet published too.
    public bool IsMapAll => _mapAll;

    public string MapToggleText => _mapAll ? InsightsWords.PublishedOnly : InsightsWords.IncludeUnfinished;

    public bool HasMapRoutes => MapRows.Count > 0;

    // Puts a text on the clipboard: the view gives its window's. True when
    // the clipboard took it.
    public Func<string, Task<bool>>? CopyText { get; set; }

    // The figures the page shows now; null before the first are in.
    public LibraryStatistics? Statistics { get; private set; }

    // The journal chosen on Your Journals, as the figures shown have it.
    public JournalHistory? ChosenJournal { get; private set; }

    public void Shown(PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!_listening)
        {
            _services.Session.LibraryChanged += OnLibraryChanged;
            _services.Busy.PropertyChanged += OnBusyChanged;
            _listening = true;
        }

        // Each visit begins as a new page did (OpenInsightsPage, :55-98): on
        // Your Journals, no journal chosen, nothing of the last visit's
        // figures shown until they are worked out anew.
        DismissReport(); // REPORT (#433): no report of the last visit stays open
        _chosenName = null;
        ChosenJournal = null;
        HasFigures = false;
        _switching = true;
        try
        {
            SelectedViewIndex = CitationsVisitIndex(); // CITATIONS (#433 build 18): Your Journals, unless an update waits on Your Citations
        }
        finally
        {
            _switching = false;
        }

        foreach (InsightsTabViewModel tab in Views)
        {
            tab.TabCount = string.Empty;
        }

        VisitStarted?.Invoke(this, EventArgs.Empty);
        Fill();
        CitationsShown(); // CITATIONS (#433 build 18)
    }

    public void Hidden()
    {
        if (_listening)
        {
            _services.Session.LibraryChanged -= OnLibraryChanged;
            _services.Busy.PropertyChanged -= OnBusyChanged;
            _listening = false;
        }

        _fillWhenFree = false;
        DismissReport(); // REPORT (#433)
        CitationsHidden(); // CITATIONS (#433 build 18)
    }

    // Enter or a double-click on Your Journals: the journal's manuscripts on
    // Your Routes (openJournal, :491-495).
    [RelayCommand]
    private void ChooseJournal(InsightsRow? row)
    {
        if (row is not InsightsJournalRow journal)
        {
            return;
        }

        _chosenName = journal.History.JournalName;
        ChosenJournal = journal.History;
        if (SelectedViewIndex == RoutesIndex)
        {
            Fill();
        }
        else
        {
            SelectedViewIndex = RoutesIndex;
        }
    }

    [RelayCommand]
    private void ChooseSelectedJournal() => ChooseJournal(Journals.SelectedRow);

    // Show all: no journal chosen, the view shown again (:205-209).
    [RelayCommand]
    private void ShowAll()
    {
        _chosenName = null;
        ChosenJournal = null;
        Fill();
    }

    // Enter or a double-click on Your Routes opens the manuscript
    // (OpenInsightRoute, :716-719).
    [RelayCommand]
    private async Task OpenManuscriptAsync(InsightsRow? row)
    {
        if (row is InsightsRouteRow route)
        {
            await _services.Navigator.GoAsync(PageRequest.ManuscriptAt(route.ManuscriptId));
        }
    }

    [RelayCommand]
    private Task OpenSelectedManuscriptAsync() => OpenManuscriptAsync(Routes.SelectedRow);

    // A click on a route, or Enter on the one selected, opens its route map:
    // the manuscript page's Route section, which the Route window became.
    [RelayCommand]
    private async Task OpenRouteAsync(InsightsMapRow? row)
    {
        if (row is not null)
        {
            await _services.Navigator.GoAsync(PageRequest.ManuscriptAt(row.ManuscriptId, ManuscriptSectionKeys.Route));
        }
    }

    [RelayCommand]
    private Task OpenSelectedRouteAsync() => OpenRouteAsync(SelectedMapRow);

    // == Ctrl+C on the three tables (#433, build 18, INSIGHTSCOPY) ==
    // Puts a table's selected row on the clipboard, as its grid did by itself
    // (CreatePageGrid) and as the Library's table does: nothing said when it
    // went well, and off with no row selected and while library work runs.
    [RelayCommand(CanExecute = nameof(CanCopyRow))]
    private async Task CopyRowAsync(InsightsTable? table)
    {
        if (table?.SelectedRow is { } row && CopyText is { } copy && !await copy(row.CopyText))
        {
            _services.Interactions.Notice(LibraryViewModel.ClipboardBusyText);
        }
    }

    private bool CanCopyRow(InsightsTable? table) => table is { HasSelectedRow: true } && !_services.Busy.IsLibraryBusy;

    // "Include work not yet published" and "Show published routes only" (:642-646).
    [RelayCommand]
    private void ToggleMap()
    {
        _mapAll = !_mapAll;
        OnPropertyChanged(nameof(IsMapAll));
        OnPropertyChanged(nameof(MapToggleText));
        Fill();
    }

    // Another view chosen fills it, as checking another tab did (:257-260).
    partial void OnSelectedViewIndexChanged(int value)
    {
        if (!_switching)
        {
            Fill();
            CitationsViewChanged(); // CITATIONS (#433 build 18)
        }
    }

    partial void OnMapRowsChanged(IReadOnlyList<InsightsMapRow> value) => OnPropertyChanged(nameof(HasMapRoutes));

    // The figures worked out anew from the records as they are, and the view
    // shown filled (FillInsights and ShowInsights, :278-378). While library
    // work runs nothing is read; the page says it waits, and fills once the
    // work has ended.
    private void Fill()
    {
        if (_services.Busy.IsLibraryBusy)
        {
            _fillWhenFree = true;
            IsCalculating = true;
            return;
        }

        _fillWhenFree = false;
        IsCalculating = false;

        IReadOnlyList<Manuscript> manuscripts = _services.Session.Manuscripts;
        LibraryStatistics statistics = RouteAnalyticsService.ForLibrary(manuscripts, _services.Session.Today, _services.Session.AuthorLibrary?.Journals ?? []);
        Statistics = statistics;

        // A chosen journal may no longer exist after an edit (:338-342).
        ChosenJournal = _chosenName is null ? null : statistics.Journals.FirstOrDefault(item => item.JournalName == _chosenName);
        if (ChosenJournal is null)
        {
            _chosenName = null;
        }

        FillTiles(manuscripts, statistics);
        Views[JournalsIndex].TabCount = InsightsWords.Count(statistics.Journals.Count);
        Views[RoutesIndex].TabCount = InsightsWords.Count(statistics.Manuscripts.Count(item => item.Submissions.Count > 0));

        HasScope = ChosenJournal is not null && !IsJournalsView && !IsCitationsView; // not on Your Citations (:357)
        ScopeText = HasScope ? InsightsWords.ScopeStart + ChosenJournal!.JournalName + "  ·  " : string.Empty;

        switch (SelectedViewIndex)
        {
            case RoutesIndex:
                FillRoutes(statistics);
                break;
            case MapIndex:
                FillMap(manuscripts);
                break;
            case CitationsIndex: // CITATIONS (#433 build 18)
                FillCitations(manuscripts);
                break;
            default:
                Journals.Fill(statistics.Journals.Select(history => new InsightsJournalRow(history)));
                break;
        }

        HasFigures = true;
    }

    // FillInsightTiles (:381-402).
    private void FillTiles(IReadOnlyList<Manuscript> manuscripts, LibraryStatistics statistics)
    {
        int published = manuscripts.Count(item => item is not null && item.Location == ManuscriptLocation.Published);
        int submissions = statistics.Submissions.Count();
        Tiles.Clear();
        Tiles.Add(new InsightsTile(
            InsightsWords.Count(manuscripts.Count),
            (manuscripts.Count == 1 ? "manuscript" : "manuscripts") + "  ·  " + InsightsWords.Count(published) + " published",
            IsMedian: false,
            "Manuscripts"));
        Tiles.Add(new InsightsTile(
            InsightsWords.Count(submissions),
            (submissions == 1 ? "submission" : "submissions") + "  ·  " + InsightsWords.Count(statistics.CountOutcome(SubmissionOutcome.Accepted)) + " accepted",
            IsMedian: false,
            "Submissions"));
        Tiles.Add(new InsightsTile(
            InsightsWords.DaysText(statistics.MedianDaysToFirstDecision),
            InsightsWords.FirstDecisionCaption + InsightsWords.SampleText(statistics.MedianDaysToFirstDecision),
            IsMedian: true,
            "FirstDecision"));
        Tiles.Add(new InsightsTile(
            InsightsWords.DaysText(statistics.MedianDaysToAcceptance),
            InsightsWords.AcceptanceCaption + InsightsWords.SampleText(statistics.MedianDaysToAcceptance),
            IsMedian: true,
            "Acceptance"));
    }

    // CreateRoutesGrid (:529-545): every manuscript with a submission, or
    // those sent to the chosen journal.
    private void FillRoutes(LibraryStatistics statistics)
    {
        HashSet<Manuscript>? included = ChosenJournal is null ? null : [.. ChosenJournal.Submissions.Select(item => item.Manuscript)];
        Routes.Fill(statistics.Manuscripts
            .Where(route => route.Submissions.Count > 0 && (included is null || included.Contains(route.Manuscript)))
            .Select(route => new InsightsRouteRow(route)));
    }

    // CreateRouteMapView (:566-708), and RouteMapChart's scale (ScaleDays
    // and StepFor, RouteMapControls.vb).
    private void FillMap(IReadOnlyList<Manuscript> manuscripts)
    {
        IEnumerable<Manuscript> scoped = ChosenJournal is null ? manuscripts : ChosenJournal.Submissions.Select(item => item.Manuscript).Distinct();
        RouteMapLibrary library = RouteMapService.Library(scoped, _services.Session.Today, _mapAll);

        int count = library.Routes.Count;
        MapSummary = InsightsWords.MapSummary(count, library.Routes.Count(item => !item.IsPublished), library.MedianDaysToPublication, _mapAll);
        MapLegend = [.. new[] { RouteSegmentKind.Journal, RouteSegmentKind.Author, RouteSegmentKind.Production, RouteSegmentKind.NotRecorded }
            .Select(kind => (Kind: kind, Share: library.Share(kind)))
            .Where(item => item.Share > 0)
            .Select(item => new RouteLegendItem(item.Kind, InsightsWords.ShareText(item.Kind, item.Share)))];
        MapFootnote = InsightsWords.MapFootnote(library.TotalDays, _mapAll);

        int longest = count == 0 ? 0 : library.Routes.Max(item => item.Map.TotalDays);
        int step = StepFor(longest);
        MapScaleDays = Math.Max(step, (int)Math.Ceiling(longest / (double)step) * step);
        MapTickDays = StepFor(MapScaleDays - 1);
        MapChartName = InsightsWords.ChartName(count);
        MapRows = [.. library.Routes.Select(entry => new InsightsMapRow(entry, MapScaleDays, MapTickDays))];
        SelectedMapRow = MapRows.Count > 0 ? MapRows[0] : null;
    }

    // Days between the map's lines: 60, or 120, 180 or 360 for a longer route.
    public static int StepFor(int days) => days > 1440 ? 360 : days > 720 ? 180 : days > 360 ? 120 : 60;

    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        Fill();
        ReportFollowsLibrary(); // REPORT (#433)
        CitationsFollowLibrary(); // CITATIONS (#433 build 18)
    }

    private void OnBusyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LibraryBusy.IsLibraryBusy))
        {
            OpenPipelineReportCommand.NotifyCanExecuteChanged(); // REPORT (#433): off while library work runs
            CitationsFollowBusy(); // CITATIONS (#433 build 18): Update is off while library work runs
            ReportFollowsLibrary(); // and once it has ended an open report's list follows what changed meanwhile
        }

        if (e.PropertyName == nameof(LibraryBusy.IsLibraryBusy) && !_services.Busy.IsLibraryBusy && _fillWhenFree)
        {
            Fill();
        }
    }
}
