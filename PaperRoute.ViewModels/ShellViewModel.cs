using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Recovery;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.ViewModels;

// The window's view model (d1 3.3; shell design B5): the title, the banner
// (the example's, or a snapshot's naming the folder copied), the rail,
// the Board, and the notice strip. The window shows "Loading…" at once, then
// the session's startup notice ("Loaded 7 manuscripts from local storage.")
// once the load is done (d1 3.4). The session and the Board are handed in;
// nothing here starts a session.
//
// The rail is live (shell design B6b): today's six pages from the catalog,
// each opening its page through the navigator and checked while it shows,
// then Online, Settings and Help. Its library summary and Deadlines badge are
// refreshed after each render of the Board as Form1.Shell.vb UpdateRailCounts
// (:419-435) is.
//
// While library work runs (library save window design SV3a to SV3c, build
// issues #422 and #423) the status line says "Saving your library...", the
// window holds input (MainWindow, reading Busy), the navigator refuses to
// move and an ordinary close is refused; a shutdown waits for the work. Each
// save's line, and the standing warning after a failed one, follow it.
public sealed partial class ShellViewModel : ObservableObject, IInteractions
{
    public const string LoadingText = "Loading…";

    // The window title, today's for the example window (Form1.vb:294-303;
    // shell design 3.1 row 1). Nothing marks it apart from the Windows Forms
    // app's: the two programs' process names differ. It stays one string
    // literal, ProductInfo.ProductName's text and " - Example Library",
    // because CI's packed-start judge reads it from this file
    // (.github/scripts/Test-AppImageStart.ps1, Get-SourceConstant);
    // WindowFrameTests checks it against the window's own title.
    public const string ExampleWindowTitle = "PaperRoute Tracker - Example Library";

    // The banner's accessible name, as today's (Form1.Example.vb:48).
    public const string ExampleBannerName = "Example library";

    // Today's banner text (Form1.Example.vb:55-56; shell design 3.1 row 4).
    // Its "Return to My Library" button comes with the person's own library (#421).
    public const string ExampleBannerText =
        "Example library: a fictional research group's manuscripts, to explore and to teach with. " +
        "Change anything; it is discarded when this window closes, and your own library is never opened.";

    private readonly ILibrarySession _session;

    private readonly Navigator _navigator;

    // "7 manuscripts" under the brand once the Board has rendered; empty
    // before (Form1.Shell.vb:187-194, 420-426).
    [ObservableProperty]
    private string _railSummary = string.Empty;

