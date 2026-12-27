using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Library;

// The Library page (#430), its Manuscripts table: every manuscript on every
// shelf in one sortable, filterable table (Form1.Shell.vb:1350-1935, target
// map row 4, "no change"). The page's frame is today's: the title, the
// filter box beside it, one line under it, and the two view tabs,
// Manuscripts (N) and Authors & Affiliations (AuthorsAffiliationsViewModel,
// the reusable people and affiliations, which saves each change it makes).
//
// Each visit begins as a new page did (BeginLibraryVisit, :1392-1471): on
// the Manuscripts view, the filter empty, every manuscript in the library's
// order with no column sorted, no row selected, the table at its top (the
// view scrolls it on VisitStarted). Only the visit after a manuscript was
// opened from the table selects that manuscript's row, so that a person who
// goes back is where they were (#602). While the page shows, a change of the
// library fills the table again (RefreshOpenPage, :1917-1929), keeping the
// filter, the sort and the selected manuscript's row. The filter waits 200 ms
// after the last change (libraryFilterDebounceTimer, :67, 1514-1518) on a
// debouncer of the page's own (#430's comment). Nothing reads the library
// while library work runs (shell design 2.6 rule 4; :1755-1767): a fill
// asked for then waits for the LibraryChanged the session raises once the
// work has ended. Enter or a double-click opens the row's manuscript
// (:1724-1735, 1906-1914) through the navigator. The table saves nothing; the
// page is kept, as today's Library page is. While the Authors & Affiliations
// view holds unsaved edits, the page is not left (its leave guard offers Save
// or Discard), Ctrl+S saves them, and the view tabs wait.
public sealed partial class LibraryViewModel : ObservableObject, IPage, ISavingPage
{
    // Form1.Shell.vb libraryFilterDebounceTimer (:67).
    public static readonly TimeSpan FilterDelay = TimeSpan.FromMilliseconds(200);

    // Today's texts (BuildLibraryPage, :1505-1523; ShowLibraryManuscripts, :1705, 1746-1750), word for word.
    public const string PageTitle = "Library";

    public const string DescriptionText = "Every manuscript on every shelf, and the reusable authors and affiliations they share.";

    public const string FilterPlaceholderText = "Filter by title, journal, stage, route, type, or tag";

    // Over the Authors & Affiliations tab the filter still searches the
    // manuscripts' table, as today's did; the box says so there (#587).
    public const string AuthorsFilterPlaceholderText = "Filter the list on the Manuscripts tab";

    public const string FilterNameText = "Filter the Library";

    public const string TableNameText = "All manuscripts. Press Enter to open the selected manuscript.";

    public const string NoManuscriptsText = "No manuscripts yet. Add one from the Board, or bring in existing work from Import & Export.";

    // Another program holds the clipboard: Help's words for its copy key.
    public const string ClipboardBusyText = "The clipboard is busy; try again.";

    public const string ManuscriptsTabName = "Manuscripts";

    public const string AuthorsTabName = "Authors & Affiliations";

    public const int ManuscriptsView = 0;

    public const int AuthorsView = 1;

    // == ORCID Works... and the welcome's ORCID works (#430, build 15, LIBORCID) ==
    // A request's Section that opens the page on Authors & Affiliations, and
    // the line shown with it (Form1.Welcome.vb:247).
    public const string OrcidWorksSection = "OrcidWorks";

    public const string OrcidWorksLine = "Select an author, then choose ORCID... to review and import their public works.";

    // The page's request for it.
    public static PageRequest OrcidWorksRequest { get; } = new(PageKey.Library, Section: OrcidWorksSection);

    private readonly ILibrarySession _session;
    private readonly INavigator _navigator;
    private readonly LibraryBusy _busy;
    private readonly IDebouncer _filterWait;
    private readonly IInteractions _interactions;

    // Whether the page listens to the library: while it is shown only, so a
    // hidden page holds no handler (IPage.Hidden).
    private bool _listening;

    // While set, a change of the filter or the view starts nothing: the
    // visit's own reset.
    private bool _resetting;

