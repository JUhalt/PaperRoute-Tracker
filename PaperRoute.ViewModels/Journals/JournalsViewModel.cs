using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Journals;

// The Journals page (#431): today's Journal Library window
// (JournalLibraryForm.vb), the page the rail opens (Form1.Shell.vb:1084-
// 1180), with today's Edit journal window's Journal tab (JournalEditForm.vb:
// 78-345) as a panel beside the list instead of a dialog over it.
//
// What it keeps: the words, the list's order, the fields in their order,
// Save's checks in their order and words (JournalRules), the record Save
// writes, Delete's in-use rule and its Yes/No confirmation (default No), and
// a change whose save did not go through taken back, as today's
// SaveAndRefresh reads the file again (:754-797). What changes: one Save per
// journal (#161 question 4's default) where today's window saved each
// change as it was made; while the panel holds unsaved edits the list, the
// search, Add Journal and Delete are off, as today's modal dialog held the
// window, and leaving the page offers Save or Discard; the in-use note is a
// line in the window, not a box; Open Homepage and Open Portal are off with
// their reason when there is no address. The journal's Readiness Checklist
// and Facts and Metrics (JOURNALROWS) are rows under the fields, a working
// copy saved by the same Save (RequirementsEditor, MetricsEditor); Look Up
// Facts is the page's Stage panel (JournalsViewModel.LookUpFacts.cs).
public sealed partial class JournalsViewModel : ObservableObject, IPage, ISavingPage
{
    // The page's title (its catalog row), its line (Form1.Shell.vb:1088-
    // 1094, saved per journal now), and the window's intro (:162-168).
    public const string PageTitle = "Journals";
    public const string Description = "Your reusable journal records and their submission checklists. Each journal's changes are saved when you choose Save.";
    public const string Intro = "Store reusable journal metadata, homepages, and submission portals here. PaperRoute stores links only — never publisher passwords or credentials.";

    // The list's words: today's empty hint (EmptyHint, :278-283), and the
    // search's, as the Journal Library chooser words it.
    public const string EmptyHint = "No journals yet. Add Journal records a journal's homepage, submission portal, notes, and checklist once, for every manuscript.";
    public const string NoMatch = "No journals match the search.";
    public const string SearchName = "Search journals";
    public const string SearchPlaceholder = "Search journals...";
    public const string ListName = "Journals";

    // The panel with nothing in it (factsCard.ShowNothing, :384-387).
    public const string NothingInLibrary = "Add a journal to keep its links, checklist, and facts in one place.";
    public const string NothingSelected = "Select a journal to see its facts, links, and metrics.";

    // The panel's headings: today's window titles (JournalEditForm.vb:67).
    public const string AddHeading = "Add Journal";
    public const string EditHeading = "Edit Journal";

    // Delete (DeleteSelected, :515-575).
    public const string InUseText = "This journal is currently linked to at least one manuscript or submission. Remove those links before deleting the reusable journal record.";
    public const string DeleteCaption = "Delete Journal";
    public const string YesChoice = "_Yes";
    public const string NoChoice = "_No";

    // The links (OpenUrl, :604-652), and the Overview's words when the
    // system does not open one.
    public const string NoHomepage = "This journal does not have a homepage URL saved.";
    public const string NoPortal = "This journal does not have a submission portal URL saved.";
    public const string UnsafeLink = "Only valid http:// and https:// links can be opened.";
    public const string CouldNotOpenLink = "PaperRoute could not open the link.";

    // The journal's other links (JournalFactsCard.vb:157-164), each shown
    // only when the journal has it, in the words the core's hints use
    // (JournalFactsService.HintFor).
    public const string LinksName = "The journal's links";
    public const string AimsScopeLink = "Open aims and scope";
    public const string InstructionsLink = "Open author instructions";
    public const string BoardLink = "Open editorial board";
    public const string SharingLink = "Open sharing policy (Open Policy Finder)";

    // An author library the load could not read is never written over.
    public const string UnreadableLine = "PaperRoute could not read the journal library, so journals cannot be changed here.";

    // What the panel says beside Save and Cancel while something is unsaved.
    public const string UnsavedChangesLine = "Unsaved changes. Save keeps them.";
    public const string UnsavedNewLine = "Unsaved changes. Save adds the journal.";