    // The pages come from the catalog (shell design 2.3), shown through the
    // navigator, the one way to switch pages, which starts on the Board. The
    // catalog's Board row is made to give this Board, the one the window's
    // BoardView shows, so the app never holds a second Board. The dispatcher
    // and the debouncer go to the pages the navigator makes; the Board has
    // its own. The shortcut names the rail, the Board and every page show are
    // the PC's unless others are given (macOS design MC4a: the Mac's come
    // with their Command keys, MC4b).
    public ShellViewModel(ILibrarySession session, BoardViewModel board, PageCatalog catalog, IUiDispatcher dispatcher, IDebouncer debouncer, ShortcutNames? shortcutNames = null, RecoveryDrafts? recovery = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(catalog);
        _session = session;
        ShortcutNames = shortcutNames ?? ShortcutNames.Pc;
        NoticeStrip.Notice(LoadingText);
        NoticeStrip.PropertyChanged += OnNoticeStripPropertyChanged;
        Board = board;
        Board.Interactions = this;
        Board.ShortcutNames = ShortcutNames;

        var pages = new PageCatalog(catalog.Rows.Select(row => row.Key == PageKey.Board ? row with { Make = _ => board } : row));
        _navigator = new Navigator(pages, session, this, dispatcher, debouncer, ShortcutNames, recovery);
        Board.Navigator = _navigator;

        // A settings save renders the Board again (Form1.vb:5017, after
        // Preferences' OK): new Needs Attention and File Drawer thresholds
        // reach it with no library change.
        _navigator.Services.Online.SettingsSaved += (_, _) => Board.Render();

        // The rail's pages in the catalog's order, each with its Ctrl+digit
        // from the catalog (Form1.Shell.vb:230-249; 3.1 rows 6 and 7).
        RailPages = [.. pages.Rows.Where(row => row.Place == RailPlace.Pages).Select(PageItem)];

        // Online, the catalog's foot (Settings), and Help (Form1.Shell.vb:273-297;
        // Form1.Online.vb:78-91). Online opens Settings at its Online section
        // (3.1 row 12); Help opens and closes the Help panel, as F1 does (B9).
        // == The rail's collapse and Online button (#420, build 5, RAILLOOK): MakeOnlineItem and PrepareRail, in Shell/Rail/ShellViewModel.Rail.cs ==
        RailCommands =
        [
            MakeOnlineItem(),
            .. pages.Rows.Where(row => row.Place == RailPlace.Foot).Select(PageItem),
            new RailItemViewModel("Help", "Help", ShortcutNames.Help, ShowHelpCommand) { ToolTipLabel = "User Guide" },
        ];

        // Ctrl+1 to Ctrl+6: the page of the catalog's row with that digit
        // (3.3), so a new page cannot renumber the keys. Two rows on one
        // digit are a mistake in the catalog.
        _pageShortcuts = new();
        foreach (PageCatalogRow row in pages.Rows)
        {
            if (row.Digit is int digit && !_pageShortcuts.TryAdd(digit, OpenCommand(new PageRequest(row.Key))))
            {
                throw new ArgumentException($"Two pages of the catalog have the digit {digit}.", nameof(catalog));
            }
        }

        // The rail shows the page before the page host does, so that a page
        // with no stop can give the keyboard to the rail's new stop (shell
        // design 3.2, B8).
        _navigator.CurrentChanged += (_, _) =>
        {
            CheckThePageShown();
            OnPropertyChanged(nameof(CurrentPage));
            WatchTheSavingPage();
            SavePageCommand.NotifyCanExecuteChanged();
        };

        // Nothing is shown yet, so no leave is asked and the move ends here.
        Task<bool> first = _navigator.GoAsync(new PageRequest(PageKey.Board));
        if (!first.IsCompletedSuccessfully || !first.GetAwaiter().GetResult())
        {
            throw new InvalidOperationException("The navigator did not show the Board first.");
        }

        Board.PropertyChanged += OnBoardPropertyChanged;
        UpdateRailCounts();

        // The busy line and the standing warning (library save window design
        // W-1 and W-11) follow the session's state, read on both of its
        // events: a listener of StateChanged that throws stops the later
        // ones, and LibraryChanged is raised after it in a finally.
        session.StateChanged += OnLibraryStateChanged;
        session.LibraryChanged += OnLibraryStateChanged;
        ReadLibraryState();

        // == The rail's collapse and Online button (#420, build 5, RAILLOOK): this line ==
        PrepareRail();

        // == A library that could not be read (#421, build 6, LOADFAIL): this line ==
        WatchForFailedReads();
    }

    // The window's own dialogs (IWindowDialogs): the owned question window and
    // the windows each build adds there. The main window gives its own when it
    // takes this shell as its data context; with none, every dialog answers
    // as its Cancel does, so nothing is changed and nothing unsaved is lost.
    // Pages reach them as services.Interactions.Dialogs.
    public IWindowDialogs? WindowDialogs { get; set; }

    IWindowDialogs IInteractions.Dialogs => WindowDialogs ?? NoWindowDialogs.Instance;

    // The status text the busy line replaced, while the busy line is up.
    private string? _statusBeforeWork;

    // Whether the busy line was put up for the work running now.
    private bool _busyLineUp;

    // Whether the standing warning of a failed save is shown.
    private bool _notSavedShown;

    // A shutdown close has begun: an ordinary close still pending starts
    // nothing more (design W-4).
    private bool _shuttingDown;