    [ObservableProperty]
    private string _filterText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsManuscriptsView), nameof(IsAuthorsView), nameof(FilterPlaceholder))]
    private int _selectedViewIndex;

    [ObservableProperty]
    private IReadOnlyList<LibraryRowViewModel> _rows = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenSelectedCommand), nameof(CopySelectedCommand))]
    private LibraryRowViewModel? _selectedRow;

    // The table's empty line; empty while rows show, and while a fill waits
    // for library work to end.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEmptyMessage))]
    private string _emptyMessage = string.Empty;

    // What the last change of the filter left, for a screen reader (#442):
    // "3 of 25 manuscripts.", or the empty line. Empty after any other fill.
    [ObservableProperty]
    private string _filterAnnouncement = string.Empty;

    // The filter was changed and no fill has shown it yet.
    private bool _filterChanged;

    // A fill was asked for while library work ran; the LibraryChanged after
    // the work fills the table.
    [ObservableProperty]
    private bool _isFillWaiting;

    // Fills so far; tests read it.
    [ObservableProperty]
    private int _fillCount;

    // The page's factory (PageCatalog): the services, and a filter wait of its own.
    public LibraryViewModel(ShellServices services)
        : this(services, new PostedDebouncer(TimeProvider.System, (services ?? throw new ArgumentNullException(nameof(services))).Dispatcher))
    {
    }

    // Tests give a wait they fire by hand.
    public LibraryViewModel(ShellServices services, IDebouncer filterWait)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(filterWait);
        _session = services.Session;
        _navigator = services.Navigator;
        _busy = services.Busy;
        _filterWait = filterWait;
        ManuscriptsTab = new LibraryTabViewModel("Manuscripts", ManuscriptsTabName, Count(0));
        AuthorsTab = new LibraryTabViewModel("Authors", AuthorsTabName);
        Views = [ManuscriptsTab, AuthorsTab];
        Columns = [.. LibraryColumns.All.Select(column => new LibraryColumnViewModel(column))];
        _interactions = services.Interactions;
        Authors = new AuthorsAffiliationsViewModel(services);
        Authors.PropertyChanged += OnAuthorsChanged;
        Authors.CanSaveChanged += (_, _) => CanSaveChanged?.Invoke(this, EventArgs.Empty);
    }

    // Raised as each visit begins, once the table is reset: the view scrolls
    // the table to its top.
    public event EventHandler? VisitStarted;

    // The page host's name, as the catalog's row names the page.
    public string Title => PageTitle;

    public string Description => DescriptionText;

    public string FilterPlaceholder => IsAuthorsView ? AuthorsFilterPlaceholderText : FilterPlaceholderText;

    public string FilterName => FilterNameText;

    public string TableName => TableNameText;

    // Puts a text on the clipboard: the view gives its window's. True when
    // the clipboard took it.
    public Func<string, Task<bool>>? CopyText { get; set; }

    // The Authors & Affiliations view (#430, build 15, LIBAUTHORS).
    public AuthorsAffiliationsViewModel Authors { get; }

    // The view tabs take input unless the Authors & Affiliations view holds
    // unsaved edits or saves, as today's modal editor held the page.
    public bool AreViewsEnabled => !Authors.HoldsEdits && !Authors.IsSaving;

    // Ctrl+S saves the Authors & Affiliations view's open panel.
    public bool CanSave => IsAuthorsView && Authors.CanSave;

    public LibraryTabViewModel ManuscriptsTab { get; }

    public LibraryTabViewModel AuthorsTab { get; }

    // Manuscripts, then Authors & Affiliations.
    public IReadOnlyList<LibraryTabViewModel> Views { get; }

    public bool IsManuscriptsView => SelectedViewIndex == ManuscriptsView;

    public bool IsAuthorsView => SelectedViewIndex == AuthorsView;

    // Title, Stage, Shelf, Target journal, Route, Type, Tags, Days in stage.
    public IReadOnlyList<LibraryColumnViewModel> Columns { get; }

    public bool HasEmptyMessage => EmptyMessage.Length > 0;

    // The column the table is sorted by, and which way; none at a visit's start.
    public LibraryColumnViewModel? SortColumn => Columns.FirstOrDefault(column => column.Sort != LibrarySort.None);

    public void Shown(PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!_listening)
        {
            _session.LibraryChanged += OnLibraryChanged;
            _listening = true;
        }

        BeginVisit();

        // == Your Citations' Open Authors & Affiliations (#433, build 18, CITATIONS) ==
        // A request that names the Authors view begins the visit there, as
        // today's button checks that tab (ShowOwnAuthorRecord, Form1.Citations.vb:321-327).
        if (request.Section == AuthorsTab.Key)
        {
            SelectedViewIndex = AuthorsView;
        }

        // == ORCID Works... and the welcome's ORCID works (#430, build 15, LIBORCID) ==
        // Today's OpenOrcidWorks (Form1.Welcome.vb:241-250): the Library on
        // its Authors & Affiliations view, and the line that says what to do.
        if (request.Section == OrcidWorksSection)
        {
            SelectedViewIndex = AuthorsView;
            _interactions.Notice(OrcidWorksLine);
        }
    }

    // Leaving the page stops the filter's wait (LeaveCurrentPage,
    // Form1.Shell.vb:841) and stops listening to the library.
    public void Hidden()
    {
        _filterWait.Stop();
        _session.LibraryChanged -= OnLibraryChanged;
        _listening = false;
        Authors.Hidden();
    }

    // The leave guard: the Authors & Affiliations view's unsaved edits keep
    // the page, and its notice offers Save or Discard.
    public ValueTask<bool> CanLeaveAsync() => ValueTask.FromResult(Authors.CanLeave());

    public event EventHandler? CanSaveChanged;

    Task ISavingPage.SaveAsync() => IsAuthorsView ? Authors.SaveCommand.ExecuteAsync(null) : Task.CompletedTask;

    // Sorts the table by the column, as the grid's automatic sort does: up,
    // and down when it was sorted up by that column already. Rows that
    // compare equal keep the order they were shown in, and the selected row
    // stays selected.
    [RelayCommand]
    private void Sort(LibraryColumnViewModel? column)
    {
        if (column is null)
        {
            return;
        }

        LibrarySort next = column.Sort == LibrarySort.Ascending ? LibrarySort.Descending : LibrarySort.Ascending;
        foreach (LibraryColumnViewModel other in Columns)
        {
            other.Sort = ReferenceEquals(other, column) ? next : LibrarySort.None;
        }

        OnPropertyChanged(nameof(SortColumn));
        LibraryRowViewModel? selected = SelectedRow;
        Rows = Sorted(Rows);
        SelectedRow = selected;
    }

    // The manuscript last opened from the table, until the next fill has
    // selected its row.
    private Guid? _opened;

    // Opens a row's manuscript (OpenLibraryRow, :1906-1914): Enter on the
    // selected row, or a double-click on any row.
    [RelayCommand]
    private async Task OpenAsync(LibraryRowViewModel? row)
    {
        if (row is not null && await _navigator.GoAsync(new PageRequest(PageKey.Manuscript, row.Id)))
        {
            _opened = row.Id;
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedRow))]
    private Task OpenSelectedAsync() => OpenAsync(SelectedRow);

    private bool HasSelectedRow() => SelectedRow is not null;

    // == Ctrl+C on the table (#435, build 20, SMALLGAPS) ==
    // Puts the selected row on the clipboard (LibraryRowViewModel.CopyText),
    // as today's grid did by itself: one row, since the table selects one,
    // and nothing said when it went well. Off while no row is selected and
    // while library work runs, when today's window took no key.
    [RelayCommand(CanExecute = nameof(CanCopySelected))]
    private async Task CopySelectedAsync()
    {
        if (SelectedRow is { } row && CopyText is { } copy && !await copy(row.CopyText))
        {
            _interactions.Notice(ClipboardBusyText);
        }
    }

    private bool CanCopySelected() => SelectedRow is not null && !_busy.IsLibraryBusy;

    // Each change of the filter starts its wait again (:1514-1518).
    partial void OnFilterTextChanged(string value)
    {
        if (!_resetting)
        {
            _filterChanged = true;
            _filterWait.Restart(FilterDelay, Fill);
        }
    }

    // The Manuscripts view shown again is a new table (ShowLibraryManuscripts
    // after ClearLibraryContent, :1588-1622, 1701-1752): not sorted, no row
    // selected, filled with the filter as it stands.
    partial void OnSelectedViewIndexChanged(int value)
    {
        if (value == AuthorsView)
        {
            Authors.Shown();
        }
        else
        {
            Authors.Hidden();
        }

        CanSaveChanged?.Invoke(this, EventArgs.Empty);
        if (_resetting || value != ManuscriptsView)
        {
            return;
        }

        ClearSort();
        SelectedRow = null;
        Fill();
    }

    // BeginLibraryVisit (:1404-1471). A visit asked for while the Authors &
    // Affiliations view holds unsaved edits keeps that view as it is.
    private void BeginVisit()
    {
        if ((Authors.HoldsEdits || Authors.Stage.IsOpen) && IsAuthorsView)
        {
            Authors.Shown();
            return;
        }

        _filterWait.Stop();
        _filterChanged = false;
        _resetting = true;
        try
        {
            FilterText = string.Empty;
            SelectedViewIndex = ManuscriptsView;
        }
        finally
        {
            _resetting = false;
        }

        ClearSort();
        SelectedRow = null;
        if (_busy.IsLibraryBusy)
        {
            // The rows of the last visit were filled with its filter and
            // sort; none is shown until the work has ended.
            Rows = [];
            EmptyMessage = string.Empty;
            IsFillWaiting = true;
        }
        else
        {
            Fill();
        }

        VisitStarted?.Invoke(this, EventArgs.Empty);
    }

    private void OnLibraryChanged(object? sender, EventArgs e) => Fill();

    private void OnAuthorsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AuthorsAffiliationsViewModel.HoldsEdits) or nameof(AuthorsAffiliationsViewModel.IsSaving))
        {
            OnPropertyChanged(nameof(AreViewsEnabled));
        }
    }

    // FillLibraryGrid (:1770-1827): every manuscript the filter lists, in the
    // library's order, then sorted as the table is; the selected manuscript's
    // row selected again; the tab's count; the empty line.
    private void Fill()
    {
        _filterWait.Stop();
        if (_busy.IsLibraryBusy)
        {
            IsFillWaiting = true;
            return;
        }

        IsFillWaiting = false;
        Manuscript? selected = SelectedRow?.Manuscript;
        string filter = FilterText.Trim();
        DateTime today = _session.Today;
        IReadOnlyList<Manuscript> library = _session.Manuscripts;
        List<LibraryRowViewModel> listed = [.. library
            .Where(manuscript => manuscript is not null)
            .Select(manuscript => new LibraryRowViewModel(manuscript, today))
            .Where(row => LibraryRules.Matches(row, filter))];

        IReadOnlyList<LibraryRowViewModel> rows = Sorted(listed);
        Rows = rows;
        SelectedRow = _opened is { } opened
            ? rows.FirstOrDefault(row => row.Id == opened)
            : selected is null ? null : rows.FirstOrDefault(row => ReferenceEquals(row.Manuscript, selected));
        _opened = null;
        ManuscriptsTab.TabCount = Count(library.Count);
        EmptyMessage = rows.Count > 0
            ? string.Empty
            : library.Count == 0
                ? NoManuscriptsText
                : "No manuscripts match \"" + filter + "\".";
        FilterAnnouncement = !_filterChanged ? string.Empty
            : rows.Count == 0 ? EmptyMessage
            : filter.Length == 0 ? "Filter cleared. " + Manuscripts(library.Count) + "."
            : Count(rows.Count) + " of " + Manuscripts(library.Count) + ".";
        _filterChanged = false;
        FillCount++;
    }

    // The rows in the table's sort, ties in the order given (a stable sort).
    private IReadOnlyList<LibraryRowViewModel> Sorted(IReadOnlyList<LibraryRowViewModel> rows)
    {
        if (SortColumn is not { } column)
        {
            return rows;
        }

        var comparer = Comparer<LibraryRowViewModel>.Create((x, y) => LibraryRules.Compare(x, y, column.Column));
        return column.Sort == LibrarySort.Descending
            ? [.. rows.OrderByDescending(row => row, comparer)]
            : [.. rows.OrderBy(row => row, comparer)];
    }

    private void ClearSort()
    {
        foreach (LibraryColumnViewModel column in Columns)
        {
            column.Sort = LibrarySort.None;
        }

        OnPropertyChanged(nameof(SortColumn));
    }

    private static string Manuscripts(int count) => Count(count) + (count == 1 ? " manuscript" : " manuscripts");

    // The tab's count, as Integer.ToString writes it (:1543, 1824).
    private static string Count(int count) => count.ToString(CultureInfo.CurrentCulture);
}
