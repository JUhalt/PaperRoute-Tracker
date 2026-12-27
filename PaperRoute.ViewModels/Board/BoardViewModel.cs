using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Board;

// The Board (d1 3.2, 3.3): search, the stage and sort boxes, the Needs
// Attention chips, the three shelves and their cards. Render() ports Form1's
// RenderManuscripts (Form1.vb:2666-2931): it always works everything out
// again from the session's library, as today, and the 28 places that render
// today become LibraryChanged and the filter changes here.
//
// The cards' commands (step 9) are here, as d1 3.3 lists them: opening a card
// opens its manuscript and View route opens it at its Route section (shell
// design B10), and the tag strip puts a card's first tag in the search. View
// in Deadlines and the welcome's page links open their pages (shell
// design B6b); its Read the Quick Start opens the Help panel (#435).
// A shelf is realized (its cards made by the view) when it is first
// shown (d1 4.4).
// It is a page (shell design 2.3): titled, kept, and never refusing a leave.
public sealed partial class BoardViewModel : ObservableObject, IPage
{
    // Form1.vb boardSearchDebounceTimer (:79-81).
    public static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(200);

    private readonly ILibrarySession _session;
    private readonly IDebouncer _searchDebouncer;
    private readonly IUiDispatcher _dispatcher;

    // The #338 rule (Form1.vb:60-69): a stage or sort chosen in an open list
    // waits for the list to close. _filterChangePending marks a choice made
    // meanwhile; _flushPosted says a flush is posted and not yet run;
    // _filterShown is the (stage, sort) pair the last render showed, so a
    // list closed on the choice it opened with renders nothing.
    private bool _filterChangePending;
    private bool _flushPosted;
    private (int Stage, int Sort) _filterShown = (-1, -1);

    // The attention snapshots of this render, one per record, keyed by
    // reference so two records that share an Id keep their own (d1 3.2
    // item 1; today's cache is keyed by Id, Form1.vb:87-90, 2400-2428).
    private readonly Dictionary<Manuscript, ManuscriptAttentionSnapshot> _snapshots = new(ReferenceEqualityComparer.Instance);

    // Form1.vb manuscriptCards (:100-107): kept cards by (Id, occurrence).
    private readonly Dictionary<(Guid Id, int Occurrence), CardViewModel> _cards = [];

    // While set, a change of the search, a box or the chip filter does not
    // render (Form1.vb suppressBoardFilterEvents, :58).
    private bool _suppressFilterEvents;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<StageOptionViewModel> _stageOptions = [];

    [ObservableProperty]
    private int _selectedStageIndex;

    [ObservableProperty]
    private int _selectedSortIndex;

    // Whether each box's list is dropped (Form1.vb BoardFilterListOpen,
    // :1948-1954, ComboBox.DroppedDown). The view binds them to the boxes.
    [ObservableProperty]
    private bool _isStageListOpen;

    [ObservableProperty]
    private bool _isSortListOpen;

    // Form1.vb activeAttentionFilter (:14).
    [ObservableProperty]
    private AttentionFilter _activeFilter = AttentionFilter.None;