    // The Settings section the Online button opens (Form1.Online.vb:91).
    public const string OnlineSection = "Online";

    // The command each Ctrl+digit runs, by digit.
    private readonly Dictionary<int, AsyncRelayCommand> _pageShortcuts;

    // Whether this is the development profile, asked only for a person's own
    // library's title (Form1.vb:294-303); null asks the core
    // (StorageEnvironment.IsDevelopmentProfile). Start-up and tests give theirs.
    public Func<bool>? DevelopmentProfile { get; set; }

    // A person's own library's title names the profile (Form1.vb:294-303).
    public string WindowTitle => _session.Kind switch
    {
        LibraryKind.Example => ExampleWindowTitle,
        LibraryKind.Snapshot => SnapshotWindowTitle(SnapshotSource()),
        LibraryKind.Own => (DevelopmentProfile is { } development
            ? LibraryWindowIdentity.For(LibraryKind.Own, development)
            : LibraryWindowIdentity.For(LibraryKind.Own)).Title,
        _ => throw new InvalidOperationException($"No window title for a {_session.Kind} library."),
    };

    // The banner across the top: the example's and a snapshot's; a person's
    // own library has none, as today.
    public bool ShowsBanner => _session.Kind != LibraryKind.Own;

    public string BannerName => _session.Kind switch
    {
        LibraryKind.Example => ExampleBannerName,
        LibraryKind.Snapshot => SnapshotBannerName,
        LibraryKind.Own => string.Empty,
        _ => throw new InvalidOperationException($"No banner for a {_session.Kind} library."),
    };

    // A snapshot's banner changes once, when the load has made the copy and
    // its time is known.
    public string BannerText => _session.Kind switch
    {
        LibraryKind.Example => ExampleBannerText,
        LibraryKind.Snapshot => SnapshotBannerText(SnapshotSource(), _session.Snapshot?.Copy?.TakenAt),
        LibraryKind.Own => string.Empty,
        _ => throw new InvalidOperationException($"No banner for a {_session.Kind} library."),
    };

    // The snapshot's banner name (d1 1.3).
    public const string SnapshotBannerName = "Read-only snapshot";

    // The window title of a snapshot: the app, then the folder copied (shell
    // design 3.1 row 1).
    public static string SnapshotWindowTitle(string sourceFolder) =>
        "PaperRoute Tracker - Read-only snapshot of " + sourceFolder;

    // The snapshot's banner (d1 1.3, "Read-only snapshot taken at h:mm.
    // Nothing you do here is saved."), naming the folder copied; before the
    // copy is made it has no time.
    public static string SnapshotBannerText(string sourceFolder, DateTime? takenAt) =>
        "Read-only snapshot of the library in " + sourceFolder +
        (takenAt is { } time ? ", taken at " + ReadOnlySnapshot.TimeText(time) : string.Empty) +
        ". Nothing you do here is saved; the trial shows a copy and never changes that folder.";

    // The line under the brand (Form1.Shell.vb:180-185).
    public string Tagline => ProductInfo.Tagline;

    public BoardViewModel Board { get; }

    // The names of the window's shortcuts, which the rail, the Board and the
    // pages (ShellServices.ShortcutNames) show.
    public ShortcutNames ShortcutNames { get; }

    // Whether library work runs (shell design 2.6), the flag every page reads
    // through ShellServices.Busy and the window reads to hold input while a
    // save runs (library save window design W-2).
    public LibraryBusy Busy => _navigator.Services.Busy;

    // The window holds keys, clicks and the wheel (MainWindow), the navigator
    // refuses to move and an ordinary close is refused: while library work
    // runs, and while an update downloads and installs, as today's window
    // was disabled then (UpdateService.vb:240-263; target map row 356).
    // Read live.
    public bool IsWindowHeld => Busy.IsLibraryBusy || Updates?.IsInstalling == true;

    // The one way to switch pages (shell design 2.3): the rail and the Board's
    // links reach it, and the keys from B7 on.
    public INavigator Navigator => _navigator;

