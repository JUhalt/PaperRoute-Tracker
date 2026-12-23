using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Shared;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness;

// The Readiness & Packets section, its readiness half (#428, build 13;
// target map rows 23, 79 and 80), in place of today's Readiness & Packets
// tab (EditManuscriptForm.Readiness.vb) and the Submission Readiness window
// it opened (ManuscriptReadinessForm.vb): the tab's description and summary,
// then the window's own parts in its order: the intro, the journal profile
// list with New from Journal..., Add New Template Requirements, Delete
// Profile and Open Submission Portal, the summary, the requirements with
// their status, the selected requirement's details, and Mark Complete, Not
// Applicable, Reset and Notes.... Notes... opens the Readiness Notes window
// (ReadinessItemNotesForm.vb) in place of the details box (ReadinessNotesEditor).
//
// The window's Save & Close, Cancel and "Save & Go To..." are gone: every
// change goes through the frame's edit door and the core's readiness service
// into the working copy, as the window changed its own clone, and waits for
// the page's Save; Discard drops it. What the window said in a message box
// is the section's message line; Delete Profile still asks first. New from
// Journal... is the Journal Library chooser (target map row 72), over the
// whole Journal Library as today's picker; over an empty one it shows its
// own "Add a journal" form where today's window sent the person to the
// Journal Library. Rows hold ids.
//
// While the library is read-only, or a save writes, or library work runs,
// every command that changes the record is off and says why (WhyNoWrite);
// Open Submission Portal, which changes nothing, stays. The notes editor
// does not open while an editor of the Submissions section, the Overview's
// revision deadline, shortlist or link editor, or a packet's or packet
// file's editor is open, nor they while it is open
// (ManuscriptEditorViewModel.IsReadinessEditing), and while it is open the
// section's lists and its other commands are off, as the window was modal.
//
// Under the checklist is the section's packets half (Packets, PACKETS), in
// place of the Submission Packet Vault (target map rows 81 to 83); View
// Packets shows the selected profile's there. Draft Cover Letter... is the
// assistant's (#422) and is not here.
public sealed partial class ReadinessSection : ObservableObject, IManuscriptSection
{
    public const string SectionKey = ManuscriptSectionKeys.Readiness;

    // The automation ids the view moves the keyboard to (FocusRequested).
    public const string NotesBoxId = "Manuscript.Readiness.NotesBox";

    public const string NotesButtonId = "Manuscript.Readiness.Notes";

    public const string ProfileBoxId = "Manuscript.Readiness.Profile";

    public const string NewFromJournalId = "Manuscript.Readiness.NewFromJournal";

    public const string DeleteProfileId = "Manuscript.Readiness.DeleteProfile";

    private readonly ManuscriptEditorViewModel _frame;
    private readonly Dictionary<Guid, ReadinessProfileRow> _profiles = [];
    private readonly Dictionary<Guid, ReadinessRow> _rows = [];
    private JournalChooserViewModel? _chooser;
    private Guid? _profileId;
    private Guid? _itemId;
    private bool _refreshing;
    private bool _pendingSaid;
    private bool _listening;

    public ReadinessSection(ManuscriptEditorViewModel frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frame = frame;
        Packets = new PacketsList(frame, this);
        Packets.EditorChanged += OnPacketEditorChanged;
        frame.PropertyChanged += OnFrameChanged;
        frame.ProblemFocusRequested += OnProblemFocusRequested;
    }

    public event EventHandler? PendingChanged;

    // The view moves the keyboard to the control with this automation id.
    public event EventHandler<string>? FocusRequested;

    public string Key => SectionKey;

    public string Title => ReadinessTexts.TabTitle;

    public string CardTitle => ReadinessTexts.CardTitle;

    // The tab's summary: the checklists, then the packets (RefreshReadinessSummary).
    public string TabSummary => ReadinessTexts.TabSummary(_frame.Copy.Working);

    // The journal profiles: the target journal's first, then by name (RefreshProfiles).
    public SyncedCollection<ReadinessProfileRow> Profiles { get; } = [];

    [ObservableProperty]
    private ReadinessProfileRow? _selectedProfile;

    // The selected profile's requirements, by their order, then by title (RefreshItems).
    public SyncedCollection<ReadinessRow> Rows { get; } = [];

    [ObservableProperty]
    private ReadinessRow? _selectedRow;

