using System.ComponentModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage;

// The manuscript page's frame (build 9's design, 2.2 and 2.5): one working
// copy, its sections, the Unsaved changes bar, Save and Discard. One serves a
// page host and is opened record after record, as today's kept editor is.
// It is the shell's manuscript page itself (V1a): the catalog's row makes it
// with ForShell, and the page host shows it in ManuscriptPageView.
//
// Save writes first, and memory changes only after the write succeeded: the
// store commits the candidate to the session's record, and then the working
// copy starts again from it (AcceptSaved). A failed save changes nothing in
// memory, and the edits stay unsaved on the page with the bar up (D1, the
// maintainer's answer to question 2). Nothing here writes a file: the write
// is the store's.
//
// It is the page's guard: before the page is left, ConfirmLeaveAsync asks
// the save question when something is unsaved, pending input included (3.3).
//
// While library work runs (the shell's LibraryBusy), input to the content
// stops by the same rule as during the page's own save (IsInputBlocked),
// Save and Copy Citation are off, and a manuscript asked for is read only
// once the work has ended (shell design 2.6 rule 4).
public sealed partial class ManuscriptEditorViewModel : ObservableObject, IPageGuard, IPage, ISavingPage
{
    // The page's title, the catalog's label (PageCatalog), which names the
    // page host whichever manuscript it shows.
    public const string PageTitle = "Manuscript";

    // The bar's hints (Form1.ManuscriptPage.vb:59-66).
    public const string EditedHint = "Save keeps them. Discard returns to the last saved version.";

    // While an editor is open whose text Save does not keep (HasUnkeptInput):
    // it stops Save until its own button or Cancel.
    public const string UnkeptHint = "Finish or cancel the open editor before you save. Discard returns to the last saved version.";

    // While a date typed on the page itself is no date (HasRefusedDate).
    public const string RefusedDateHint = "Correct the date before you save. Discard returns to the last saved version.";

    public const string SaveFailedHint = "Your last save did not finish. Save tries again.";

    // After a save has run for SavingHintDelay (2.5, step 7).
    public const string SavingHint = "Saving...";

    // The title's inline problem (EditManuscriptForm.vb:4537-4553; D4).
    public const string TitleField = "Title";

    public const string TitleRequired = "Please enter a manuscript title.";

    // The page's two states with nothing to edit: the record is gone
    // (Form1.ManuscriptPage.vb:154-162), or the author file cannot be read
    // (critique N7), followed by the reader's message.
    public const string MissingManuscript = "This manuscript is no longer in the library.";

    public const string UnreadableAuthorLibrary = "PaperRoute could not read the author library, so this manuscript cannot be edited.";

    // Form1.ManuscriptPage.vb:1183-1193.
    public const string Discarded = "Unsaved changes discarded.";

    // A discard whose fresh read of the author file failed, followed by the
    // reader's message.
    public const string DiscardKeptLibrary = "PaperRoute could not read the author library again, so the page keeps the one it read before.";

    // The status line after a save that went through, followed by the time
    // and any warning (Form1.ManuscriptPage.vb, SaveManuscriptPage).
    public const string SavedLocally = "Saved locally - ";

    // The header's texts (Form1.ManuscriptPage.vb:681-905, 1036-1073).
    public const string NoTargetJournal = "No target journal";

    public const string CopyCitationText = "Copy Citation";

    public const string CopyCitationHelp = "Copies the saved manuscript's citation, formatted as in Publication & CV Export.";

    public const string CitationCopied = "Citation copied.";

    public const string ClipboardBusy = "The clipboard is busy; try Copy Citation again.";

    public const string MoreActionsName = "More actions for this manuscript";

    // The More menu's three items (Form1.ManuscriptPage.vb:815-828), each off
    // until its build: Route Report (#433, build 18, REPORT: CanRouteReport and
    // the item's command are in Reports\ManuscriptEditorViewModel.RouteReport.cs),
    // Check for Publication (#422, build 7, PUBCHECK: CanCheckForPublication and
    // the item's command are in ManuscriptEditorViewModel.CheckForPublication.cs)
    // and Delete Manuscript (#423, X1).

    // == Delete Manuscript in the More menu (#423, build 8, CARDMENU): this line and the item's command ==
    // A saved record shows and the library may be written now; the command
    // and why it is off are in ManuscriptEditorViewModel.DeleteManuscript.cs.
    public bool CanDeleteManuscript => IsLoaded && !Copy.IsNew && Header is not null && WhyNoDelete.Length == 0;

    // The design's D13 shows no dead button: the More button shows only while
    // one of its items can act.
    public bool ShowsMoreActions => AnyMoreAction(CanRouteReport, CanCheckForPublication, CanDeleteManuscript);

    public static bool AnyMoreAction(bool routeReport, bool checkForPublication, bool deleteManuscript) =>
        routeReport || checkForPublication || deleteManuscript;

    public static readonly TimeSpan SavingHintDelay = TimeSpan.FromMilliseconds(200);

    private readonly IManuscriptStore _store;
    private readonly IInteractions _interactions;
    private readonly IDebouncer _savingTimer;