    // What every page is given (ShellServices), the one RecoveryDrafts among
    // them (Services.Recovery), which the error path reads too
    // (Errors.InterfaceErrors.SceneOf).
    public ShellServices Services => _navigator.Services;

    // The page shown, the navigator's, whose leave guard the window's close
    // asks (shell design 3.1 row 5) and whose title names the page host
    // (B6a). It changes, and says so, whenever the navigator moves. Never
    // null: the navigator shows the Board from the start.
    public IPage CurrentPage => _navigator.CurrentPage ?? Board;

    // Board, Library, Journals, Deadlines, Insights, Import & Export.
    public IReadOnlyList<RailItemViewModel> RailPages { get; }

    // Online, Settings, Help.
    public IReadOnlyList<RailItemViewModel> RailCommands { get; }

    public RailItemViewModel BoardItem => RailItem(PageKey.Board);

    public RailItemViewModel DeadlinesItem => RailItem(PageKey.Deadlines);

    // The notice strip (shell design 2.4): the status line and the notices
    // that stay. Every notice goes through it.
    public NoticeStripViewModel NoticeStrip { get; } = new();

    // The strip's status line, which the window shows and the Board's tests read.
    public string Notice => NoticeStrip.Status;

    void IInteractions.Notice(string text) => NoticeStrip.Notice(text);

    void IInteractions.Show(StandingNotice notice) => NoticeStrip.Show(notice);

    void IInteractions.Withdraw(string key) => NoticeStrip.Withdraw(key);

    // Whether the page is made once and shown again (the navigator keeps it),
    // so the page host keeps its view while it is hidden; a page made afresh
    // on each visit (Settings) has its view dropped when left.
    public bool Keeps(IPage page) => _navigator.Keeps(page);

    // The window's keys (shell design 3.3; Form1.vb ProcessCmdKey,
    // :2539-2600). Each moves through the navigator, as the rail does. Each
    // but Ctrl+S is always executable, so its key is always consumed as
    // today's are, whatever history holds; a move the navigator refuses (the
    // page shown would not be left, or another move is under way) changes
    // nothing. A fault in a move (a leave guard that throws) is thrown again
    // on the interface thread, as the rail's is.

    // Ctrl+digit (:2562-2580): the command for that digit's page, the same
    // move as its rail item; null when no page has the digit.
    public IAsyncRelayCommand? PageShortcutCommand(int digit) => _pageShortcuts.GetValueOrDefault(digit);

    // Ctrl+F (:2553-2560): the Board first, then its search box takes the
    // keyboard with its text selected, unless the page shown would not be
    // left. The Board's view answers the Board's request.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SearchBoardAsync()
    {
        await OpenAsync(new PageRequest(PageKey.Board));
        if (ReferenceEquals(CurrentPage, Board))
        {
            Board.RequestSearchFocus();
        }
    }

    // Ctrl+S (:2546-2551): saves the page shown if it is a page that saves
    // and can save now; else the command cannot run, so the key passes on to
    // the control that has the keyboard, as today's does off the manuscript
    // page. Whether a second save may start while one runs is the page's.
    [RelayCommand(CanExecute = nameof(CanSavePage), AllowConcurrentExecutions = true)]
    private Task SavePageAsync() =>
        CurrentPage is ISavingPage { CanSave: true } page ? page.SaveAsync() : Task.CompletedTask;

    private bool CanSavePage() => CurrentPage is ISavingPage { CanSave: true };

    // The saving page whose CanSaveChanged the shell listens to: the page
    // shown, or none. The listening moves with the page shown, so a page left
    // no longer reaches the Save command (macOS design MC0).
    private ISavingPage? _savingPageWatched;