    // The notice a leave with unsaved changes shows, and its two buttons.
    public const string UnsavedNoticeKey = "Journals.Unsaved";
    public const string UnsavedNotice = "Your changes to this journal are not saved. Save them, or discard them, before you leave Journals.";
    public const string UnsavedEscNotice = "Your changes to this journal are not saved. Save them, or discard them.";
    public const string SaveActionLabel = "Save";
    public const string DiscardActionLabel = "Discard";

    private readonly ShellServices _services;
    private readonly List<JournalRecord> _found = [];

    private bool _listening;
    private bool _unsavedShown;
    private bool _fillWhenFree;
    private bool _filling;
    private bool _canSave;
    private Guid? _selectedId;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private JournalRow? _selectedRow;

    // The panel shows a new journal's fields.
    [ObservableProperty]
    private bool _isAdding;

    // A save or a delete of this page's runs.
    [ObservableProperty]
    private bool _isSaving;

    // What the page says under the links, and why a link is off.
    [ObservableProperty]
    private string _linkMessage = string.Empty;

    public JournalsViewModel(ShellServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
        Editor.PropertyChanged += OnEditorChanged;
        Editor.Requirements.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(RequirementsEditor.Open))
            {
                ReadReadInstructions();
            }
        };
        Editor.Requirements.Ask = question => services.Interactions.Dialogs.AskAsync(question);
        Editor.Metrics.Open = LaunchAsync;
        SaveToolTip = "Save the journal (" + services.ShortcutNames.Save + ")";
        CreateLookUpFacts();
    }

    // Raised when Save stopped on a field (JournalRules' field names): the
    // view gives that box the keyboard, as today's Save focuses it.
    public event EventHandler<string>? ProblemShown;

    // Raised when Add Journal opened an empty panel: the view puts the
    // keyboard in its first box.
    public event EventHandler? AddStarted;

    // Cancel is about to drop the panel's edits: the rows are built anew, or
    // the panel closes, and the view keeps the keyboard on the page.
    public event EventHandler? EditDropping;

    public event EventHandler? CanSaveChanged;

    public string Title => PageTitle;

    public ObservableCollection<JournalRow> Rows { get; } = [];

    public JournalEditor Editor { get; } = new();

    // The selected journal's saved links beside its homepage and its portal.
    // The same list stays while they are the same, so a link that has the
    // keyboard keeps it.
    public IReadOnlyList<JournalLink> MoreLinks { get; private set; } = [];

    public bool HasMoreLinks => MoreLinks.Count > 0;

    public string SaveToolTip { get; }

    // Opens the journal's links; the view gives its window's launcher.
    public IPlatformActions? Platform { get; set; }

    public bool IsReadable => _services.Session.AuthorLibrary is not null;

    public int JournalCount => _services.Session.AuthorLibrary?.Journals?.Count ?? 0;

    public string CountLine => JournalRules.CountLine(JournalCount);

    // The line over the list when it shows no row.
    public string ListLine =>
        Rows.Count > 0 ? string.Empty
        : JournalCount == 0 ? EmptyHint
        : NoMatch;

    public bool HasListLine => ListLine.Length > 0;

    // Why nothing can be changed now: an unreadable library, a library
    // that cannot be saved, or library work running.
    public string WhyNotLine => !IsReadable ? UnreadableLine : LibraryWrites.WhyNotNow(_services);

    public bool HasWhyNotLine => WhyNotLine.Length > 0;

    public bool MayChange => IsReadable && LibraryWrites.MayWriteNow(_services) && !IsSaving;

    // The list, the search and Add Journal take input: not while the panel
    // holds unsaved edits, while a save runs, or while Look Up Facts is open
    // (JOURNALFACTS: today's dialog held the window).
    public bool IsListEnabled => !Editor.IsEdited && !IsSaving && !Stage.IsOpen;

    // The panel shows fields: a new journal, or the one selected.
    public bool IsDetailOpen => IsAdding || Selected() is not null;

    // Beside the panel's Save and Cancel while something is not saved, a
    // requirement or a metric kept with Enter included: the manuscript
    // page's bar, in this page's own words.
    public string UnsavedLine => !IsDetailOpen || !Editor.IsEdited ? string.Empty : IsAdding ? UnsavedNewLine : UnsavedChangesLine;

    public bool HasUnsavedLine => UnsavedLine.Length > 0;

    public string NothingLine => IsDetailOpen ? string.Empty : JournalCount == 0 ? NothingInLibrary : NothingSelected;

    public string DetailHeading => IsAdding ? AddHeading : EditHeading;

    // Today's facts card's first line (:393-413): "Target of N manuscripts"
    // and the person's own history with the journal.
    public string UsageLine
    {
        get
        {
            if (IsAdding || Selected() is not { } journal)
            {
                return string.Empty;
            }

            IReadOnlyList<Manuscript> manuscripts = _services.Session.Manuscripts;
            JournalHistory? history = RouteAnalyticsService.ForLibrary(manuscripts, _services.Session.Today, _services.Session.AuthorLibrary?.Journals ?? []).Journals
                .FirstOrDefault(item => item.JournalId == journal.Id);
            return JournalRules.TargetLine(manuscripts, journal.Id) + " · " + RouteAnalyticsService.DescribeHistory(history);
        }
    }

    public string HomepageReason => LinkReason(Selected()?.HomepageUrl, NoHomepage);

    public string PortalReason => LinkReason(Selected()?.SubmissionPortalUrl, NoPortal);

    public bool HasLinkMessage => LinkMessage.Length > 0;

    // Save may run: the panel is open, and the library may be written now.
    public bool CanSave => _canSave;

    public void Shown(PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!_listening)
        {
            _services.Session.LibraryChanged += OnLibraryChanged;
            _services.Busy.PropertyChanged += OnBusyChanged;
            _services.Online.Changed += OnOnlineChanged;
            _listening = true;
        }

        // Each visit begins as today's window opened: every journal, nothing
        // selected, unless the panel still holds edits the leave guard kept,
        // or Look Up Facts is open on a journal (JOURNALFACTS).
        Stage.Shown();
        if (!Editor.IsEdited && !Stage.IsOpen)
        {
            SearchText = string.Empty;
            IsAdding = false;
            _selectedId = null;
        }

        Fill();
    }

    public void Hidden()
    {
        _services.Session.LibraryChanged -= OnLibraryChanged;
        _services.Busy.PropertyChanged -= OnBusyChanged;
        _services.Online.Changed -= OnOnlineChanged;
        _listening = false;
        Stage.Hidden();
        WithdrawUnsaved();
    }

    // The leave guard: unsaved edits keep the page, and the notice offers
    // Save and Discard, as Settings does.
    public ValueTask<bool> CanLeaveAsync()
    {
        if (!Editor.IsEdited)
        {
            return ValueTask.FromResult(true);
        }

        if (Stage.IsOpen)
        {
            ShowCloseThePanelFirst();
        }
        else
        {
            ShowUnsaved(UnsavedNotice);
        }

        return ValueTask.FromResult(false);
    }

    // Esc in the panel. A new journal nothing was entered in closes, as with
    // Cancel. Edits are not dropped by a key: Esc also closes a row, so one
    // press too many would take a kept requirement or metric with it (#587).
    // The notice offers Save and Discard; Cancel beside Save still drops them.
    public void CancelOrAsk()
    {
        if (!Editor.IsEdited)
        {
            Cancel();
        }
        else if (CanCancel())
        {
            ShowUnsaved(UnsavedEscNotice);
        }
    }

    private void ShowUnsaved(string text)
    {
        _services.Interactions.Show(new StandingNotice(
            UnsavedNoticeKey,
            text,
            NoticeKind.Warning,
            [new NoticeAction(SaveActionLabel, SaveJournalCommand), new NoticeAction(DiscardActionLabel, CancelCommand)]));
        _unsavedShown = true;
    }

    Task ISavingPage.SaveAsync() => SaveJournalAsync();

    // Add Journal: an empty panel, nothing selected.
    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        if (!CanAdd())
        {
            return;
        }

        IsAdding = true;
        _selectedId = null;
        SelectedRow = null;
        Editor.Load(new JournalFields());
        Refresh();
        AddStarted?.Invoke(this, EventArgs.Empty);
    }

    private bool CanAdd() => MayChange && IsListEnabled;

    // Save (SaveJournal, JournalEditForm.vb:1068-1193): the first problem
    // stops it under its field; otherwise the record goes into the library's
    // journals and the library is saved, with the save's line; a save that
    // did not go through takes the change back and keeps the panel's edits.
    [RelayCommand(CanExecute = nameof(CanSaveJournal))]
    private async Task SaveJournalAsync()
    {
        if (!CanSaveJournal() || _services.Session.AuthorLibrary is not { } library)
        {
            return;
        }

        JournalFields fields = Editor.Fields;
        if (JournalRules.Check(fields) is { } problem)
        {
            Editor.Show(problem);
            ProblemShown?.Invoke(this, problem.Field);
            return;
        }

        Editor.Show(null);

        // A requirement or a metric still open is kept first, as Enter keeps
        // it; one that cannot be stops Save there.
        if (Editor.Requirements.KeepOpen() is not null)
        {
            ProblemShown?.Invoke(this, RequirementsEditor.ProblemField);
            return;
        }

        if (!Editor.Metrics.KeepOpen())
        {
            ProblemShown?.Invoke(this, MetricsEditor.ProblemField);
            return;
        }

        JournalRecord? source = IsAdding ? null : Selected();
        JournalRecord written = JournalRules.Written(source, fields);

        // The checklist and the facts as the rows hold them (SaveJournal,
        // JournalEditForm.vb:1174-1182).
        written.ReadinessChecklistTemplate = Editor.Requirements.Result();
        written.Facts = Editor.Metrics.Result();
        library.Journals ??= [];
        int index = source is null ? -1 : library.Journals.FindIndex(journal => journal is not null && journal.Id == source.Id);
        if (index >= 0)
        {
            library.Journals[index] = written;
        }
        else
        {
            library.Journals.Add(written);
        }

        bool saved = await SaveLibraryAsync(() =>
        {
            if (index >= 0)
            {
                library.Journals[index] = source!;
            }
            else
            {
                library.Journals.Remove(written);
            }
        });
        if (saved)
        {
            IsAdding = false;
            _selectedId = written.Id;
            Editor.Load(new JournalFields());
            if (!JournalRules.Finds(written, SearchText))
            {
                SearchText = string.Empty;
            }
        }

        Fill();
    }

    private bool CanSaveJournal() => MayChange && IsDetailOpen && !Stage.IsOpen;

    // Cancel, and the leave notice's Discard: the panel shows the saved
    // journal again, or closes when it held a new one. Not while a save of
    // the page runs: the library holds the change until the save has ended,
    // and a save that then fails must find the panel's edits still there.
    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        if (!CanCancel())
        {
            return;
        }

        EditDropping?.Invoke(this, EventArgs.Empty);
        IsAdding = false;
        LoadEditor();
        Refresh();
    }

    private bool CanCancel() => !IsSaving;

    // Delete (DeleteSelected, :515-575): a journal a manuscript or a
    // submission is linked to is not deleted, and the line says so; else
    // Yes deletes it and saves, No (the default) changes nothing.
    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        if (!CanDelete() || Selected() is not { } journal || _services.Session.AuthorLibrary is not { } library)
        {
            return;
        }

        if (JournalRules.IsInUse(_services.Session.Manuscripts, journal.Id))
        {
            _services.Interactions.Notice(InUseText);
            return;
        }

        string name = string.IsNullOrWhiteSpace(journal.Name) ? journal.DisplayName : journal.Name;
        int answer = await _services.Interactions.Dialogs.AskAsync(new WindowQuestion(DeleteCaption, "Delete the reusable journal '" + name + "'?", [YesChoice, NoChoice], 1, 1));
        if (answer != 0 || !CanDelete() || !ReferenceEquals(_services.Session.AuthorLibrary, library))
        {
            return;
        }

        int index = library.Journals.IndexOf(journal);
        if (index < 0)
        {
            return;
        }

        library.Journals.RemoveAt(index);
        if (await SaveLibraryAsync(() => library.Journals.Insert(index, journal)))
        {
            _selectedId = null;
            Editor.Load(new JournalFields());
        }

        Fill();
    }

    private bool CanDelete() => MayChange && IsListEnabled && !IsAdding && Selected() is not null;

    [RelayCommand(CanExecute = nameof(CanOpenHomepage))]
    private Task OpenHomepageAsync() => OpenAsync(Selected()?.HomepageUrl);

    private bool CanOpenHomepage() => Selected() is not null && !IsAdding && HomepageReason.Length == 0;

    [RelayCommand(CanExecute = nameof(CanOpenPortal))]
    private Task OpenPortalAsync() => OpenAsync(Selected()?.SubmissionPortalUrl);

    private bool CanOpenPortal() => Selected() is not null && !IsAdding && PortalReason.Length == 0;

    // The library's save, with the save's line; the change taken back
    // unless it was saved.
    private async Task<bool> SaveLibraryAsync(Action undo)
    {
        IsSaving = true;
        Refresh();
        SaveOutcome outcome = SaveOutcome.Refused;
        try
        {
            outcome = await LibrarySaveReport.SaveAuthorLibraryAndReportAsync(_services.Session, _services.Interactions, CancellationToken.None);
        }
        finally
        {
            if (outcome.Kind != SaveOutcomeKind.Saved)
            {
                undo();
            }

            IsSaving = false;
        }

        return outcome.Kind == SaveOutcomeKind.Saved;
    }

    private async Task OpenAsync(string? address)
    {
        LinkMessage = string.Empty;
        if (address is null || !UrlSafetyService.IsSafeHttpUrl(address.Trim()))
        {
            LinkMessage = UnsafeLink;
            return;
        }

        if (!await LaunchAsync(address))
        {
            LinkMessage = CouldNotOpenLink;
        }
    }

    // A safe link opened through the window's launcher: true when it opened.
    private async Task<bool> LaunchAsync(string address)
    {
        if (Platform is not { } platform)
        {
            return false;
        }

        try
        {
            return await platform.LaunchAsync(new Uri(address.Trim(), UriKind.Absolute));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // The list read again from the session's journals: the search applied,
    // the journal selected kept when it is still listed. While library work
    // runs nothing is read; the page fills once it ends.
    private void Fill()
    {
        if (_services.Busy.IsLibraryBusy || IsSaving)
        {
            _fillWhenFree = !IsSaving;
            Refresh();
            return;
        }

        _fillWhenFree = false;
        _found.Clear();
        _found.AddRange(JournalRules.Ordered((_services.Session.AuthorLibrary?.Journals ?? []).Where(journal => journal is not null)));
        if (Stage.IsOpen)
        {
            KeepSelectedListed();
        }

        ApplySearch();
    }

    private void ApplySearch()
    {
        Guid? keep = _selectedId;
        _filling = true;
        try
        {
            Rows.Clear();
            foreach (JournalRecord journal in _found.Where(journal => JournalRules.Finds(journal, SearchText)))
            {
                Rows.Add(new JournalRow(journal));
            }

            JournalRow? row = keep is Guid id ? Rows.FirstOrDefault(candidate => candidate.Id == id) : null;
            SelectedRow = row;
            _selectedId = row?.Id ?? (Editor.IsEdited ? keep : null);
        }
        finally
        {
            _filling = false;
        }

        if (!Editor.IsEdited && !IsAdding)
        {
            LoadEditor();
        }

        Refresh();
    }

    partial void OnSearchTextChanged(string value)
    {
        if (IsListEnabled)
        {
            ApplySearch();
        }
    }

    // A row chosen in the list (the list takes no input while the panel
    // holds edits): the panel shows that journal. A fill sets the row itself.
    partial void OnSelectedRowChanged(JournalRow? value)
    {
        if (_filling)
        {
            return;
        }

        _selectedId = value?.Id;
        LinkMessage = string.Empty;
        if (value is not null)
        {
            IsAdding = false;
        }

        if (!Editor.IsEdited)
        {
            LoadEditor();
        }

        Refresh();
    }

    partial void OnLinkMessageChanged(string value) => OnPropertyChanged(nameof(HasLinkMessage));

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(JournalEditor.IsEdited))
        {
            if (!Editor.IsEdited)
            {
                WithdrawUnsaved();
            }

            Refresh();
        }
    }

    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        if (!IsSaving)
        {
            Fill();
        }
    }

    private void OnBusyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LibraryBusy.IsLibraryBusy))
        {
            return;
        }

        if (!_services.Busy.IsLibraryBusy && _fillWhenFree)
        {
            Fill();
        }
        else
        {
            Refresh();
        }
    }

    // Every state the view reads, and the commands' state, again. The fields
    // take no typing while a save of the page runs: the panel shows the saved
    // journal once it has ended, and what was typed meanwhile would be gone.
    private void Refresh()
    {
        Editor.IsReadOnly = !IsReadable || !LibraryWrites.MayWrite(_services.Session) || IsSaving;
        Editor.Requirements.CanChange = MayChange && IsDetailOpen;
        Editor.Metrics.CanChange = MayChange && IsDetailOpen;
        foreach (string name in (string[])[nameof(CountLine), nameof(JournalCount), nameof(ListLine), nameof(HasListLine), nameof(WhyNotLine), nameof(HasWhyNotLine), nameof(MayChange), nameof(IsListEnabled), nameof(IsDetailOpen), nameof(NothingLine), nameof(DetailHeading), nameof(UsageLine), nameof(HomepageReason), nameof(PortalReason), nameof(IsReadable), nameof(UnsavedLine), nameof(HasUnsavedLine)])
        {
            OnPropertyChanged(name);
        }

        RefreshLinks();
        ReadLookUpFacts();
        AddCommand.NotifyCanExecuteChanged();
        SaveJournalCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        OpenHomepageCommand.NotifyCanExecuteChanged();
        OpenPortalCommand.NotifyCanExecuteChanged();
        bool canSave = CanSaveJournal();
        if (canSave != _canSave)
        {
            _canSave = canSave;
            OnPropertyChanged(nameof(CanSave));
            CanSaveChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // Aims and scope, author instructions, the editorial board, and the
    // sharing policy's page (DOAJ's link to Open Policy Finder, or a search
    // there by ISSN): only an address that may be opened. Nothing is looked
    // up; a link opens in the browser.
    private void RefreshLinks()
    {
        List<JournalLink> links = [];
        if (!IsAdding && Selected() is { } journal)
        {
            foreach ((string text, string? address) in new[]
            {
                (AimsScopeLink, journal.AimsScopeUrl),
                (InstructionsLink, journal.AuthorInstructionsUrl),
                (BoardLink, journal.EditorialBoardUrl),
                (SharingLink, JournalFactCatalog.SharingPolicyUrl(journal)),
            })
            {
                if (address?.Trim() is { Length: > 0 } trimmed && UrlSafetyService.IsSafeHttpUrl(trimmed))
                {
                    links.Add(new JournalLink(text, trimmed, OpenAsync));
                }
            }
        }

        if (links.Select(link => (link.Text, link.Address)).SequenceEqual(MoreLinks.Select(link => (link.Text, link.Address))))
        {
            return;
        }

        MoreLinks = links;
        OnPropertyChanged(nameof(MoreLinks));
        OnPropertyChanged(nameof(HasMoreLinks));
    }

    private void WithdrawUnsaved()
    {
        if (_unsavedShown)
        {
            _unsavedShown = false;
            _services.Interactions.Withdraw(UnsavedNoticeKey);
        }
    }

    // The panel shows the journal selected as saved: its fields, checklist
    // and facts.
    private void LoadEditor()
    {
        JournalRecord? journal = Selected();
        Editor.Load(JournalRules.FieldsOf(journal), journal);
    }

    // The journal selected, as the session's library holds it now.
    private JournalRecord? Selected() =>
        _selectedId is Guid id ? (_services.Session.AuthorLibrary?.Journals ?? []).FirstOrDefault(journal => journal is not null && journal.Id == id) : null;

    private string LinkReason(string? address, string none) =>
        Selected() is null || IsAdding ? string.Empty
        : string.IsNullOrWhiteSpace(address) ? none
        : !UrlSafetyService.IsSafeHttpUrl(address.Trim()) ? UnsafeLink
        : string.Empty;
}

// One row of the list: the journal's name as today's list shows it (★ for a
// favourite, [Watch list]; DisplayName) and its publisher beside it.
public sealed record JournalRow
{
    public JournalRow(JournalRecord journal)
    {
        ArgumentNullException.ThrowIfNull(journal);
        Id = journal.Id;
        Text = journal.DisplayName;
        Publisher = journal.Publisher ?? string.Empty;
        AutomationName = Publisher.Length == 0 ? Text : Text + ", " + Publisher;
    }

    public Guid Id { get; }

    public string Text { get; }

    public string Publisher { get; }

    public bool HasPublisher => Publisher.Length > 0;

    public string AutomationName { get; }
}