    [ObservableProperty]
    private bool _nothingNeedsAttention;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedShelf))]
    private int _selectedShelfIndex;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearCommand))]
    private bool _hasActiveFilters;

    // Shows the welcome in place of the Board (Form1.Welcome.vb:21-34).
    [ObservableProperty]
    private bool _isLibraryEmpty;

    // The rail's figures, refreshed with the Board (Form1.Shell.vb
    // UpdateRailCounts, :419-435).
    [ObservableProperty]
    private int _manuscriptCount;

    [ObservableProperty]
    private int _deadlinesDueCount;

    // What the last chip press, search or stage filter did, for a screen
    // reader, which said nothing of it (#442): "Filter applied: 1 revision due
    // soon. Pipeline 1 of 5, Published 0 of 1, File Drawer 0 of 1." The view
    // tells it once, as it changes. Empty after a render for any other reason,
    // so the next press is a change again, whatever it says.
    [ObservableProperty]
    private string _filterAnnouncement = string.Empty;

    // A chip was pressed and no render has shown it yet: a render held while
    // the library works is the one after (Render).
    private bool _chipPressed;

    // The search and the stage the last render showed.
    private (string Query, PaperStage? Stage)? _searchShown;

    // Renders so far; tests read it.
    [ObservableProperty]
    private int _renderCount;

    public BoardViewModel(ILibrarySession session, IDebouncer searchDebouncer, IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(searchDebouncer);
        ArgumentNullException.ThrowIfNull(dispatcher);
        _session = session;
        _searchDebouncer = searchDebouncer;
        _dispatcher = dispatcher;

        StageOptions = BuildStageOptions([]);

        Chips =
        [
            new ChipViewModel(AttentionFilter.OverdueRevision, ChipTone.Danger),
            new ChipViewModel(AttentionFilter.RevisionDueSoon, ChipTone.Warning),
            new ChipViewModel(AttentionFilter.LongReview, ChipTone.Warning),
            new ChipViewModel(AttentionFilter.MissingTargetJournal, ChipTone.Neutral),
            new ChipViewModel(AttentionFilter.RecentRejection, ChipTone.Danger),
        ];

        Shelves =
        [
            new ShelfViewModel(ManuscriptLocation.Pipeline),
            new ShelfViewModel(ManuscriptLocation.Published),
            new ShelfViewModel(ManuscriptLocation.FileDrawer),
        ];

        // The shelf shown at start; the others are made when first shown.
        SelectedShelf.IsShown = true;
        SelectedShelf.IsRealized = true;

        _session.LibraryChanged += OnLibraryChanged;

        // Library work began or ended: the Board's commands that write are
        // told (WriteStateChanged), each build's in its own part.
        _session.StateChanged += (_, _) => WriteStateChanged();
    }

    // The manuscript page's section View route opens (shell design B10).
    public const string RouteSection = "Route";

    // Raised when a card is opened (its body, its title, Enter or bare Space
    // on the title); today the manuscript page opens (Form1.vb:3352-3372).
    public event EventHandler<CardViewModel>? OpenRequested;

    // Ctrl+F (Form1.vb:2553-2560; shell design 3.3): once the shell shows the
    // Board, it asks for the search box to take the keyboard with its text
    // selected, which the Board's view does.
    public event EventHandler? SearchFocusRequested;

    public void RequestSearchFocus() => SearchFocusRequested?.Invoke(this, EventArgs.Empty);

    // The names of the shortcuts the Board's texts give (macOS design MC4a):
    // the shell's, which sets them before the window shows; the PC's names
    // until then.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SearchName), nameof(ViewDeadlinesToolTip), nameof(ViewDeadlinesHelp))]
    private ShortcutNames _shortcutNames = ShortcutNames.Pc;

    // The search box's tooltip and name, "Search the board (Ctrl+F)" as today.
    public string SearchName => "Search the board (" + ShortcutNames.Search + ")";

    // View in Deadlines' tooltip and description, naming Deadlines' digit
    // as today: "Open Deadlines (Ctrl+4)", "Opens the Deadlines page (Ctrl+4)."
    public string ViewDeadlinesToolTip => "Open Deadlines (" + ShortcutNames.Page(DeadlinesDigit) + ")";

    public string ViewDeadlinesHelp => "Opens the Deadlines page (" + ShortcutNames.Page(DeadlinesDigit) + ").";

    // Deadlines' digit in the page catalog (PageCatalog.Standard).
    private const int DeadlinesDigit = 4;

    // The end of the notice a control the trial leaves out gives: now only
    // the example link with no relauncher (OpenExample), which the app always gives.
    public const string NotInTrialSuffix = " is not part of the trial.";

    // The seven sort texts (Form1.vb:546-552).
    public IReadOnlyList<string> SortOptions => BoardRules.SortTexts;

    // Where the Board's notices go: the shell's notice strip. Null until the
    // shell is made, and then a notice is dropped.
    public IInteractions? Interactions { get; set; }

    // The one way to switch pages (shell design 2.2), which a card, View
    // route, View in Deadlines and the welcome's page links take. Null until
    // the shell is made, and then they move nothing (a card still raises
    // OpenRequested).
    public INavigator? Navigator { get; set; }

    // The page host's name while the Board is shown.
    string IPage.Title => "Board";

    // The welcome's "Explore an example library" line is left out of the
    // example window (Form1.Welcome.vb:215); the trial opens only the example.
    public bool ShowsExampleLink => _session.Kind != LibraryKind.Example;

    // Overdue, due soon, long wait, no journal, recent rejection.
    public IReadOnlyList<ChipViewModel> Chips { get; }

    // Pipeline, Published, File Drawer.
    public IReadOnlyList<ShelfViewModel> Shelves { get; }

    // Pipeline at start; not saved between sessions, as today.
    public ShelfViewModel SelectedShelf => Shelves[Math.Clamp(SelectedShelfIndex, 0, Shelves.Count - 1)];

    // The changes the last render made to each shelf's cards (Pipeline,
    // Published, File Drawer): a count, or -1 for one Reset.
    public IReadOnlyList<int> LastSyncChanges { get; private set; } = [0, 0, 0];

    // The SyncInto threshold (d1 3.2 item 8), tuned by measurement.
    public int ResetThreshold { get; set; } = SyncedCollection<CardViewModel>.DefaultResetThreshold;

    // The stage chosen, or null for All stages (also for no choice at all,
    // as a box with no selected item filters nothing, Form1.vb:2153-2155).
    private PaperStage? SelectedStage =>
        SelectedStageIndex >= 0 && SelectedStageIndex < StageOptions.Count
            ? StageOptions[SelectedStageIndex].Stage
            : null;

    // Form1.vb RenderManuscripts (:2666-2931).
    public void Render()
    {
        _searchDebouncer.Stop();

        // No reader touches the library while a save runs (shell design 2.6
        // rule 4): the save normalises each manuscript in place on its worker,
        // and today's guard stops the search's wait for the same reason
        // (Form1.LibraryWork.vb:82-84). The render is held, whatever asked for
        // it; the session raises LibraryChanged once the save has ended, and
        // the Board renders then, with the search and filters as they stand.
        if (_session.IsWorking)
        {
            return;
        }

        IReadOnlyList<Manuscript> library = _session.Manuscripts;
        List<Manuscript> all = library.Where(manuscript => manuscript is not null).ToList();
        AppSettings settings = _session.Settings ?? new AppSettings();
        DateTime today = _session.Today;

        // 1. One attention snapshot per record (Form1.vb:2670-2673, 2400-2428).
        _snapshots.Clear();
        foreach (Manuscript manuscript in all)
        {
            _snapshots[manuscript] = ManuscriptAttentionService.Evaluate(
                manuscript,
                today,
                settings.RevisionWarningDays,
                settings.LongReviewThresholdDays,
                settings.RecentRejectionThresholdDays);
        }

        // 2. The stage box and the chips (:2675-2676).
        RefreshStageOptions(all);
        RefreshChips(all, settings);

        // The pair this render shows, after the stage box's refill (:2678).
        _filterShown = (SelectedStageIndex, SelectedSortIndex);

        DropStaleCards(all);

        // 3. Totals per shelf (:2692-2711).
        var totals = new Dictionary<ManuscriptLocation, int>
        {
            [ManuscriptLocation.Pipeline] = 0,
            [ManuscriptLocation.Published] = 0,
            [ManuscriptLocation.FileDrawer] = 0,
        };
        foreach (Manuscript manuscript in all)
        {
            if (totals.ContainsKey(manuscript.Location))
            {
                totals[manuscript.Location]++;
            }
        }

        // 4. Filter and sort (GetVisibleManuscripts, :2215-2290).
        string query = (SearchText ?? string.Empty).Trim();
        PaperStage? stage = SelectedStage;
        AttentionFilter chip = ActiveFilter;
        List<Manuscript> visible = all
            .Where(manuscript => BoardRules.Matches(manuscript, query, stage, chip, SnapshotOf(manuscript), _session.SearchIndex))
            .ToList();
        BoardRules.Sort(visible, SelectedSortIndex, SnapshotOf);

        // 5. A card for each shown record, kept or new (:2730-2769). The
        // occurrence counts the shown records with that Id before it, in
        // Board order, as CardSlot is called there.
        var perShelf = Shelves.ToDictionary(shelf => shelf.Location, _ => new List<CardViewModel>());
        var seen = new Dictionary<Guid, int>();
        foreach (Manuscript manuscript in visible)
        {
            (Guid Id, int Occurrence) slot = CardSlot(manuscript, seen);
            if (!perShelf.TryGetValue(manuscript.Location, out List<CardViewModel>? cards))
            {
                continue;
            }

            cards.Add(CardFor(manuscript, slot, today, settings));
        }

        // 6. Tabs, empty messages and the cards in order (:2780-2886).
        bool filtersActive = ComputeHasActiveFilters();
        LastSyncChanges = Shelves
            .Select(shelf => shelf.Show(perShelf[shelf.Location], totals[shelf.Location], filtersActive, ResetThreshold))
            .ToList();

        // 7. Clear, the rail and the welcome (:2888-2925).
        HasActiveFilters = filtersActive;
        IsLibraryEmpty = library.Count == 0;
        ManuscriptCount = library.Count;
        DeadlinesDueCount = DeadlineService.CountDueNow(all, today);
        RenderCount++;
        FilingRendered();
        bool searched = _searchShown is { } last && last != (query, stage);
        _searchShown = (query, stage);
        FilterAnnouncement = _chipPressed ? DescribeChipPress() : searched ? DescribeSearch() : string.Empty;
        _chipPressed = false;
    }

    // The chip pressed, or that its filter is off, and each shelf's count as
    // its tab now shows it.
    private string DescribeChipPress()
    {
        ChipViewModel? active = Chips.FirstOrDefault(chip => chip.Filter == ActiveFilter);
        return (active is null ? "Filter cleared. " : "Filter applied: " + active.Text + ". ") + DescribeCounts();
    }

    // What a search or a stage left: the line the shelf shows when that is
    // nothing, and each shelf's count.
    private string DescribeSearch() =>
        (_searchShown is { Query.Length: 0, Stage: null } && ActiveFilter == AttentionFilter.None ? "Filter cleared. "
            : SelectedShelf.EmptyMessage is { } none ? none + " " : string.Empty) + DescribeCounts();

    private string DescribeCounts() =>
        string.Join(", ", Shelves.Select(shelf => shelf.TabName + " " + shelf.TabCount)) + ".";

    // The attention snapshot this render made for a record.
    internal ManuscriptAttentionSnapshot SnapshotOf(Manuscript manuscript) =>
        _snapshots.TryGetValue(manuscript, out ManuscriptAttentionSnapshot? snapshot)
            ? snapshot
            : new ManuscriptAttentionSnapshot();

    // Form1.vb ToggleAttentionFilter (:809-828), behind the chip's click
    // handler (FilterOverdueRevisions and the four like it, :696-773), which
    // first asks AttentionLabelHasItems (:776-806): a chip whose count is 0
    // ignores the press. That holds for the active chip too, as the code
    // reads (the chip's Tag holds its count, so the check is count > 0).
    [RelayCommand]
    private void ToggleChip(ChipViewModel? chip)
    {
        if (chip is null || chip.Count <= 0)
        {
            return;
        }

        ActiveFilter = ActiveFilter == chip.Filter ? AttentionFilter.None : chip.Filter;
        _chipPressed = true;
        Render();
    }

    // Form1.vb ClearBoardFilters (:2011-2041): the search emptied, stage 0,
    // sort 0, no chip, with the change rules held off, then one render.
    [RelayCommand(CanExecute = nameof(HasActiveFilters))]
    private void Clear()
    {
        _searchDebouncer.Stop();
        _suppressFilterEvents = true;
        try
        {
            SearchText = string.Empty;
            SelectedStageIndex = 0;
            SelectedSortIndex = 0;
            ActiveFilter = AttentionFilter.None;
        }
        finally
        {
            _suppressFilterEvents = false;
        }

        Render();
    }

    // View in Deadlines opens Deadlines (Form1.vb:507; shell design B6b).
    [RelayCommand]
    private Task ViewDeadlinesAsync() => OpenPageAsync(PageKey.Deadlines);

    // The welcome's links to a page (Form1.Welcome.vb:104-107, 241-243):
    // Import Existing Work opens Import & Export, ORCID works the Library.
    // The BibTeX or RIS and Spreadsheet chips start today's imports
    // (:126-127) on Import & Export (ImportBibliography, ImportSpreadsheet).
    [RelayCommand]
    private async Task OpenPageAsync(PageKey? page)
    {
        if (page is { } key && Navigator is { } navigator)
        {
            await navigator.GoAsync(new PageRequest(key));
        }
    }

    // == The welcome's ORCID works (#430, build 15, LIBORCID) ==
    // Today's OpenOrcidWorks (Form1.Welcome.vb:241-250): the Library on its
    // Authors & Affiliations view, with the line that says what to do there.
    [RelayCommand]
    private async Task OpenOrcidWorksAsync()
    {
        if (Navigator is { } navigator)
        {
            await navigator.GoAsync(Library.LibraryViewModel.OrcidWorksRequest);
        }
    }

    // A card opened: OpenRequested, then its manuscript's page (today's
    // OpenManuscript, Form1.ManuscriptPage.vb:96-127; shell design B10),
    // through the navigator as every page is.
    [RelayCommand]
    private async Task OpenCardAsync(CardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        OpenRequested?.Invoke(this, card);
        if (Navigator is { } navigator)
        {
            await navigator.GoAsync(new PageRequest(PageKey.Manuscript, card.Id));
        }
    }

    // "View route →": the card's manuscript at its Route section (shell
    // design B10). Not an open: OpenRequested is not raised.
    [RelayCommand]
    private async Task ViewRouteAsync(CardViewModel? card)
    {
        if (card is not null && Navigator is { } navigator)
        {
            await navigator.GoAsync(new PageRequest(PageKey.Manuscript, card.Id, RouteSection));
        }
    }

    // The tag strip (Form1.vb:3285-3289): the card's first tag goes in the
    // search box, whichever chip was clicked; the search's wait then renders,
    // as a typed search does. A card with no tags has no strip.
    [RelayCommand]
    private void ApplyFirstTag(CardViewModel? card)
    {
        if (card?.FirstTag is { } tag)
        {
            SearchText = tag;
        }
    }

    // The shelf shown is made when first shown (d1 4.4), as today's shelves
    // are built when first shown (Form1.BoardFill.vb:195).
    // A shelf shown again first brings its rows to its cards (ShelfViewModel.IsShown).
    partial void OnSelectedShelfIndexChanged(int value)
    {
        ShelfViewModel shown = SelectedShelf;
        foreach (ShelfViewModel shelf in Shelves)
        {
            shelf.IsShown = ReferenceEquals(shelf, shown);
        }

        shown.IsRealized = true;
    }

    // The welcome's Read the Quick Start (Form1.Welcome.vb:183-193, 224-228)
    // opens Help at the Quick Start.
    [RelayCommand]
    private void ReadQuickStart() => Interactions?.ShowHelp(Help.HelpPlaces.QuickStart);

    // The example link's notice when no relauncher is given (d1 1.2):
    // "<subject> is not part of the trial."
    private void NotInTrial(string? subject)
    {
        if (!string.IsNullOrWhiteSpace(subject))
        {
            Interactions?.Notice(subject + NotInTrialSuffix);
        }
    }

    // How the welcome's "Explore an example library" starts the example as a
    // second copy (start-up design 2.3, "Relaunch"; build 6, L1). Set, as
    // Interactions and Navigator are, by the one who makes the window: the
    // app sets the real relauncher (App.OnFrameworkInitializationCompleted),
    // tests a fake. Null leaves the link as the trial had it, a notice.
    public Platform.IRelauncher? Relauncher { get; set; }

    // The welcome's example link (Form1.Example.vb:15-30): the example opens
    // beside this window, with this library's Online services choices, and
    // the notice says so, or why it could not.
    [RelayCommand]
    private void OpenExample()
    {
        if (Relauncher is not { } relauncher)
        {
            NotInTrial(ExampleLinkSubject);
            return;
        }

        Interactions?.Notice(Platform.ExampleLaunch.Open(relauncher, _session.Settings?.OnlineServices));
    }

    // The example link's subject in the trial's notice, as the view named it.
    public const string ExampleLinkSubject = "Opening the example library";

    // Each build of this wave puts its members under its own line; a write
    // follows the read-only rule (LibraryWrites.MayWriteNow, WhyNotNow).

    // The session's state changed (library work began or ended, or a save
    // failed): each build's part tells its commands that write. A part with
    // no such method is left out.
    private void WriteStateChanged()
    {
        CardActionsWriteStateChanged();
        AddManuscriptWriteStateChanged();
        FilingWriteStateChanged();
    }

    // == Card actions: the More menu, Open, View Route, Delete Manuscript... (#423, build 8, CARDMENU) ==
    partial void CardActionsWriteStateChanged();

    // == Add Manuscript, on the Board and on the welcome (#425, build 10, NEWMS) ==
    partial void AddManuscriptWriteStateChanged();

    // == Move to File Drawer and Restore to Pipeline (#423, build 8, FILING) ==
    partial void FilingWriteStateChanged();

    // After each render: the open filing panel follows its card's slot, or closes.
    partial void FilingRendered();

    // Form1.vb BoardSearchTextChanged (:1890-1902): each change restarts the
    // wait; the render runs when it ends (BoardSearchDebounceElapsed).
    partial void OnSearchTextChanged(string value)
    {
        if (_suppressFilterEvents)
        {
            return;
        }

        _searchDebouncer.Restart(SearchDelay, SearchDelayElapsed);
    }

    partial void OnSelectedStageIndexChanged(int value) => FilterChanged(IsStageListOpen);

    partial void OnSelectedSortIndexChanged(int value) => FilterChanged(IsSortListOpen);

    partial void OnIsStageListOpenChanged(bool value)
    {
        if (!value)
        {
            FilterListClosed();
        }
    }

    partial void OnIsSortListOpenChanged(bool value)
    {
        if (!value)
        {
            FilterListClosed();
        }
    }

    // Form1.vb BoardSearchDebounceElapsed (:1905-1918).
    private void SearchDelayElapsed()
    {
        _searchDebouncer.Stop();
        if (_suppressFilterEvents)
        {
            return;
        }

        Render();
    }

    // Form1.vb BoardFilterChanged (:1921-1943). A step through the box's open
    // list, or a choice that comes after a close whose flush has not run yet,
    // only marks a change as pending (#338). A step on a closed box, by an
    // arrow key or the mouse wheel, drops the pending search and renders at
    // once.
    private void FilterChanged(bool listOpen)
    {
        if (_suppressFilterEvents)
        {
            return;
        }

        if (_flushPosted || listOpen)
        {
            _filterChangePending = true;
            return;
        }

        _searchDebouncer.Stop();
        Render();
    }

    // Form1.vb BoardFilterListClosed (:1957-1969): one flush is posted, as
    // the order of "choice changed" and "list closed" is not fixed (on
    // Windows today; whether Avalonia's ComboBox changes its choice while its
    // list is open was not checked, and this holds either way).
    private void FilterListClosed()
    {
        if (_flushPosted)
        {
            return;
        }

        _flushPosted = true;
        _dispatcher.Post(FlushFilterChange);
    }

    // Form1.vb FlushBoardFilterChange (:1975-1992): the choice made in the
    // list just closed, rendered once, and only if it is not what the Board
    // already shows (Esc or a click away may hand back the opening choice).
    private void FlushFilterChange()
    {
        _flushPosted = false;
        if (!_filterChangePending)
        {
            return;
        }

        _filterChangePending = false;
        if (_filterShown == (SelectedStageIndex, SelectedSortIndex))
        {
            return;
        }

        _searchDebouncer.Stop();
        Render();
    }

    private void OnLibraryChanged(object? sender, EventArgs e) => Render();

    // Form1.vb HasActiveBoardFilters (:2044-2080).
    private bool ComputeHasActiveFilters() =>
        !string.IsNullOrWhiteSpace(SearchText)
        || SelectedStage.HasValue
        || SelectedSortIndex > 0
        || ActiveFilter != AttentionFilter.None;

    // Form1.vb RefreshStageFilterItems (:1729-1853): "All stages (N)" and the
    // eight stages with their counts over every shelf. The options are
    // replaced only when one differs, and the stage chosen stays chosen.
    private void RefreshStageOptions(IReadOnlyList<Manuscript> all)
    {
        IReadOnlyList<StageOptionViewModel> options = BuildStageOptions(all);
        IReadOnlyList<StageOptionViewModel> shown = StageOptions;
        if (shown.Count == options.Count && options.Select((option, index) => option.SameAs(shown[index])).All(same => same))
        {
            return;
        }

        PaperStage? chosen = SelectedStage;
        bool suppressed = _suppressFilterEvents;
        _suppressFilterEvents = true;
        try
        {
            StageOptions = options;
            int index = 0;
            if (chosen.HasValue)
            {
                for (int candidate = 0; candidate < options.Count; candidate++)
                {
                    if (options[candidate].Stage == chosen)
                    {
                        index = candidate;
                        break;
                    }
                }
            }

            SelectedStageIndex = index;
        }
        finally
        {
            _suppressFilterEvents = suppressed;
        }
    }

    private static IReadOnlyList<StageOptionViewModel> BuildStageOptions(IReadOnlyList<Manuscript> all)
    {
        Dictionary<PaperStage, int> counts = ManuscriptStageSummaryService.CountByStage(all);
        var options = new List<StageOptionViewModel> { new(null, BoardRules.AllStagesName, all.Count) };
        foreach (PaperStage stage in BoardRules.BoxStages)
        {
            options.Add(new StageOptionViewModel(stage, BoardRules.FormatStage(stage), counts.GetValueOrDefault(stage)));
        }

        return options;
    }

    // Form1.vb RefreshAttentionDashboard (:851-988): counts over every
    // manuscript on every shelf; the snapshot decides which shelves count.
    private void RefreshChips(IReadOnlyList<Manuscript> all, AppSettings settings)
    {
        int sum = 0;
        foreach (ChipViewModel chip in Chips)
        {
            int count = all.Count(manuscript => BoardRules.HasFlag(SnapshotOf(manuscript), chip.Filter));
            sum += count;
            chip.Update(count, BoardRules.ChipText(chip.Filter, count, settings), ActiveFilter == chip.Filter);
        }

        NothingNeedsAttention = sum == 0 && ActiveFilter == AttentionFilter.None;
    }

    // Form1.vb CardSlot (:2938-2949).
    private static (Guid Id, int Occurrence) CardSlot(Manuscript manuscript, Dictionary<Guid, int> seen)
    {
        seen.TryGetValue(manuscript.Id, out int occurrence);
        seen[manuscript.Id] = occurrence + 1;
        return (manuscript.Id, occurrence);
    }

    // Form1.vb CardFor (:2954-2992): the card kept in the slot while its key
    // is unchanged, or a new one in its place.
    private CardViewModel CardFor(Manuscript manuscript, (Guid Id, int Occurrence) slot, DateTime today, AppSettings settings)
    {
        CardFacts facts = CardFacts.For(manuscript, SnapshotOf(manuscript), today, settings.FileDrawerSuggestionThreshold);
        if (_cards.TryGetValue(slot, out CardViewModel? kept) && string.Equals(kept.Key, facts.Key, StringComparison.Ordinal))
        {
            kept.Refresh(manuscript, _session.AuthorLibrary);
            return kept;
        }

        var card = new CardViewModel(this, facts, slot, _session.AuthorLibrary);
        _cards[slot] = card;
        return card;
    }

    // Form1.vb DropStaleCards (:3059-3074): the cards of slots the library no
    // longer has, counted in library order.
    private void DropStaleCards(IReadOnlyList<Manuscript> all)
    {
        var seen = new Dictionary<Guid, int>();
        var current = new HashSet<(Guid Id, int Occurrence)>(all.Select(manuscript => CardSlot(manuscript, seen)));
        foreach ((Guid Id, int Occurrence) slot in _cards.Keys.ToList())
        {
            if (!current.Contains(slot))
            {
                _cards.Remove(slot);
            }
        }
    }
}