    // The shell's parts: null for a frame made without a shell (the frame's
    // own tests), which then never counts the library busy and has no Back.
    private readonly LibraryBusy? _busy;
    private readonly INavigator? _navigator;
    private readonly ShortcutNames _names;

    // The shell's session, whose kind names the read-only line (WhyReadOnly):
    // the store itself when the session is one, else the session it reads.
    private readonly ILibrarySession? _session;

    // The record the page shows, editable or not.
    private Guid? _shownId;

    // A manuscript asked for while library work ran: read once it has ended.
    private Guid? _waitingId;

    // The section the last request asked for.
    private string? _requestedSection;

    // IsLoaded's value.
    private bool _isLoaded;

    // The author file as the last read or save left it on disk, without the
    // page's own records: what a discard keeps when it cannot read the file.
    private string _libraryOnDisk = string.Empty;

    // This page's last save did not finish, and the edits it tried are still
    // unsaved here.
    private bool _lastSaveFailed;

    // A save has run for SavingHintDelay.
    private bool _savingShown;

    // The frame is loading, discarding or accepting a save: the sections are
    // attached afresh after it, so the copy's Changed does not refresh them.
    private bool _starting;

    // The held stage StageMessage speaks of.
    private PaperStage? _stageMessageFor;

    // The save question is showing, or its Yes is saving.
    private bool _asking;

    // This page's own write runs (steps 7 to 10 of Save).
    private bool _writing;

    // The frame listens to the store and the busy flag: from its making, and
    // then while it is shown (IPage.Hidden lets go).
    private bool _listening;

    // CanSave as CanSaveChanged last told it.
    private bool _canSaveSaid;

    // The bar's Save and Discard as their buttons were last told.
    private bool _barSaid;

    // The saved record's route text, for the meta line.
    private string _routeText = string.Empty;