    // The notes editor open, if any.
    public ReadinessNotesEditor? Editor { get; private set; }

    public bool IsEditing => Editor is not null;

    public bool IsShowingDetails => Editor is null;

    public bool HasProfile => SelectedProfile is not null;

    public string SummaryText => Summary();

    public string DetailsText => Details();

    // What the last command has to say, or empty: today's message boxes.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    [NotifyPropertyChangedFor(nameof(HasFailure))]
    private string _message = string.Empty;

    // The message is a refusal or a failure, not a notice.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    [NotifyPropertyChangedFor(nameof(HasFailure))]
    private bool _isFailure;

    public bool HasNotice => Message.Length > 0 && !IsFailure;

    public bool HasFailure => Message.Length > 0 && IsFailure;

    public bool IsReadOnly => _frame.IsReadOnly;

    // Why a control that writes is off now: the library cannot be saved (the
    // frame's line, ReadOnlyLine on a snapshot), or a save or library work
    // runs; else empty.
    public string WhyNoWrite =>
        IsReadOnly || !_frame.IsLoaded ? (_frame.WhyReadOnly is { Length: > 0 } line ? line : LibraryWrites.ReadOnlyLine)
        : IsLibraryInUse ? LibrarySaveReport.SavingText
        : string.Empty;

    // The standing line over the buttons on a library that cannot be saved.
    public string ReadOnlyLine => _frame.IsLoaded && IsReadOnly ? _frame.WhyReadOnly : string.Empty;

    public bool HasReadOnlyLine => ReadOnlyLine.Length > 0;

    // The hints of today's two "?" buttons, or why the button is off.
    public string TemplateRefreshHint => WhyNoWrite.Length > 0 ? WhyNoWrite : ReadinessTexts.TemplateRefreshHelp;

    public string NotApplicableHint => WhyNoWrite.Length > 0 ? WhyNoWrite : ReadinessTexts.NotApplicableHelp;

    // New from Journal...: the Journal Library chooser, which makes the
    // journal chosen a profile, or selects the profile it has.
    public JournalChooserViewModel Chooser => _chooser ??= MakeChooser();

    // A save writes, or library work runs.
    internal bool IsLibraryInUse => _frame.IsSaving || _frame.IsLibraryBusy || _frame.IsInputBlocked;

    // A command may change the copy now.
    internal bool CanChange => WhyNoWrite.Length == 0;

    // An editor of another section is open: a submission, a decision, a
    // reviewer comment, correspondence, or the Overview's revision deadline,
    // shortlist or a related link.
    private bool OtherEditorOpen =>
        Submissions is { IsListEnabled: false } ||
        _frame.Sections?.OfType<OverviewSection>().FirstOrDefault() is { } overview && (overview.IsEditingRevisionDeadline || overview.IsEditingShortlist || overview.IsEditingLink);

    // The notes, a packet's or a packet file's editor or a packet's export
    // is open, or a packet's files are being read: the other sections' editors wait for each of them (ManuscriptEditorViewModel.IsReadinessEditing).
    internal bool IsAnyEditorOpen => IsEditing || Packets.IsEditing;

    // What a packet's editor waits for: an editor of another section, the
    // notes, and the journal chooser, whose form may hold a journal typed.
    internal bool IsBusyElsewhere => IsEditing || OtherEditorOpen || _chooser?.IsOpen == true;

    // The packets half (#428, build 13, PACKETS).
    public PacketsList Packets { get; }

    private SubmissionsSection? Submissions => _frame.Sections?.OfType<SubmissionsSection>().FirstOrDefault();

    public void Attach(WorkingCopy copy)
    {
        // The selection stays across a save; another record has none of its ids.
        CloseEditor();
        _chooser?.CloseCommand.Execute(null);
        Say(string.Empty);
        Packets.Attach();
        Refresh();
    }