    private void WatchTheSavingPage()
    {
        ISavingPage? shown = CurrentPage as ISavingPage;
        if (ReferenceEquals(shown, _savingPageWatched))
        {
            return;
        }

        if (_savingPageWatched is not null)
        {
            _savingPageWatched.CanSaveChanged -= OnSavingPageCanSaveChanged;
        }

        _savingPageWatched = shown;
        if (shown is not null)
        {
            shown.CanSaveChanged += OnSavingPageCanSaveChanged;
        }
    }

    private void OnSavingPageCanSaveChanged(object? sender, EventArgs e) => SavePageCommand.NotifyCanExecuteChanged();

    // Alt+Left and Browser Back, Alt+Right and Browser Forward (:2582-2587):
    // with nowhere to go they do nothing, and the key is still consumed.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task GoBackAsync() => await _navigator.GoBackAsync();

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task GoForwardAsync() => await _navigator.GoForwardAsync();

    // == Help (#435, build 20, HELP): F1, the rail's Help and the panel, in Help/ShellViewModel.Help.cs ==

    // == Recovery drafts (#424, build 9, DRAFTS): the shutdown's draft, in Recovery/ShellViewModel.Drafts.cs ==
    // Writes the open page's draft through Services.Recovery, or at a hand-off
    // ends this session's drafts.
    partial void WriteDraftAtShutdown();

    // == Update offer (#435, build 20, UPDATENOTICE): UpdateCommand and the offer's notice ==
    // Updates, OfferUpdatesFrom and UpdateCommand are in Updates/ShellViewModel.Updates.cs.

    // == Backup and Restore (#434, build 19, IEBACKUP): only what must live on the shell ==

    // How a restore that went through restarts PaperRoute (ImportExport.RestoreRestart):
    // the app gives it (App, Prepare); with none, the Import & Export page says that
    // PaperRoute could not restart.
    public ImportExport.RestoreRestart? RestoreRestart { get; set; }

    // A rail item for a page of the catalog: its label, icon and Ctrl+digit.
    private RailItemViewModel PageItem(PageCatalogRow row) =>
        new(row.Label, row.Glyph ?? row.Key.Name, row.Digit is int digit ? ShortcutNames.Page(digit) : null, OpenCommand(new PageRequest(row.Key)))
        {
            Page = row.Key,
        };

    // Every move a rail item or a Ctrl+digit asks for goes through the
    // navigator, which refuses a second while one is under way, so the item
    // stays enabled and the key is always consumed.
    private AsyncRelayCommand OpenCommand(PageRequest request) =>
        new(() => OpenAsync(request), AsyncRelayCommandOptions.AllowConcurrentExecutions);

    // A refused move (the page shown would not be left) keeps the rail on
    // the page shown, though a clicked item has checked itself (3.1 row 18).
    private async Task OpenAsync(PageRequest request)
    {
        if (!await _navigator.GoAsync(request))
        {
            foreach (RailItemViewModel item in RailPages)
            {
                item.RepeatIsSelected();
            }
        }
    }

    // The rail checks the page shown, and while a manuscript shows the page
    // it was opened from (the navigator's Origin, 3.1 row 8; today's
    // Form1.Shell.vb:393-416); nothing while Settings, off its pages, shows.
    // Its pages are one Tab stop: the checked one, or the Board while none
    // is checked (shell design 6). While Settings shows, by whatever way it
    // was opened, its item says "Current page" and is drawn current (the
    // Settings row).
    private void CheckThePageShown()
    {
        PageKey? shown = _navigator.Current?.Page;
        PageKey? railPage = shown == PageKey.Manuscript ? _navigator.Origin : shown;
        bool any = RailPages.Any(item => item.Page == railPage);
        foreach (RailItemViewModel item in RailPages)
        {
            item.IsSelected = item.Page == railPage;
            item.IsTabStop = any ? item.IsSelected : item.Page == PageKey.Board;
        }

        foreach (RailItemViewModel item in RailCommands)
        {
            item.IsCurrent = item.Page is not null && item.Page == shown;
        }
    }

    private RailItemViewModel RailItem(PageKey page) =>
        RailPages.FirstOrDefault(item => item.Page == page)
        ?? throw new InvalidOperationException($"The rail has no item for {page}.");