    [ObservableProperty]
    private IManuscriptSection? _selectedSection;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsHeader))]
    [NotifyPropertyChangedFor(nameof(HeaderTitle))]
    [NotifyPropertyChangedFor(nameof(ShelfText))]
    [NotifyPropertyChangedFor(nameof(ShelfName))]
    [NotifyPropertyChangedFor(nameof(StageText))]
    [NotifyPropertyChangedFor(nameof(StageName))]
    [NotifyPropertyChangedFor(nameof(StageClass))]
    [NotifyPropertyChangedFor(nameof(MetaText))]
    [NotifyCanExecuteChangedFor(nameof(CopyCitationCommand), nameof(ViewRouteCommand))]
    private ManuscriptHeader? _header;

    [ObservableProperty]
    private bool _showsSaveBar;

    [ObservableProperty]
    private string _saveBarHint = EditedHint;

    // Save and Discard are told of its changes with library work's, once
    // (UpdateCanSave).
    [ObservableProperty]
    private bool _isSaving;

    // Input to the section content stops while a save writes or library
    // work runs, and no control is disabled, so focus does not move and no
    // lost-focus commit fires (2.5, step 7; Form1.LibraryWork.vb:86-104).
    // The view lays a panel over the content and handles its keys.
    [ObservableProperty]
    private bool _isInputBlocked;

    // Under the stage list: what a held stage needs first (D3).
    [ObservableProperty]
    private string _stageMessage = string.Empty;

    // Why nothing can be edited: MissingManuscript, or UnreadableAuthorLibrary
    // with its message; empty when the record is loaded.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoadProblem))]
    private string _loadProblem = string.Empty;

    // What stopped the last Save, each shown beside its field; empty after a
    // save that went on, a discard and a load.
    [ObservableProperty]
    private IReadOnlyList<FieldProblem> _problems = [];

    // savingTimer holds one pending action: the frame's own, or the pages'
    // debouncer of the shell (ShellServices.Debouncer), which only the page
    // shown uses; never the Board's search wait, which has its own.
    public ManuscriptEditorViewModel(IManuscriptStore store, IInteractions interactions, IPageInteractions pageInteractions, IDebouncer savingTimer, IEnumerable<IManuscriptSection> sections)
        : this(store, interactions, pageInteractions, savingTimer, _ => sections, busy: null, navigator: null, names: null, session: null)
    {
        ArgumentNullException.ThrowIfNull(sections);
    }

    private ManuscriptEditorViewModel(
        IManuscriptStore store,
        IInteractions interactions,
        IPageInteractions pageInteractions,
        IDebouncer savingTimer,
        Func<ManuscriptEditorViewModel, IEnumerable<IManuscriptSection>> sections,
        LibraryBusy? busy,
        INavigator? navigator,
        ShortcutNames? names,
        ILibrarySession? session)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(interactions);
        ArgumentNullException.ThrowIfNull(pageInteractions);
        ArgumentNullException.ThrowIfNull(savingTimer);
        ArgumentNullException.ThrowIfNull(sections);
        _store = store;
        _interactions = interactions;
        PageInteractions = pageInteractions;
        _savingTimer = savingTimer;
        _busy = busy;
        _navigator = navigator;
        _names = names ?? ShortcutNames.Pc;
        _session = session ?? store as ILibrarySession;
        Sections = [.. sections(this) ?? throw new ArgumentException("No sections.", nameof(sections))];
        _selectedSection = Sections.FirstOrDefault();
        Copy.Changed += OnCopyChanged;
        foreach (IManuscriptSection section in Sections)
        {
            section.PendingChanged += OnPendingChanged;
        }

        Listen();
        _canSaveSaid = CanSave;
        _barSaid = CanSaveOrDiscard();
    }

    // Raised when Save stops on problems, with the first: the view focuses
    // its field and the message is read (2.5, step 5).
    public event EventHandler<FieldProblem>? ProblemFocusRequested;

    public event EventHandler? CanSaveChanged;

    public WorkingCopy Copy { get; } = new();

    // The page's inline editors, one open at a time (PageEditors).
    public PageEditors Editors { get; } = new();

    // The tabs, in order. Only built sections are given (D13).
    public IReadOnlyList<IManuscriptSection> Sections { get; }

    // Who asks the save question: the view gives its window's
    // (ManuscriptPageView); until then, and with no window, the question is
    // answered Cancel, so nothing unsaved is lost.
    public IPageInteractions PageInteractions { get; set; }

    // Puts the citation on the clipboard: the view gives its window's. True
    // when the clipboard took it.
    public Func<string, Task<bool>>? CopyText { get; set; }

    public string Title => PageTitle;

    // Which manuscript opened: the keyboard lands on a tab, which is named
    // the same for every manuscript (#442).
    public string OpenedText => HeaderTitle.Length > 0 ? PageTitle + ": " + HeaderTitle
        : IsNewManuscript ? NewManuscriptTitle : Title;

    // The working copy holds the shown record and it can be edited. False
    // before the first Open and in the missing and error states; the view
    // switches between the editor and those states on it.
    public bool IsLoaded
    {
        get => _isLoaded;
        private set
        {
            if (SetProperty(ref _isLoaded, value))
            {
                CopyCitationCommand.NotifyCanExecuteChanged();
                ViewRouteCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool HasLoadProblem => LoadProblem.Length > 0;

    // Fields are read-only for a library that cannot be saved (a snapshot).
    public bool IsReadOnly => !_store.CanSave;

    // The one line every section shows on a control that writes and is off
    // because the library cannot be saved (the read-only rule, LibraryWrites):
    // ReadOnlyLine (a snapshot; a person's own library saves since the Preview);
    // empty when the library can be saved.
    public string WhyReadOnly =>
        !IsReadOnly ? string.Empty
        : _session is { } session && LibraryWrites.WhyReadOnly(session) is { Length: > 0 } line ? line
        : LibraryWrites.ReadOnlyLine;

    // Something on the page is unsaved: the working copy, or text in a
    // section that is not in it yet (critique M4). Recomputed whenever it is
    // read, never taken from the bar.
    public bool HasUnsavedWork => IsLoaded && (Copy.HasUnsavedChanges() || Sections.Any(section => section.HasPendingInput()) || FramePending());

    // Library work runs (the shell's flag); never for a frame with no shell.
    public bool IsLibraryBusy => _busy?.IsLibraryBusy ?? false;

    // Save from the shell (Ctrl+S): a record is loaded, no save writes, the
    // library can be saved and no library work runs.
    public bool CanSave => IsLoaded && !IsSaving && _store.CanSave && !IsLibraryBusy;

    // The header (Form1.ManuscriptPage.vb:1050-1073): shown while a record
    // the library holds is shown, editable or not.
    public bool ShowsHeader => Header is not null;

    public string HeaderTitle => Header?.Title ?? string.Empty;

    // "/  Pipeline", read as "Pipeline".
    public string ShelfText => Header is not null ? "/  " + ShelfName : string.Empty;

    public string ShelfName => Header is { } header ? BoardRules.ShelfName(header.Location) : string.Empty;

    // The stage pill: the stage in upper case, read as "Stage: Under Review".
    public string StageText => Header is { } header ? BoardRules.FormatStage(header.Stage).ToUpperInvariant() : string.Empty;

    public string StageName => Header is { } header ? "Stage: " + BoardRules.FormatStage(header.Stage) : string.Empty;

    // The pill's class, as a card's (Pill.axaml).
    public string StageClass => Header is { } header ? StageClassOf(header.Stage) : string.Empty;

    // The target journal, or "No target journal", and the route's text.
    public string MetaText => Header is { } header
        ? string.Join("  " + '·' + "  ", string.IsNullOrWhiteSpace(header.TargetJournal) ? NoTargetJournal : header.TargetJournal, _routeText)
        : string.Empty;

    // The breadcrumb: "← Board", named "Back to Board (Alt+Left)".
    public string BackText => "← " + OriginLabel;

    public string BackName => "Back to " + OriginLabel + " (" + _names.Back + ")";

    public string SaveName => "Save manuscript (" + _names.Save + ")";

    public string SaveKey => _names.Save;

    private string OriginLabel => PageCatalog.Standard.Find(_navigator?.Origin ?? PageKey.Board).Label;

    // The shell's page (V1a): over the session's store when the session is
    // one (DiskLibrarySession), else over a reader that saves nothing (the
    // tests' library in memory), with the pages' debouncer, the shell's busy
    // flag, and the sections of ManuscriptSections.
    public static ManuscriptEditorViewModel ForShell(ShellServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        IManuscriptStore store = services.Session as IManuscriptStore ?? new SessionReader(services.Session);
        return new ManuscriptEditorViewModel(
            store,
            services.Interactions,
            NoWindow.Instance,
            services.Debouncer,
            ManuscriptSections.For,
            services.Busy,
            services.Navigator,
            services.ShortcutNames,
            services.Session);
    }

    // Each visit (IPage): the manuscript asked for, at the section asked
    // for. While library work runs nothing is read: the page shows nothing
    // until the work has ended, and then the manuscript asked for.
    public void Shown(PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        Listen();
        _requestedSection = request.Section;
        NoteNewRequest(request); // NEWMS (#425): a new manuscript's request
        ShowLookups(); // FINDDOI (#422, build 7): a lookup's panel is told its page shows
        UpdateInputBlocked();
        OnPropertyChanged(nameof(BackText));
        OnPropertyChanged(nameof(BackName));
        if (IsLibraryBusy && !(_shownId == request.ManuscriptId && HasUnsavedWork))
        {
            Abandon();
            _waitingId = request.ManuscriptId;
            return;
        }

        _waitingId = null;
        Open(request.ManuscriptId);
        SelectRequestedSection();
    }

    // Every allowed leave (IPage): the frame lets go of the store and the
    // busy flag, and its saving wait stops.
    public void Hidden()
    {
        if (!IsSaving)
        {
            _savingTimer.Stop();
        }

        if (!_listening)
        {
            return;
        }

        _listening = false;
        CloseRouteReport(); // REPORT (#433, build 18): no report of this visit stays open
        IsRouteOpenedHere = false; // SMALLGAPS (#435, build 20): a page left has no Route to close
        StopPacket(); // PACKETCHECK (#428, build 13): no packet's file is read for a page left
        HideLookups(); // FINDDOI (#422, build 7): a lookup's panel is told its page is away
        _store.SaveStateChanged -= OnSaveStateChanged;
        _store.LibraryChanged -= OnLibraryChanged;
        if (_busy is not null)
        {
            _busy.PropertyChanged -= OnBusyChanged;
        }
    }

    // Before any leave (IPage): the save question (ConfirmLeaveAsync). While
    // library work runs nothing can be saved, so a page with unsaved work
    // stays and one without may be left, with no question.
    public ValueTask<bool> CanLeaveAsync()
    {
        if (!IsSaving && !_asking && IsLibraryBusy)
        {
            return ValueTask.FromResult(!HasUnsavedWork);
        }

        if (IsReadingPacket)
        {
            return new ValueTask<bool>(StopPacketAndLeaveAsync()); // PACKETCHECK (#428, build 13)
        }

        return new ValueTask<bool>(ConfirmLeaveAsync(LeaveKind.Leave));
    }

    Task ISavingPage.SaveAsync() => SaveAsync();

    // Shows a record: a clone of the session's own, with a fresh read of the
    // author file. False, with the page's state saying why, when the record
    // is gone or the author file cannot be read; the header still shows a
    // record that exists, so the page can be left. False too, changing
    // nothing, while a save writes (the shell refuses page changes then), so
    // a false result with LoadProblem empty is not a load problem. Asking
    // about unsaved work on the record left is the guard's, before this.
    //
    // The record shown, opened again with unsaved work (at another section
    // or waypoint), is kept as it is, edits and pending input included, as
    // today (Form1.ManuscriptPage.vb:106-119). With nothing unsaved it is
    // read again: every way off the page passes the guard, which saves or
    // drops unsaved work, so a page that was left has none, and a record
    // changed elsewhere meanwhile is never shown stale.
    public bool Open(Guid id)
    {
        if (IsSaving)
        {
            return false;
        }

        if (_shownId == id && HasUnsavedWork)
        {
            return true;
        }

        if (IsNewRequest(id))
        {
            return OpenNew(id); // NEWMS (#425): a new manuscript the library does not hold yet
        }

        _shownId = id;
        foreach (IManuscriptSection section in Sections)
        {
            section.ClearPending();
        }

        Manuscript? found = _store.Find(id);
        ShowHeader(found);
        if (found is not { } saved)
        {
            ShowProblem(MissingManuscript);
            return false;
        }

        AuthorLibraryData library;
        try
        {
            library = _store.ReadAuthorLibrary();
        }
        catch (InvalidDataException ex)
        {
            ShowProblem($"{UnreadableAuthorLibrary} {ex.Message}");
            return false;
        }

        _libraryOnDisk = JsonSerializer.Serialize(library);
        LoadProblem = string.Empty;
        Restart(() => Copy.Load(saved, library, TakeDraftFor(id))); // DRAFTS (#424): a waiting draft is offered first
        return true;
    }

    // Shows the section with this key (IManuscriptSection.Key), as a request
    // that names it does (PageRequest.Section), for a section that asks for
    // another to be shown, or for itself: true when the page has it. Nothing
    // is read or saved; the record and its unsaved work stay as they are.
    public bool ShowSection(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        IManuscriptSection? asked = Sections.FirstOrDefault(section => string.Equals(section.Key, key, StringComparison.Ordinal));
        if (asked is null)
        {
            return false;
        }

        _requestedSection = key;
        SelectedSection = asked;
        return true;
    }

    // Members of an item that must live in this file go under its line;
    // everything else in its own partial file (ManuscriptEditorViewModel.Sections.cs).

    // == Recovery drafts (#424, build 9, DRAFTS) ==
    // The page as a draft source (IDraftSource), its offer before every load
    // (Open's line, TakeDraftFor) and its two ends are in
    // Recovery/ManuscriptEditorViewModel.Drafts.cs.

    // == Submissions (#427, build 12, SUBMISSIONS) ==

    // == Route: a waypoint's section, else the Overview (#429, build 14, ROUTE) ==
    // ShowWaypointAsync, RouteRecord and RouteToday are in Route/ManuscriptEditorViewModel.Route.cs.

    // == New manuscript: Add opens the page in a new state (#425, build 10, NEWMS) ==
    // OpenNew, IsNewManuscript and the rest are in NewManuscript/ManuscriptEditorViewModel.NewManuscript.cs.

    // Save (2.5), from the bar, Ctrl+S and the guard's Yes. True when
    // nothing is left to save; false when the edits stay unsaved.
    public async Task<bool> SaveAsync()
    {
        // 1. No record loaded.
        if (!IsLoaded)
        {
            return true;
        }

        // A second Save while one writes.
        if (IsSaving)
        {
            return false;
        }

        // 2. Refused silently while library work runs, and for a snapshot
        // (Form1.ManuscriptPage.vb:1150-1155): the edits stay.
        if (_store.IsBusy || IsLibraryBusy)
        {
            return false;
        }

        if (!_store.CanSave)
        {
            SayWhatASnapshotHolds();
            return false;
        }

        // 3. Complete pending input joins the copy, and complete expanded
        // editors close (D10; the design's rule 2).
        Copy.Edit(working =>
        {
            foreach (IManuscriptSection section in Sections)
            {
                section.ApplyPending(working, PendingUse.Save);
            }
        });

        // 4. Nothing unsaved: write nothing (D5), unless the library's last
        // save failed; then Save tries again.
        if (!HasUnsavedWork)
        {
            Problems = [];
            return !_store.LastLibrarySaveFailed ||
                await WriteAsync(() => _store.RetryLibrarySaveAsync(CancellationToken.None), candidate: null);
        }

        // 5. Inline problems stop Save before anything is built.
        List<FieldProblem> found = [];
        if (ManuscriptRules.IsTitleMissing(Copy.Working.Title))
        {
            found.Add(new FieldProblem(TitleField, TitleRequired));
        }

        foreach (IManuscriptSection section in Sections)
        {
            found.AddRange(section.Problems());
        }

        FrameProblems(found);

        Problems = found;
        if (found.Count > 0)
        {
            ProblemFocusRequested?.Invoke(this, found[0]);
            return false;
        }

        // 6. The candidate, dated by the core's clock (D9). A held stage
        // that needs a step stops here and stays held (D3), in today's words
        // (EditManuscriptForm.vb:4473-4483).
        SaveAttempt attempt = Copy.BuildCandidate(CoreClock.Now);
        if (!attempt.IsReady)
        {
            if (attempt.Refusal == SaveRefusal.NeedsStep)
            {
                _stageMessageFor = Copy.HeldStage;
                StageMessage = $"PaperRoute did not find {attempt.Requirement}, so the current stage was not changed.";
                HeldStageStoppedSave(attempt);
            }

            return false;
        }

        _stageMessageFor = null;
        StageMessage = string.Empty;
        Manuscript candidate = attempt.Candidate;
        if (Copy.IsNew)
        {
            return await CreateAsync(candidate); // NEWMS (#425): Save creates the record
        }

        return await WriteAsync(() => _store.SaveManuscriptAsync(candidate, Copy.Delta, CancellationToken.None), candidate);
    }

    // Save on a library that cannot be saved, with typed text still open:
    // Export Markdown... stays on there, whose text goes to a file of its
    // own, so the page says what to do with it instead of doing nothing.
    private void SayWhatASnapshotHolds()
    {
        List<FieldProblem> open = [.. Sections.SelectMany(section => section.Problems())];
        if (open.Count > 0)
        {
            Problems = open;
            ProblemFocusRequested?.Invoke(this, open[0]);
        }
    }

    // Back to the saved record and a fresh read of the author file, with no
    // question (Form1.ManuscriptPage.vb:1183-1193): the edits, the held
    // stage, the page's own records and pending input go. The library's
    // failed-save flag is left as it is. When the author file cannot be read
    // now, the library read before is kept and the notice says so. Refused
    // while library work runs, which may be writing the record and the
    // author file it reads (today the window is disabled then,
    // Form1.LibraryWork.vb:86-90).
    [RelayCommand(CanExecute = nameof(CanSaveOrDiscard))]
    public void Discard()
    {
        if (!IsLoaded || !CanSaveOrDiscard() || _shownId is not Guid id)
        {
            return;
        }

        if (Copy.IsNew)
        {
            DiscardNew(id); // NEWMS (#425): back to an empty new page, nothing written
            return;
        }

        foreach (IManuscriptSection section in Sections)
        {
            section.ClearPending();
        }

        if (_store.Find(id) is not { } saved)
        {
            ShowHeader(null);
            ShowProblem(MissingManuscript);
            return;
        }

        string notice = Discarded;
        AuthorLibraryData library;
        try
        {
            library = _store.ReadAuthorLibrary();
            _libraryOnDisk = JsonSerializer.Serialize(library);
        }
        catch (InvalidDataException ex)
        {
            library = JsonSerializer.Deserialize<AuthorLibraryData>(_libraryOnDisk) ?? new AuthorLibraryData();
            notice = $"{Discarded} {DiscardKeptLibrary} {ex.Message}";
        }

        ShowHeader(saved);
        Restart(() => Copy.Discard(saved, library));
        _interactions.Notice(notice);
        FrameDiscarded(id);
    }

    // The save question on leaving (3.3, Form1.ManuscriptPage.vb:1261-1291),
    // asked only when something is unsaved, pending input included; a
    // failed library save alone does not ask. It names the saved title, or
    // "this manuscript" when the library no longer holds the record. Yes
    // saves and goes on only if the save went through; No to a leave drops
    // the working copy and goes on; No to a backup goes on and keeps the
    // page as it is, edits included, because the backup takes the last saved
    // version and the page is not left (Form1.vb:4134-4136); Cancel stays.
    // One question at a time: a second leave
    // while it shows, or while its Yes saves, stays at once. While a save
    // writes, the page is not left and nothing is asked; a save started
    // while the question shows (Ctrl+S reaches the page) makes its No stay.
    public async Task<bool> ConfirmLeaveAsync(LeaveKind kind)
    {
        if (IsSaving || _asking)
        {
            return false;
        }

        if (!HasUnsavedWork)
        {
            return true;
        }

        _asking = true;
        try
        {
            string title = (_shownId is Guid id ? _store.Find(id)?.Title : null) ?? LeaveQuestion.UnnamedTitle;
            switch (await PageInteractions.AskToSaveAsync(title, kind.Hint()))
            {
                case SaveChoice.Yes:
                    return await SaveAsync();

                case SaveChoice.No:
                    if (IsSaving)
                    {
                        return false;
                    }

                    if (kind == LeaveKind.Leave && _shownId is Guid left)
                    {
                        Abandon();
                        FrameDiscarded(left);
                    }
                    else if (kind == LeaveKind.Leave)
                    {
                        Abandon();
                    }

                    return true;

                default:
                    return false;
            }
        }
        finally
        {
            _asking = false;
        }
    }

    // After No to a leave, or a Delete: the working copy and pending input
    // go, nothing is written, and the page shows no record until it is
    // opened again. The library's failed-save flag is left as it is.
    // Refused while a save writes, when the copy is frozen.
    public void Abandon()
    {
        if (IsSaving)
        {
            return;
        }

        foreach (IManuscriptSection section in Sections)
        {
            section.ClearPending();
        }

        _shownId = null;
        ShowHeader(null);
        _lastSaveFailed = false;
        _stageMessageFor = null;
        StageMessage = string.Empty;
        Problems = [];
        LoadProblem = string.Empty;
        IsLoaded = false;
        Recompute();
    }

    [RelayCommand(CanExecute = nameof(CanSaveOrDiscard))]
    private Task Save() => SaveAsync();

    // The bar's Save and Discard: off while a save writes or library work
    // runs, as today's disabled window (Form1.LibraryWork.vb:86-90).
    private bool CanSaveOrDiscard() => !IsSaving && !IsLibraryBusy && !_store.IsBusy;

    // Back to the page the manuscript was opened from (the breadcrumb).
    [RelayCommand]
    private Task GoBack() => _navigator?.GoBackAsync() ?? Task.CompletedTask;

    // The saved record's citation, as Publication & CV Export formats it
    // (Form1.ManuscriptPage.vb:1031-1046), with the library the page read.
    [RelayCommand(CanExecute = nameof(CanCopyCitation))]
    private async Task CopyCitation()
    {
        if (_shownId is not Guid id || IsLibraryBusy || _store.Find(id) is not { } saved || CopyText is not { } copy)
        {
            return;
        }

        string citation = PublicationExportService.FormatCitation(saved, Copy.Library);
        _interactions.Notice(await copy(citation) ? CitationCopied : ClipboardBusy);
    }

    private bool CanCopyCitation() => IsLoaded && Header is not null && !IsLibraryBusy;

    // Steps 7 to 10 of Save, for a candidate or a retry of the library's
    // save (candidate null).
    private async Task<bool> WriteAsync(Func<Task<ManuscriptSaveResult>> write, Manuscript? candidate)
    {
        // 7. Input stops first, then the copy refuses edits.
        _writing = true;
        UpdateInputBlocked();
        try
        {
            ManuscriptSaveResult result;
            using (Copy.Freeze())
            {
                IsSaving = true;
                UpdateCanSave();
                _savingTimer.Restart(SavingHintDelay, ShowSaving);

                // 8.
                result = await write();

                // 9. Saved: the store has committed the candidate to the
                // session's record; the copy starts again from it, inside
                // the freeze, and every section is attached afresh.
                if (result.Outcome == ManuscriptSaveOutcome.Saved && candidate is not null)
                {
                    Restart(() => Copy.AcceptSaved(candidate));
                }
            }

            // == The page save's lines: "Saved locally - h:mm tt" and "PaperRoute could not save your data" (#422, build 7, SAVEEND) ==
            switch (result.Outcome)
            {
                case ManuscriptSaveOutcome.Saved:
                    _lastSaveFailed = false;
                    _libraryOnDisk = JsonSerializer.Serialize(Copy.Library);
                    RefreshHeader();
                    _interactions.Notice(LibrarySaveReport.SavedLocally(CoreClock.Now, result.Warning));
                    if (candidate is not null)
                    {
                        FrameSaved(candidate.Id);
                    }

                    return true;

                case ManuscriptSaveOutcome.Failed:
                    // The edits stay unsaved here (D1). When the author file
                    // was written first, the page's records are on disk and
                    // the next save has none to add. MarkWritten raises no
                    // Changed, so the bar is recomputed below.
                    _lastSaveFailed = true;
                    if (result.AuthorLibraryWritten)
                    {
                        Copy.Delta.MarkWritten();
                        _libraryOnDisk = JsonSerializer.Serialize(Copy.Library);
                    }

                    // Today's failure box as one line (map row 26): its first
                    // line's words, then the message (Form1.vb:1647-1656).
                    _interactions.Notice(LibrarySaveReport.CouldNotSave(result.Message));
                    return false;

                default:
                    return false;
            }
        }
        finally
        {
            // 10. Focus going back is the view's.
            _savingTimer.Stop();
            _savingShown = false;
            _writing = false;
            IsSaving = false;
            UpdateInputBlocked();
            Recompute();
        }
    }

    private void ShowSaving()
    {
        if (IsSaving)
        {
            _savingShown = true;
            Recompute();
        }
    }

    // Loads, discards or accepts a save, then attaches every section to the
    // record as it now is (the design's rule 2).
    private void Restart(Action change)
    {
        _starting = true;
        try
        {
            change();
        }
        finally
        {
            _starting = false;
        }

        IsLoaded = true;
        _lastSaveFailed = false;
        _stageMessageFor = null;
        StageMessage = string.Empty;
        Problems = [];
        foreach (IManuscriptSection section in Sections)
        {
            section.Attach(Copy);
        }

        Recompute();
    }

    private void ShowProblem(string problem)
    {
        _lastSaveFailed = false;
        _stageMessageFor = null;
        StageMessage = string.Empty;
        Problems = [];

        // The problem first, so a view that switches on IsLoaded finds it.
        LoadProblem = problem;
        IsLoaded = false;
        Recompute();
    }

    private void RefreshHeader()
    {
        if (_shownId is Guid id && _store.Find(id) is { } saved)
        {
            ShowHeader(saved);
        }
    }

    // The header from the saved record, or none; the meta line's route text
    // is read with it.
    private void ShowHeader(Manuscript? saved)
    {
        string route = saved is null ? string.Empty : RouteSummaryService.Describe(saved).Text ?? string.Empty;
        bool routeChanged = !string.Equals(route, _routeText, StringComparison.Ordinal);
        _routeText = route;
        Header = saved is null ? null : ManuscriptHeader.Of(saved);
        if (routeChanged)
        {
            OnPropertyChanged(nameof(MetaText));
        }
    }

    private void SelectRequestedSection()
    {
        IManuscriptSection? asked = _requestedSection is { Length: > 0 } key
            ? Sections.FirstOrDefault(section => string.Equals(section.Key, key, StringComparison.Ordinal))
            : null;
        SelectedSection = asked ?? SelectedSection ?? Sections.FirstOrDefault();
    }

    // The bar: shown while something is unsaved or the library's last save
    // failed (Form1.ManuscriptPage.vb:1117-1134), recomputed on every change
    // instead of on today's timer.
    private void Recompute()
    {
        bool unsaved = HasUnsavedWork;
        ShowsSaveBar = IsLoaded && (unsaved || _store.LastLibrarySaveFailed);
        SaveBarHint = _savingShown ? SavingHint
            : Sections.Any(section => section.HasUnkeptInput()) ? UnkeptHint
            : Sections.Any(section => section.HasRefusedDate()) ? RefusedDateHint
            : _lastSaveFailed || (_store.LastLibrarySaveFailed && !unsaved) ? SaveFailedHint
            : EditedHint;
        UpdateCanSave();
    }

    // The one rule of input blocking: this page's write, or library work.
    private void UpdateInputBlocked() => IsInputBlocked = _writing || IsLibraryBusy;

    private void UpdateCanSave()
    {
        bool now = CanSave;
        if (now != _canSaveSaid)
        {
            _canSaveSaid = now;
            CanSaveChanged?.Invoke(this, EventArgs.Empty);
        }

        bool bar = CanSaveOrDiscard();
        if (bar != _barSaid)
        {
            _barSaid = bar;
            SaveCommand.NotifyCanExecuteChanged();
            DiscardCommand.NotifyCanExecuteChanged();
        }

        RefreshCheckForPublication(); // PUBCHECK (#422, build 7): Check for Publication... in the More menu
        RefreshRouteReport(); // REPORT (#433, build 18): Route Report... in the More menu
        RefreshDeleteManuscript();
    }

    private void Listen()
    {
        if (_listening)
        {
            return;
        }

        _listening = true;
        _store.SaveStateChanged += OnSaveStateChanged;
        _store.LibraryChanged += OnLibraryChanged;
        if (_busy is not null)
        {
            _busy.PropertyChanged += OnBusyChanged;
        }
    }

    private void OnCopyChanged(object? sender, EventArgs e)
    {
        if (!_starting)
        {
            foreach (IManuscriptSection section in Sections)
            {
                section.Refresh();
            }

            FrameRefresh();
        }

        if (_stageMessageFor is not null && Copy.HeldStage != _stageMessageFor)
        {
            _stageMessageFor = null;
            StageMessage = string.Empty;
        }

        Recompute();
    }

    private void OnPendingChanged(object? sender, EventArgs e) => Recompute();

    private void OnSaveStateChanged(object? sender, EventArgs e) => Recompute();

    // The library changed elsewhere, or a save or load ended: the header
    // follows the saved record; a record gone with nothing unsaved shows the
    // missing state; a manuscript asked for during library work is read now.
    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        UpdateInputBlocked();
        if (IsSaving || IsLibraryBusy)
        {
            RefreshHeader();
            return;
        }

        if (_waitingId is Guid waiting)
        {
            OpenWaiting(waiting);
            return;
        }

        if (_shownId is Guid id && IsLoaded && !HasUnsavedWork && !Copy.IsNew /* NEWMS (#425) */ && _store.Find(id) is null)
        {
            ShowHeader(null);
            ShowProblem(MissingManuscript);
            return;
        }

        RefreshHeader();
    }

    private void OnBusyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LibraryBusy.IsLibraryBusy))
        {
            return;
        }

        OnPropertyChanged(nameof(IsLibraryBusy));
        UpdateInputBlocked();
        UpdateCanSave();
        CopyCitationCommand.NotifyCanExecuteChanged();
        ViewRouteCommand.NotifyCanExecuteChanged();
        if (!IsLibraryBusy && !IsSaving && _waitingId is Guid waiting)
        {
            OpenWaiting(waiting);
        }
    }

    private void OpenWaiting(Guid id)
    {
        _waitingId = null;
        Open(id);
        SelectRequestedSection();
    }

    private static string StageClassOf(PaperStage stage) => stage switch
    {
        PaperStage.Idea => "stage-idea",
        PaperStage.Draft => "stage-draft",
        PaperStage.Submitted => "stage-submitted",
        PaperStage.UnderReview => "stage-under-review",
        PaperStage.Revision => "stage-revision",
        PaperStage.Accepted => "stage-accepted",
        PaperStage.InPress => "stage-in-press",
        PaperStage.Published => "stage-published",
        _ => "stage-idea",
    };

    // The question with no window to ask in: Cancel, so the page stays and
    // nothing unsaved is lost. The view gives its own (ManuscriptPageView).
    private sealed class NoWindow : IPageInteractions
    {
        public static NoWindow Instance { get; } = new();

        public Task<SaveChoice> AskToSaveAsync(string title, string hint) => Task.FromResult(SaveChoice.Cancel);
    }

    // The store over a session that is not one (the tests' library in
    // memory): reads the session's records and author library, follows its
    // events, and saves nothing, as a snapshot.
    private sealed class SessionReader(ILibrarySession session) : IManuscriptStore
    {
        public IReadOnlyList<Manuscript> Manuscripts => session.Manuscripts;

        public bool CanSave => false;

        public bool IsBusy => session.IsWorking;

        public bool LastLibrarySaveFailed => session.SaveFailed;

        public event EventHandler? SaveStateChanged
        {
            add => session.StateChanged += value;
            remove => session.StateChanged -= value;
        }

        public event EventHandler? LibraryChanged
        {
            add => session.LibraryChanged += value;
            remove => session.LibraryChanged -= value;
        }

        public Manuscript? Find(Guid id) => session.Manuscripts.FirstOrDefault(manuscript => manuscript is not null && manuscript.Id == id);

        public AuthorLibraryData ReadAuthorLibrary() =>
            session.AuthorLibrary is { } library
                ? JsonSerializer.Deserialize<AuthorLibraryData>(JsonSerializer.Serialize(library)) ?? new AuthorLibraryData()
                : new AuthorLibraryData();

        public Task<ManuscriptSaveResult> SaveManuscriptAsync(Manuscript candidate, LibraryChanges delta, CancellationToken cancel) =>
            Task.FromResult(ManuscriptSaveResult.Refused);

        public Task<ManuscriptSaveResult> RetryLibrarySaveAsync(CancellationToken cancel) => Task.FromResult(ManuscriptSaveResult.Refused);

        public Task<ManuscriptSaveResult> DeleteManuscriptAsync(Guid id, CancellationToken cancel) => Task.FromResult(ManuscriptSaveResult.Refused);
    }
}