    // The profiles and the requirements by id; the selections kept, else the
    // first of each (RefreshProfiles, RefreshItems).
    public void Refresh()
    {
        Manuscript working = _frame.Copy.Working;
        Listen();
        Guid? target = TargetJournalId(working);
        List<ManuscriptReadiness> profiles =
        [
            .. (working.ReadinessProfiles ?? [])
                .Where(profile => profile is not null)
                .OrderByDescending(profile => target is Guid journal && profile.JournalId == journal)
                .ThenBy(profile => profile.JournalName, StringComparer.CurrentCultureIgnoreCase),
        ];
        var wanted = new List<ReadinessProfileRow>(profiles.Count);
        foreach (ManuscriptReadiness profile in profiles)
        {
            if (!_profiles.TryGetValue(profile.Id, out ReadinessProfileRow? row))
            {
                row = new ReadinessProfileRow(profile.Id);
                _profiles[profile.Id] = row;
            }

            row.Show(ReadinessTexts.ProfileName(profile, target));
            wanted.Add(row);
        }

        foreach (Guid gone in _profiles.Keys.Where(key => !profiles.Any(profile => profile.Id == key)).ToList())
        {
            _profiles.Remove(gone);
        }

        _refreshing = true;
        try
        {
            Profiles.SyncInto(wanted, int.MaxValue);
            Guid? keep = _profileId is Guid id && _profiles.ContainsKey(id) ? id
                : wanted.Count > 0 ? wanted[0].Id
                : null;
            _profileId = keep;
            SelectedProfile = keep is Guid shown ? _profiles[shown] : null;
            RefreshRows(working);
        }
        finally
        {
            _refreshing = false;
        }

        OnPropertyChanged(nameof(TabSummary));
        OnPropertyChanged(nameof(HasProfile));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(DetailsText));
        Packets.Refresh();
        NotifyCommands();
    }

    // Typed notes not kept yet, text typed in the chooser's "Add a journal"
    // form, or a packet or packet file typed and not kept yet.
    public bool HasPendingInput() => Editor is { HasChanges: true } || _chooser?.HasFormInput == true || Packets.HasPendingInput();

    // The new journal's form, and a packet or a file: Save keeps the notes as typed.
    public bool HasUnkeptInput() => _chooser?.HasFormInput == true || Packets.HasPendingInput();

    // Save (step 3): typed notes join the record as Save Notes keeps them,
    // and the editor closes; an editor with nothing typed closes. For a
    // draft, the typed notes join the draft and nothing on the page changes.
    // A packet or a file typed joins only through its editor's own button,
    // whose checks it needs: with typed values the editor stays and stops
    // Save (Problems), and a draft takes nothing of it.
    public void ApplyPending(Manuscript target, PendingUse use)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (use == PendingUse.Save)
        {
            Packets.CloseIfUntouched();
        }

        if (Editor is not { } editor)
        {
            return;
        }

        if (editor.HasChanges)
        {
            ApplyNotes(target, editor);
        }

        if (use == PendingUse.Save)
        {
            CloseEditor();
        }
    }

    public void ClearPending()
    {
        CloseEditor();
        Packets.Clear();
        _chooser?.CloseCommand.Execute(null);
        Refresh();
    }

    // Save stops while the chooser's form holds typed text: the journal is
    // added or cancelled first, as on the Overview; and while a packet or a
    // packet file typed is not kept yet.
    public IReadOnlyList<FieldProblem> Problems()
    {
        List<FieldProblem> found = [];
        if (_chooser?.HasFormInput == true)
        {
            found.Add(new FieldProblem(ReadinessTexts.JournalFormField, OverviewSection.JournalFormUnfinished));
        }

        Packets.AddProblems(found);
        return found;
    }

    // New from Journal...: the chooser opens under the profile bar.
    [RelayCommand(CanExecute = nameof(CanStart))]
    private void NewFromJournal()
    {
        if (!CanStart())
        {
            return;
        }

        Say(string.Empty);
        Chooser.OpenCommand.Execute(null);
    }

    // Add New Template Requirements (RefreshFromTemplate): only requirements
    // the journal's template has gained since; what the profile holds stays
    // as it is, statuses and notes included.
    [RelayCommand(CanExecute = nameof(CanUseProfile))]
    private void AddTemplateRequirements()
    {
        if (!CanUseProfile() || SelectedProfileRecord() is not { } profile)
        {
            return;
        }

        if (profile.JournalId is not Guid journalId)
        {
            Say(ReadinessTexts.NotLinked);
            return;
        }

        if (JournalById(journalId) is not { } journal)
        {
            Say(ReadinessTexts.JournalGone);
            return;
        }

        Guid id = profile.Id;
        int added = 0;
        string refusal = string.Empty;
        if (!_frame.Copy.Edit(working =>
        {
            if (FindProfile(working, id) is not { } kept)
            {
                return;
            }

            try
            {
                added = SubmissionReadinessService.AddMissingTemplateItems(kept, journal);
            }
            catch (Exception refused) when (refused is InvalidOperationException or ArgumentException)
            {
                refusal = refused.Message;
            }
        }))
        {
            return;
        }

        if (refusal.Length > 0)
        {
            Say(refusal, failure: true);
        }
        else
        {
            Say(ReadinessTexts.Added(added));
        }
    }

    // Delete Profile, after the question (Yes, No; No by default). A profile
    // a Submission Packet uses stays, and the core's words say why. The
    // button is off while the question shows, so the keyboard is put back:
    // on the button when the profile stays; after a delete on the profile
    // list, or on New from Journal... when no profile is left.
    [RelayCommand(CanExecute = nameof(CanUseProfile))]
    private async Task DeleteProfileAsync()
    {
        if (!CanUseProfile() || SelectedProfileRecord() is not { } profile)
        {
            return;
        }

        Say(string.Empty);
        Guid id = profile.Id;
        int token = _frame.Copy.Token;
        if (!await _frame.PageInteractions.ConfirmDeleteReadinessProfileAsync(ReadinessTexts.DeleteQuestion(profile.JournalName)) || !CanChange)
        {
            FocusRequested?.Invoke(this, DeleteProfileId);
            return;
        }

        string refusal = string.Empty;
        if (_frame.Copy.Edit(token, working =>
        {
            try
            {
                SubmissionReadinessService.RemoveProfile(working, id);
            }
            catch (InvalidOperationException refused)
            {
                refusal = refused.Message;
            }
        }))
        {
            Say(refusal, failure: true);
            FocusRequested?.Invoke(this, refusal.Length > 0 ? DeleteProfileId : HasProfile ? ProfileBoxId : NewFromJournalId);
        }
    }

    // Open Submission Portal: the profile's journal's portal in the system's
    // browser, through the page. It changes nothing, so it stays on a
    // library that cannot be saved.
    [RelayCommand(CanExecute = nameof(CanOpenPortal))]
    private async Task OpenPortalAsync()
    {
        if (!CanOpenPortal() || Portal() is not { } portal)
        {
            return;
        }

        Say(string.Empty);
        if (!await _frame.PageInteractions.OpenLinkAsync(portal))
        {
            Say(ReadinessTexts.PortalNotOpened, failure: true);
        }
    }

    // View Packets: the selected profile's packets, below (Save & View
    // Packets, RequestWorkflowNavigation). It changes nothing, so it stays
    // on a library that cannot be saved.
    [RelayCommand(CanExecute = nameof(CanViewPackets))]
    private void ViewPackets()
    {
        if (CanViewPackets() && _profileId is Guid id)
        {
            Packets.Show(new PacketScope(ReadinessProfileId: id));
        }
    }

    // A packet's readiness profile selected and the keyboard on the profile list.
    internal void ShowProfile(Guid id)
    {
        if (_profiles.TryGetValue(id, out ReadinessProfileRow? row))
        {
            SelectedProfile = row;
            FocusRequested?.Invoke(this, ProfileBoxId);
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseItem))]
    private void MarkComplete() => SetStatus(ReadinessItemStatus.Complete);

    [RelayCommand(CanExecute = nameof(CanUseItem))]
    private void MarkNotApplicable() => SetStatus(ReadinessItemStatus.NotApplicable);

    // Reset: the requirement is unresolved again.
    [RelayCommand(CanExecute = nameof(CanUseItem))]
    private void Reset() => SetStatus(ReadinessItemStatus.Unresolved);

    // Notes...: the notes editor in place of the details box.
    [RelayCommand(CanExecute = nameof(CanOpenNotes))]
    private void EditNotes()
    {
        if (!CanOpenNotes() || _profileId is not Guid profileId || SelectedItem() is not { } item)
        {
            return;
        }

        Say(string.Empty);
        Editor = new ReadinessNotesEditor(this, profileId, item);
        RaiseEditor();
        FocusRequested?.Invoke(this, NotesBoxId);
    }

    // Save Notes: the notes, trimmed, through the edit door; the editor
    // closes and the keyboard goes back to Notes....
    internal void KeepNotes(ReadinessNotesEditor editor)
    {
        if (!CanChange || !ReferenceEquals(editor, Editor))
        {
            return;
        }

        if (!_frame.Copy.Edit(working => ApplyNotes(working, editor)))
        {
            return;
        }

        CloseEditor();
        FocusRequested?.Invoke(this, NotesButtonId);
    }

    // Cancel: the editor closes and nothing changes.
    internal void CancelNotes(ReadinessNotesEditor editor)
    {
        if (!ReferenceEquals(editor, Editor))
        {
            return;
        }

        CloseEditor();
        FocusRequested?.Invoke(this, NotesButtonId);
    }

    internal void NoteEditorChanged() => RaisePendingChanged();

    // The requirement's status through the edit door (SetSelectedStatus); it
    // stays selected.
    private void SetStatus(ReadinessItemStatus status)
    {
        if (!CanUseItem() || _profileId is not Guid profileId || _itemId is not Guid itemId)
        {
            return;
        }

        Say(string.Empty);
        _frame.Copy.Edit(working =>
        {
            if (FindItem(working, profileId, itemId) is { } item)
            {
                SubmissionReadinessService.SetStatus(item, status);
            }
        });
    }

    // The journal chosen in the chooser (NewProfile): its profile is made
    // from its checklist template and selected; a journal that has one keeps
    // it, and the section says so.
    private bool ChooseJournal(JournalRecord journal)
    {
        if (!CanChange)
        {
            return false;
        }

        bool existed = false;
        string refusal = string.Empty;
        if (!_frame.Copy.Edit(working =>
        {
            try
            {
                existed = SubmissionReadinessService.FindProfileForJournal(working, journal.Id) is not null;
                _profileId = SubmissionReadinessService.CreateProfileFromJournal(working, journal).Id;
                _itemId = null;
            }
            catch (Exception refused) when (refused is InvalidOperationException or ArgumentException)
            {
                refusal = refused.Message;
            }
        }))
        {
            return false;
        }

        if (refusal.Length > 0)
        {
            Say(refusal, failure: true);
            return false;
        }

        Say(existed ? ReadinessTexts.ProfileExists : string.Empty);
        return true;
    }

    private static void ApplyNotes(Manuscript target, ReadinessNotesEditor editor)
    {
        if (FindItem(target, editor.ProfileId, editor.ItemId) is { } item)
        {
            SubmissionReadinessService.SetItemNotes(item, editor.NotesValue);
        }
    }

    private void RefreshRows(Manuscript working)
    {
        List<ReadinessItemState> items = _profileId is Guid profileId && FindProfile(working, profileId) is { } profile ? Ordered(profile) : [];
        var wanted = new List<ReadinessRow>(items.Count);
        foreach (ReadinessItemState item in items)
        {
            if (!_rows.TryGetValue(item.Id, out ReadinessRow? row))
            {
                row = new ReadinessRow(item.Id);
                _rows[item.Id] = row;
            }

            row.Show(item);
            wanted.Add(row);
        }

        foreach (Guid gone in _rows.Keys.Where(key => !items.Any(item => item.Id == key)).ToList())
        {
            _rows.Remove(gone);
        }

        Rows.SyncInto(wanted, int.MaxValue);
        Guid? keep = _itemId is Guid chosen && _rows.ContainsKey(chosen) ? chosen
            : wanted.Count > 0 ? wanted[0].Id
            : null;
        _itemId = keep;
        SelectedRow = keep is Guid shown ? _rows[shown] : null;
    }

    private void Say(string message, bool failure = false)
    {
        IsFailure = failure && message.Length > 0;
        Message = message;
    }

    private void CloseEditor()
    {
        if (Editor is null)
        {
            return;
        }

        Editor = null;
        RaiseEditor();
    }

    private void RaiseEditor()
    {
        OnPropertyChanged(nameof(Editor));
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(IsShowingDetails));
        OnPropertyChanged(nameof(DetailsText));
        RaisePendingChanged();
        NotifyCommands();
        Submissions?.ReadinessEditorChanged();
    }

    private void RaisePendingChanged()
    {
        bool now = HasPendingInput();
        if (now != _pendingSaid)
        {
            _pendingSaid = now;
            PendingChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool CanStart() => CanChange && !IsAnyEditorOpen;

    private bool CanUseProfile() => CanChange && !IsAnyEditorOpen && SelectedProfileRecord() is not null;

    private bool CanUseItem() => CanChange && !IsAnyEditorOpen && SelectedItem() is not null;

    private bool CanViewPackets() => _frame.IsLoaded && !IsAnyEditorOpen && SelectedProfileRecord() is not null;

    private bool CanOpenNotes() => CanUseItem() && !OtherEditorOpen && _chooser?.IsOpen != true;

    private bool CanOpenPortal() => _frame.IsLoaded && !IsAnyEditorOpen && Portal() is not null;

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(WhyNoWrite));
        OnPropertyChanged(nameof(TemplateRefreshHint));
        OnPropertyChanged(nameof(NotApplicableHint));
        NewFromJournalCommand.NotifyCanExecuteChanged();
        AddTemplateRequirementsCommand.NotifyCanExecuteChanged();
        DeleteProfileCommand.NotifyCanExecuteChanged();
        OpenPortalCommand.NotifyCanExecuteChanged();
        MarkCompleteCommand.NotifyCanExecuteChanged();
        MarkNotApplicableCommand.NotifyCanExecuteChanged();
        ResetCommand.NotifyCanExecuteChanged();
        EditNotesCommand.NotifyCanExecuteChanged();
        ViewPacketsCommand.NotifyCanExecuteChanged();
        Editor?.NotifyCommands();
        Packets.NotifyCommands();
        _chooser?.Refresh();
    }

    partial void OnSelectedProfileChanged(ReadinessProfileRow? value)
    {
        if (_refreshing)
        {
            return;
        }

        // The list never shows no profile while the manuscript has one.
        if (value is null && _profileId is Guid kept && _profiles.TryGetValue(kept, out ReadinessProfileRow? row))
        {
            SelectedProfile = row;
            return;
        }

        if (value?.Id == _profileId)
        {
            return;
        }

        _profileId = value?.Id;
        _itemId = null;
        Say(string.Empty);
        _refreshing = true;
        try
        {
            RefreshRows(_frame.Copy.Working);
        }
        finally
        {
            _refreshing = false;
        }

        OnPropertyChanged(nameof(HasProfile));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(DetailsText));
        NotifyCommands();
    }

    partial void OnSelectedRowChanged(ReadinessRow? value)
    {
        if (_refreshing)
        {
            return;
        }

        _itemId = value?.Id;
        OnPropertyChanged(nameof(DetailsText));
        NotifyCommands();
    }

    // The summary over the list (RefreshItems).
    private string Summary()
    {
        if (SelectedProfileRecord() is not { } profile)
        {
            return ReadinessTexts.NoProfileSummary;
        }

        return ReadinessTexts.Summary(
            SubmissionReadinessService.GetSummary(profile),
            (profile.Items ?? []).Any(item => item?.Suggestion is not null));
    }

    // The details box (RefreshItems, ItemSelectionChanged).
    private string Details()
    {
        if (SelectedProfileRecord() is not { } profile)
        {
            return ReadinessTexts.NoProfileDetail;
        }

        if (Rows.Count == 0)
        {
            return ReadinessTexts.NoRequirements;
        }

        return _itemId is Guid id && FindItem(profile, id) is { } item
            ? ReadinessTexts.Details(item, DateTime.UtcNow)
            : string.Empty;
    }

    // The portal of the selected profile's journal: an absolute http or
    // https address, or none (GetReadinessPortal).
    private Uri? Portal() =>
        SelectedProfileRecord() is { JournalId: Guid journalId }
        && JournalById(journalId) is { } journal
        && Uri.TryCreate(journal.SubmissionPortalUrl, UriKind.Absolute, out Uri? portal)
        && (portal.Scheme == Uri.UriSchemeHttp || portal.Scheme == Uri.UriSchemeHttps)
            ? portal
            : null;

    // The link Save keeps for the target journal, as the Overview shows it.
    private Guid? TargetJournalId(Manuscript working) =>
        ManuscriptRules.TargetJournalIdFor(
            working.TargetJournalId,
            _frame.Copy.Stamps.TargetJournal,
            (working.TargetJournal ?? string.Empty).Trim(),
            _frame.Copy.Library.Journals);

    private ManuscriptReadiness? SelectedProfileRecord() =>
        _profileId is Guid id ? FindProfile(_frame.Copy.Working, id) : null;

    private ReadinessItemState? SelectedItem() =>
        _itemId is Guid id && SelectedProfileRecord() is { } profile ? FindItem(profile, id) : null;

    private JournalRecord? JournalById(Guid id) =>
        (_frame.Copy.Library.Journals ?? []).FirstOrDefault(journal => journal is not null && journal.Id == id);

    private static ManuscriptReadiness? FindProfile(Manuscript manuscript, Guid id) =>
        manuscript.ReadinessProfiles?.FirstOrDefault(profile => profile is not null && profile.Id == id);

    private static ReadinessItemState? FindItem(ManuscriptReadiness profile, Guid id) =>
        profile.Items?.FirstOrDefault(item => item is not null && item.Id == id);

    private static ReadinessItemState? FindItem(Manuscript manuscript, Guid profileId, Guid itemId) =>
        FindProfile(manuscript, profileId) is { } profile ? FindItem(profile, itemId) : null;

    private static List<ReadinessItemState> Ordered(ManuscriptReadiness profile) =>
    [
        .. (profile.Items ?? [])
            .Where(item => item is not null)
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase),
    ];

    // The chooser, its form's typed text followed as the section's pending
    // input, and its opening and closing as what Notes... waits for.
    private JournalChooserViewModel MakeChooser()
    {
        JournalChooserViewModel chooser = JournalChooserViewModel.Over(_frame.Copy, () => WhyNoWrite, ChooseJournal);
        chooser.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(JournalChooserViewModel.HasFormInput):
                    // Raised though the notes are pending too: the form's text is not kept by Save.
                    _pendingSaid = HasPendingInput();
                    PendingChanged?.Invoke(this, EventArgs.Empty);
                    break;

                case nameof(JournalChooserViewModel.IsOpen):
                    EditNotesCommand.NotifyCanExecuteChanged();
                    Packets.NotifyCommands();
                    break;
            }
        };
        return chooser;
    }

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ManuscriptEditorViewModel.IsLoaded):
            case nameof(ManuscriptEditorViewModel.IsInputBlocked):
            case nameof(ManuscriptEditorViewModel.IsSaving):
            case nameof(ManuscriptEditorViewModel.IsLibraryBusy):
                OnPropertyChanged(nameof(IsReadOnly));
                OnPropertyChanged(nameof(ReadOnlyLine));
                OnPropertyChanged(nameof(HasReadOnlyLine));
                NotifyCommands();
                break;

            // An editor of another section may have opened or closed since
            // this one was last shown.
            case nameof(ManuscriptEditorViewModel.SelectedSection):
                Packets.Shown();
                NotifyCommands();
                break;

            case nameof(ManuscriptEditorViewModel.Problems):
                Packets.ShowUnfinished();
                if (_frame.Problems.Any(problem => problem.Field == ReadinessTexts.JournalFormField))
                {
                    _chooser?.ShowUnfinished(OverviewSection.JournalFormUnfinished, focus: _frame.Problems[0].Field == ReadinessTexts.JournalFormField);
                }

                break;
        }
    }

    // Save stopped on the chooser's form: this section is shown, so the view
    // can put the keyboard on the field.
    private void OnProblemFocusRequested(object? sender, FieldProblem problem)
    {
        if (problem.Field.StartsWith("Readiness.", StringComparison.Ordinal))
        {
            _frame.ShowSection(SectionKey);
            Packets.FocusProblem(problem.Field);
        }
    }

    // An editor of the Submissions section, or the Overview's revision
    // deadline, opened or closed (the section says both with IsListEnabled),
    // or the Overview's shortlist or link editor did: the buttons that wait
    // for it follow.
    internal void OtherEditorChanged() => NotifyCommands();

    // The other sections are heard once the frame has made them.
    private void Listen()
    {
        if (_listening || Submissions is not { } submissions)
        {
            return;
        }

        _listening = true;
        submissions.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SubmissionsSection.IsListEnabled))
            {
                OtherEditorChanged();
            }
        };
    }

    // A packet's or a file's editor opened or closed, as RaiseEditor for the notes.
    private void OnPacketEditorChanged(object? sender, EventArgs e)
    {
        RaisePendingChanged();
        NotifyCommands();
        Submissions?.ReadinessEditorChanged();
    }
}