    private void OnNoticeStripPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NoticeStripViewModel.Status))
        {
            OnPropertyChanged(nameof(Notice));
        }
    }

    private void OnBoardPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // RenderCount moves last in a render, after both figures.
        if (e.PropertyName == nameof(BoardViewModel.RenderCount))
        {
            UpdateRailCounts();
        }
    }

    // Form1.Shell.vb UpdateRailCounts (:420-435), without the development
    // profile's line: the trial never runs on the development profile.
    private void UpdateRailCounts()
    {
        if (Board.RenderCount == 0)
        {
            RailSummary = string.Empty;
            DeadlinesItem.Count = 0;
            return;
        }

        int count = Board.ManuscriptCount;
        RailSummary = count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " manuscript" : " manuscripts");

        // == The rail's Deadlines badge (#432, build 17, DEADLINES): this line ==
        DeadlinesItem.Count = Board.DeadlinesDueCount;
    }

    // Started from the interface thread; the session reads off it and the
    // await comes back here (no ConfigureAwait(false) in view-model code).
    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancel)
    {
        NoticeStrip.Notice(LoadingText);
        try
        {
            await _session.LoadAsync(cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // Cancelled by the window's close (CloseAsync): the load published
            // nothing, and the window is closing.
            return;
        }

        NoticeStrip.Notice(_session.StartupNotice);

        // == A library that could not be read (#421, build 6, LOADFAIL): the recovery panel, in Startup/MidSession/ShellViewModel.Recovery.cs ==
        ShowTheLoadsFailure();
        if (_session.Kind == LibraryKind.Snapshot)
        {
            OnPropertyChanged(nameof(BannerText));
        }
    }

    // The busy line and the standing warning, from the session's state
    // (library save window design W-1 and W-11; Form1.LibraryWork.vb
    // RunLibraryWork, :80-116; Form1.vb:655-661). As library work starts,
    // the status text is kept and "Saving your library..." shown; once it has
    // ended, the kept text comes back, only if the busy line still shows (a
    // line shown during the work stays). The save's own result line follows
    // from LibrarySaveReport. The Failure notice "Warning: latest changes were
    // not saved." is shown when SaveFailed turns true and withdrawn when it
    // turns false, once per run of failures. Read on StateChanged and
    // LibraryChanged, and by LibrarySaveReport after a save whose listener
    // threw.
    internal void ReadLibraryState()
    {
        bool working = _session.IsWorking;
        if (working && !_busyLineUp)
        {
            // Library work that runs now may fail anew: the next close asks
            // again after a failed save.
            _closeWithoutSaving = false;
            _busyLineUp = true;
            _statusBeforeWork = NoticeStrip.Status;
            NoticeStrip.Notice(LibrarySaveReport.SavingText);
        }
        else if (!working && _busyLineUp)
        {
            _busyLineUp = false;
            if (string.Equals(NoticeStrip.Status, LibrarySaveReport.SavingText, StringComparison.Ordinal))
            {
                NoticeStrip.Notice(_statusBeforeWork);
            }

            _statusBeforeWork = null;
        }

        bool failed = _session.SaveFailed;
        if (failed != _notSavedShown)
        {
            _notSavedShown = failed;
            if (failed)
            {
                NoticeStrip.Show(LibrarySaveReport.NotSavedNotice);
            }
            else
            {
                NoticeStrip.Withdraw(LibrarySaveReport.FailedNoticeKey);
            }
        }
    }

    private void OnLibraryStateChanged(object? sender, EventArgs e) => ReadLibraryState();

    // == The close after a failed save, and the shutdown's end of the save (#422, build 7, SAVEEND): CloseAsync below is yours ==

    // The window's close step (shell design 3.1 row 5; Form1.ManuscriptPage.vb
    // OnFormClosing, :1413-1474). True: the window may close.
    //
    // At the operating system's shutdown or log-off it is never refused and
    // asks nothing (library save window design W-7 and W-12; today's
    // OnFormClosing, Form1.ManuscriptPage.vb:1424-1436): it blocks until
    // running library work has ended and ends a library save it waited for
    // (FinishWorkForShutdown, as today's FinishLibraryWorkForShutdown); then
    // the open page's recovery draft (its slot, below); then, if a save has
    // failed (SaveFailed, that one included), the save is tried once more on
    // this blocked thread, with no question and no line (RetryAtShutdown).
    // It returns a finished true; an ordinary close still pending then
    // starts nothing more. What the ended save and the retry ended in stays
    // for the window's line on standard error (design W-9). A page save or
    // a delete waited for keeps its own end, run later on this thread, so the
    // retry refuses over it, and the page's edits go to the draft (design
    // W-12 (c)). A settings save held during that load is not written
    // here: the session writes it on this thread once the load publishes,
    // which a shutdown may never let happen. Its loss loses nothing a person
    // changed, because a save held during a load writes the settings that
    // load has just read (ILibrarySession.SaveSettingsAsync).
    //
    // Otherwise it is refused at once while library work runs, before the
    // page is asked, with no new text: the busy line says what runs, as
    // today's refusal (Form1.ManuscriptPage.vb:1451-1456; design W-4). Then
    // the page shown is asked, and a refusal keeps the window; then a running
    // load is cancelled and its end awaited, whatever it ended in; then a save
    // started meanwhile (during the page's question) is waited for. Then,
    // after a failed save, the window asks "Save again before closing?"
    // (SaveAgainQuestion, design W-13; ConfirmCloseUnsavedLibrary,
    // Form1.ManuscriptPage.vb:1382-1410, 1462-1464): Yes saves again through
    // LibrarySaveReport, with its line, and closes only if that save went
    // through; No closes; Cancel, the question's window closed, and no window
    // to ask in stay. A shutdown while it asks keeps this close from going
    // on. True only right after a check, in the same turn, that no work runs.
    // Finished at once when the page answers at once, nothing runs and no
    // save has failed.
    public ValueTask<bool> CloseAsync(CloseKind kind)
    {
        if (kind == CloseKind.Shutdown)
        {
            _shuttingDown = true;
            SaveOutcome? ended = _session.FinishWorkForShutdown();

            // A restore that went through while the system shut down: its own
            // end, which hands over, is still to run on this thread, and may
            // never. What memory holds is the library it replaced, so no
            // draft of its page and no retry of its failed save may reach the
            // restored one (1.0.x's handingOverAfterRestore, #116).
            if (_session.LibraryReplaced)
            {
                HandOver();
            }

            // == The open page's recovery draft at shutdown (#424, build 9, DRAFTS): WriteDraftAtShutdown ==
            // Between the end of the work and the retry, as today's
            // WriteRecoveryDraft (#421, D2), through Services.Recovery.
            WriteDraftAtShutdown();

            SaveOutcome? retried = _session.SaveFailed && !_session.LibraryReplaced ? RetryAtShutdown(_session) : null;
            ShutdownEndedSave = ended?.Kind;
            ShutdownRetry = retried?.Kind;
            return ValueTask.FromResult(true);
        }

        // A window handing over to another copy closes at once, asking
        // nothing and saving nothing (Form1.ManuscriptPage.vb:1441-1446).
        // While an update installs, a close is refused, as while library work
        // runs; the update's own close steps do not come through here.
        return IsHandingOver ? ValueTask.FromResult(true)
            : Updates?.IsInstalling == true ? ValueTask.FromResult(false)
            : CloseWhenAllowedAsync();
    }

    // This copy is handing over to another (today's handingOverAfterRestore,
    // Form1.vb:4440): a restore has gone through and what memory holds is the
    // library it replaced, or an update has been handed to its updater. The
    // close the app's end then sends through the window (its Shutdown closes
    // the main window in code) is not a person's close: it asks nothing.
    public bool IsHandingOver { get; private set; }

    public void HandOver() => IsHandingOver = true;

    // The person said No to "Save again before closing?": a later close step
    // asks it no more until library work runs again (ReadLibraryState) or an
    // update that asked it ends without its restart. Today's update asked it
    // twice, before the download and before the restart
    // (Form1.vb:4971-4992), so that a save failing during the download is
    // asked about; that save is library work, which asks again.
    private bool _closeWithoutSaving;

    // What the shutdown's close ended a save it waited for in, and what its
    // retry ended in; null for none (design W-9's line).
    public SaveOutcomeKind? ShutdownEndedSave { get; private set; }

    public SaveOutcomeKind? ShutdownRetry { get; private set; }

    private async ValueTask<bool> CloseWhenAllowedAsync()
    {
        if (_shuttingDown || _session.IsWorking)
        {
            return false;
        }

        if (!await CurrentPage.CanLeaveAsync() || _shuttingDown)
        {
            return false;
        }

        if (LoadCommand.IsRunning && LoadCommand.ExecutionTask is { } load)
        {
            LoadCommand.Cancel();
            await Task.WhenAny(load);
        }

        if (!await WhenIdleAsync())
        {
            return false;
        }

        if (_session.SaveFailed && !_closeWithoutSaving && !await SaveAgainBeforeClosingAsync())
        {
            return false;
        }

        return await WhenIdleAsync();
    }

    // Waits until no library work runs; false once a shutdown has begun.
    // True only in the turn that saw no work running.
    private async Task<bool> WhenIdleAsync()
    {
        while (_session.IsWorking && !_shuttingDown)
        {
            await LibraryWork.WhenIdleAsync(_session);
        }

        return !_shuttingDown;
    }

    // The question after a failed save, in the window's owned question
    // window. True: the close may go on.
    private async Task<bool> SaveAgainBeforeClosingAsync()
    {
        int answer = await ((IInteractions)this).Dialogs.AskAsync(SaveAgainQuestion.Question);
        if (!await WhenIdleAsync())
        {
            return false;
        }

        switch (SaveAgainQuestion.ChoiceOf(answer))
        {
            case ManuscriptPage.SaveChoice.Yes:
                // A save that went through while the question showed (the
                // page's own) leaves nothing to save again.
                return !_session.SaveFailed
                    || (await LibrarySaveReport.SaveAndReportAsync(_session, this, CancellationToken.None)).Kind == SaveOutcomeKind.Saved;

            case ManuscriptPage.SaveChoice.No:
                _closeWithoutSaving = true;
                return true;

            default:
                return false;
        }
    }

    // The shutdown's one retry of a failed save (design section 6, rule 6),
    // on the blocked interface thread: started through the session's
    // SaveAsync, the one way the library is written, and ended by
    // FinishWorkForShutdown, so it needs nothing from this thread. A retry
    // that ends at once (refused, or its worker done before its first await)
    // gives its own result; one whose listener threw is read from SaveFailed.
    // Shows nothing and asks nothing. It lives here, beside the close step,
    // as LibrarySaveReport is not this build's to change.
    private static SaveOutcome RetryAtShutdown(ILibrarySession session)
    {
        Task<SaveOutcome> retry = session.SaveAsync(CancellationToken.None);
        if (!retry.IsCompleted)
        {
            // A listener that throws as the retry starts faults the task
            // later, on the end the shutdown has made empty; it is observed.
            _ = retry.ContinueWith(static ended => _ = ended.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return session.FinishWorkForShutdown() ?? SaveOutcome.Refused;
        }

        if (retry.IsCompletedSuccessfully)
        {
            return retry.Result;
        }

        _ = retry.Exception;
        return session.SaveFailed ? SaveOutcome.Failed(LibrarySaveReport.CouldNotSaveText) : SaveOutcome.Saved(warning: null);
    }

    private string SnapshotSource() =>
        _session.Snapshot?.SourceFolder
        ?? throw new InvalidOperationException("A snapshot session names no folder.");
}
