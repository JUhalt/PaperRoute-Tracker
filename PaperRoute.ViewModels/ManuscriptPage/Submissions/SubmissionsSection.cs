using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Correspondence;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;
using PaperRoute.ViewModels.Shared;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions;

// Where the view puts the keyboard when the section asks.
public enum SubmissionFocus
{
    // Record Submission...
    Record,

    // The list of submissions.
    List,

    // The editor's journal box, and its portal box.
    Journal,
    Portal,

    // The editor's button that keeps it, for its unfinished line.
    EditorSave,

    // The revision deadline's Set / Edit..., and its editor's check box.
    DeadlineButton,
    Deadline,
}

// The Submissions section (#427, build 12; target map rows 18, 19 and 85), in
// place of today's Submissions tab (EditManuscriptForm.vb:3458-4175) and its
// two windows: Record / Edit Journal Submission (AddSubmissionForm.vb), here
// an editor in the detail area (SubmissionEditor), and the submission's
// details (SubmissionDetailsForm.vb), here the detail pane beside the list:
// the header (journal, dates, ID, notes, Open Portal) and the tab list whose
// three tabs (Editorial History, Reviewer Responses, Correspondence & Files)
// wave 4 of #427 builds. The revision deadline's Set / Edit... is here too,
// with the latest submission's dates (DeadlineEditor).
//
// Every change goes through the frame's working copy (Copy.Edit), so Save
// writes it and Discard drops it; rows hold ids, never objects of the copy,
// and Attach closes every editor (the frame's three rules, 2.2). A Save whose
// held stage needs a submission stops before writing anything and opens the
// new-submission editor here with "Record and Save" (#161 question 12: an
// in-page step): it records the submission and finishes the Save at the
// stage chosen; its Cancel writes nothing and the stage stays held.
//
// While the library is read-only, or a save writes, or library work runs,
// every control that writes is off and says why (WhyNoWrite, from the
// frame's WhyReadOnly first), and refuses when it runs anyway.
public sealed partial class SubmissionsSection : ObservableObject, IManuscriptSection
{
    public const string SectionKey = ManuscriptSectionKeys.Submissions;

    // Today's group and list names (EditManuscriptForm.vb:1530-1560).
    public const string CardTitle = "Journal Submissions";

    public const string ListName = "Journal submissions";

    // The info line (EditManuscriptForm.vb:3655-3665).
    public const string NoSubmissions = "No journal submissions recorded. Record one when you send the manuscript to a journal.";

    public const string SelectToSee = "Select a submission to see its decisions, reviewer responses, and correspondence.";

    // The detail area with nothing selected.
    public const string NothingSelected = "Record a submission when you send this manuscript to a journal. Its editorial decisions, reviewer responses, and correspondence then appear here.";

    // The buttons and what a screen reader reads for them.
    public const string RecordText = "Record Submission...";

    public const string EditText = "Edit";

    public const string EditName = "Edit the selected submission's journal, dates, and portal";

    public const string DeleteText = "Delete";

    public const string DeleteName = "Delete the selected submission";

    // Delete refused while a packet uses the submission (EditManuscriptForm.vb:4052-4066).
    public const string UsedByPacket = "This submission is linked to a Submission Packet. Open Submission Packets and unlink or delete the packet before deleting this submission.";

    // The destructive confirmation's caption (EditManuscriptForm.vb:4068-4080).
    public const string DeleteCaption = "Delete Journal Submission";

    // The header (SubmissionDetailsForm.vb:692-773, 974-992).
    public const string OpenPortalText = "Open Portal";

    public const string OpenPortalName = "Open the publisher portal";

    public const string PortalNotOpened = "The publisher portal could not be opened.";

    public const string NotesName = "Submission notes";

    public const string LongDate = "MMMM d, yyyy";

    // The detail pane's tab list (SubmissionDetailsForm.vb:458-548), each
    // tab built in wave 4 of #427.
    public const string DetailTabsName = "Submission details";

    public const string DecisionsTabText = "Editorial History";

    public const string ResponsesTabText = "Reviewer Responses";

    public const string CorrespondenceTabText = "Correspondence & Files";

    // The tabs' places in the list, which DetailTab holds (REVIEWS).
    public const int DecisionsTab = 0;

    public const int ResponsesTab = 1;

    public const int CorrespondenceTab = 2;

    // The revision deadline (EditManuscriptForm.vb:2426-2512).
    public const string DeadlineLabel = "Revision deadline";

    public const string SetEditText = "Set / Edit...";

    public const string EditDeadlineText = "Edit...";

    // Save stopped on an editor's typed values, under these names.
    public const string EditorField = "Submissions.Editor";

    public const string DeadlineField = "Submissions.Deadline";

    private readonly ManuscriptEditorViewModel _frame;
    private readonly Dictionary<Guid, SubmissionRow> _rows = [];
    private JournalChooserViewModel? _chooser;
    private SubmissionRow? _selected;
    private SubmissionEditor? _editor;
    private DeadlineEditor? _deadline;
    private string _message = string.Empty;
    private string _portalMessage = string.Empty;
    private bool _inputSaid;
    private int _detailTab = DecisionsTab;
    private Guid? _detailFor;

    public SubmissionsSection(ManuscriptEditorViewModel frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frame = frame;
        frame.PropertyChanged += OnFrameChanged;
        frame.ProblemFocusRequested += OnProblemFocusRequested;
        Decisions = new DecisionsList(frame, this);
        Responses = new ReviewerResponsesList(frame, this);
        Correspondence = new CorrespondenceList(frame, this);
        frame.Editors.Join(this, nameof(Editor), () => IsEditing, PageEditors.FinishOrCancel(Title));
        frame.Editors.Join(this, nameof(Deadline), () => IsEditingDeadline, PageEditors.FinishOrCancel(Title));
        frame.Editors.Changed += OnPageEditorsChanged;
    }

    public event EventHandler? PendingChanged;

    // The view moves the keyboard as asked, once laid out.
    public event EventHandler<SubmissionFocus>? FocusRequested;

    public string Key => SectionKey;

    public string Title => SectionKey;

    // The rows, in the manuscript's order, as today's list.
    public SyncedCollection<SubmissionRow> Rows { get; } = [];

    public bool HasSubmissions => Rows.Count > 0;

    public string InfoText => Rows.Count == 0 ? NoSubmissions : SelectToSee;

    // The row selected, kept by id; else the most recent by Submitted.
    public SubmissionRow? SelectedRow
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value))
            {
                return;
            }

            if (value is null && Rows.Count > 0 && !IsListEnabled)
            {
                // The list keeps its row while an editor is open.
                OnPropertyChanged();
                return;
            }

            _selected = value;
            Message = string.Empty;
            PortalMessage = string.Empty;
            OnPropertyChanged();
            RaiseDetail();
            NotifyCommands();
        }
    }

    public bool HasSelection => SelectedRow is not null;

    // The submission editor open in the detail area, if any.
    public SubmissionEditor? Editor
    {
        get => _editor;
        private set
        {
            SubmissionEditor? old = _editor;
            if (SetProperty(ref _editor, value))
            {
                if (old is not null)
                {
                    old.PropertyChanged -= OnEditorChanged;
                }

                if (value is not null)
                {
                    value.PropertyChanged += OnEditorChanged;
                }

                OnPropertyChanged(nameof(IsEditing));
                OnPropertyChanged(nameof(ShowsDetail));
                OnPropertyChanged(nameof(ShowsNothingSelected));
                OnPropertyChanged(nameof(IsListEnabled));
            }
        }
    }

    public bool IsEditing => Editor is not null;

    // The list is not changed while an editor is open, as today's dialogs
    // were modal: the submission editor or the revision deadline's; nor
    // while Export Markdown's panel is open (REVIEWS), whose text the person
    // may have edited and which another submission would close.
    public bool IsListEnabled => !IsEditing && !IsEditingDeadline && !Decisions.IsEditing && !Responses.IsEditing && !Responses.IsExporting && !Correspondence.IsEditing;

    // The revision deadline editor open, if any.
    public DeadlineEditor? Deadline
    {
        get => _deadline;
        private set
        {
            DeadlineEditor? old = _deadline;
            if (SetProperty(ref _deadline, value))
            {
                if (old is not null)
                {
                    old.PropertyChanged -= OnEditorChanged;
                }

                if (value is not null)
                {
                    value.PropertyChanged += OnEditorChanged;
                }

                OnPropertyChanged(nameof(IsEditingDeadline));
                OnPropertyChanged(nameof(ShowsDeadlineButton));
                OnPropertyChanged(nameof(IsListEnabled));
            }
        }
    }

    public bool IsEditingDeadline => Deadline is not null;

    // The selected submission's Editorial History tab (#427, build 12, DECISIONS).
    public DecisionsList Decisions { get; }

    // The selected submission's Reviewer Responses tab (#427, build 12, REVIEWS).
    public ReviewerResponsesList Responses { get; }

    // The selected submission's Correspondence & Files tab (#427, build 12, CORRESPONDENCE).
    public CorrespondenceList Correspondence { get; }

    // The detail pane's tab shown: Editorial History at first, as today's
    // tab list (SubmissionDetailsForm.vb:458-548). The tabs are off while an
    // editor of the section is open (IsListEnabled), as the list is. Another
    // submission opens on Editorial History again (ShowDetailFor), as
    // today's pane was made anew for each one.
    public int DetailTab
    {
        get => _detailTab;
        set
        {
            if (value is not (DecisionsTab or ResponsesTab or CorrespondenceTab))
            {
                OnPropertyChanged();
                return;
            }

            // The export panel never waits hidden under another tab, where
            // it would hold the tabs off with no way back to its Close.
            if (value != ResponsesTab)
            {
                Responses.DropExport();
            }

            if (SetProperty(ref _detailTab, value))
            {
                OnPropertyChanged(nameof(ShowsDecisions));
                OnPropertyChanged(nameof(ShowsResponses));
                OnPropertyChanged(nameof(ShowsCorrespondence));
            }
        }
    }

    public bool ShowsDecisions => DetailTab == DecisionsTab;

    public bool ShowsResponses => DetailTab == ResponsesTab;

    public bool ShowsCorrespondence => DetailTab == CorrespondenceTab;

    // The section's one Journal Library chooser, which writes into the open editor.
    public JournalChooserViewModel Chooser => _chooser ??= MakeChooser();

    // The detail pane: the selected submission's header and tab list.
    public bool ShowsDetail => !IsEditing && SelectedRow is not null;

    public bool ShowsNothingSelected => !IsEditing && SelectedRow is null;

    public string DetailJournal => Selected()?.JournalName ?? string.Empty;

    // "Manuscript ID X  ·  Submitted March 2, 2026  ·  Follow up April 1, 2026".
    public string DetailMeta
    {
        get
        {
            if (Selected() is not { } submission)
            {
                return string.Empty;
            }

            List<string> meta = [];
            if (!string.IsNullOrWhiteSpace(submission.ManuscriptNumber))
            {
                meta.Add("Manuscript ID " + submission.ManuscriptNumber);
            }

            meta.Add("Submitted " + submission.SubmittedDate.ToString(LongDate, CultureInfo.CurrentCulture));
            if (submission.FollowUpDate is DateTime followUp)
            {
                meta.Add("Follow up " + followUp.ToString(LongDate, CultureInfo.CurrentCulture));
            }

            return string.Join("  " + '·' + "  ", meta);
        }
    }

    public string DetailNotes => (Selected()?.Notes ?? string.Empty).Trim();

    public bool HasDetailNotes => DetailNotes.Length > 0;

    public bool HasPortal => !string.IsNullOrWhiteSpace(Selected()?.PortalUrl);

    // Under Delete: why it was refused (a packet uses the submission).
    public string Message
    {
        get => _message;
        private set
        {
            if (SetProperty(ref _message, value))
            {
                OnPropertyChanged(nameof(HasMessage));
            }
        }
    }

    public bool HasMessage => Message.Length > 0;

    // Under Open Portal: the portal could not be opened.
    public string PortalMessage
    {
        get => _portalMessage;
        private set
        {
            if (SetProperty(ref _portalMessage, value))
            {
                OnPropertyChanged(nameof(HasPortalMessage));
            }
        }
    }

    public bool HasPortalMessage => PortalMessage.Length > 0;

    // The fields of a library that cannot be saved cannot be changed.
    public bool IsReadOnly => _frame.IsReadOnly;

    // Why a control that writes is off now: the library cannot be saved (the
    // frame's line, ReadOnlyLine on a snapshot), or a save or
    // library work runs; else empty.
    public string WhyNoWrite =>
        IsReadOnly || !_frame.IsLoaded ? (_frame.WhyReadOnly is { Length: > 0 } line ? line : LibraryWrites.ReadOnlyLine)
        : _frame.IsSaving || _frame.IsLibraryBusy || _frame.IsInputBlocked ? LibrarySaveReport.SavingText
        : string.Empty;

    // Why a button that opens an editor or changes a list is off now: the
    // same, or the editor of the page that is finished first (PageEditors).
    public string WhyOff => WhyNoWrite is { Length: > 0 } line ? line : _frame.Editors.WhyWaits;

    // Why View Submission Packets... is off: an editor of this section is
    // open, whose submission the list keeps.
    public string ViewPacketsHint => IsListEnabled ? string.Empty : _frame.Editors.WhyWaits;

    // The standing line over the buttons on a library that cannot be saved.
    public string ReadOnlyLine => _frame.IsLoaded && IsReadOnly ? _frame.WhyReadOnly : string.Empty;

    public bool HasReadOnlyLine => ReadOnlyLine.Length > 0;

    // The revision deadline beside the latest submission's dates.
    public bool ShowsDeadline => ShowsDetail && LatestSubmission() is { } latest && SelectedRow?.Id == latest.Id;

    public bool ShowsDeadlineButton => ShowsDeadline && !IsEditingDeadline;

    // Today's texts, from the stage shown in the stage list (a held stage
    // included), as the Overview's Revision deadline line.
    public string DeadlineText
    {
        get
        {
            Manuscript working = _frame.Copy.Working;
            if (StageShown() != PaperStage.Revision)
            {
                return OverviewSection.DeadlineOnlyInRevision;
            }

            if (ManuscriptAttentionService.GetLatestDecision(LatestSubmission())?.RevisionDeadline is DateTime deadline)
            {
                return deadline.ToString(OverviewSection.DateFormat, CultureInfo.CurrentCulture);
            }

            return working.RevisionDeadline is DateTime legacy
                ? legacy.ToString(OverviewSection.DateFormat, CultureInfo.CurrentCulture) + OverviewSection.LegacyDeadline
                : OverviewSection.DeadlineNotSet;
        }
    }

    // "Edit..." for a decision's own deadline, else "Set / Edit...".
    public string DeadlineButtonText =>
        StageShown() == PaperStage.Revision && ManuscriptAttentionService.GetLatestDecision(LatestSubmission())?.RevisionDeadline is not null
            ? EditDeadlineText
            : SetEditText;

    // Why Set / Edit... is off: the library cannot be written now, or an
    // editor of the page is open. Off the Revision stage its line already
    // says why.
    public string DeadlineHint => StageShown() == PaperStage.Revision ? WhyOff : WhyNoWrite;

    // A command may change the copy now: a record is loaded, the library can
    // be saved, and no save writes and no library work runs.
    internal bool CanChange => _frame.IsLoaded && !_frame.IsReadOnly && !_frame.IsInputBlocked && !_frame.IsSaving;

    internal WorkingCopy Copy => _frame.Copy;

    // A new record, a discard or a save: rows rebuilt, every editor closed.
    public void Attach(WorkingCopy copy)
    {
        CloseEditor();
        CloseDeadline();
        Decisions.Clear();
        Responses.Clear();
        Correspondence.Clear();
        Message = string.Empty;
        PortalMessage = string.Empty;
        Refresh();
    }

    // After the copy's Changed: rows reconciled by id, the selection kept.
    public void Refresh()
    {
        List<JournalSubmission> submissions = Submissions(_frame.Copy.Working);
        var wanted = new List<SubmissionRow>(submissions.Count);
        var kept = new HashSet<Guid>();
        foreach (JournalSubmission submission in submissions)
        {
            if (!kept.Add(submission.Id))
            {
                continue;
            }

            if (!_rows.TryGetValue(submission.Id, out SubmissionRow? row))
            {
                row = new SubmissionRow(submission.Id);
                _rows[submission.Id] = row;
            }

            row.Show(submission);
            wanted.Add(row);
        }

        foreach (Guid gone in _rows.Keys.Where(id => !kept.Contains(id)).ToList())
        {
            _rows.Remove(gone);
        }

        Rows.SyncInto(wanted, int.MaxValue);
        if (Editor is { IsEdit: true, SubmissionId: Guid editing } && !kept.Contains(editing))
        {
            CloseEditor();
        }

        // Another stage chosen closes an untouched deadline editor; one with
        // a date typed stays until its own button or Cancel.
        if (Deadline is { } open && (LatestSubmission()?.Id != open.SubmissionId || (StageShown() != PaperStage.Revision && !open.HasInput)))
        {
            CloseDeadline();
        }

        SubmissionRow? keep = _selected is not null && _rows.TryGetValue(_selected.Id, out SubmissionRow? same) ? same : MostRecent(submissions);
        if (ReferenceEquals(keep, _selected))
        {
            OnPropertyChanged(nameof(SelectedRow));
        }
        else
        {
            _selected = null;
            SelectedRow = keep;
        }

        OnPropertyChanged(nameof(HasSubmissions));
        OnPropertyChanged(nameof(InfoText));
        RaiseDetail();
        Decisions.Refresh();
        Responses.Refresh();
        Correspondence.Refresh();
        NotifyCommands();
    }

    // An editor whose typed values differ from what it opened with.
    public bool HasPendingInput() => Editor?.HasInput == true || Deadline?.HasInput == true || Decisions.HasPendingInput() || Responses.HasPendingInput() || Correspondence.HasPendingInput();

    // Every editor here stops Save until its own button keeps it.
    public bool HasUnkeptInput() => HasPendingInput();

    // Save (step 3): typed values join only through the editor's own button,
    // as today's dialog's OK; an editor with nothing typed closes, one with
    // typed values stays and is a problem (Problems). A draft takes nothing:
    // an unchecked submission cannot go into one.
    public void ApplyPending(Manuscript target, PendingUse use)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (use != PendingUse.Save)
        {
            return;
        }

        // A date typed with the keyboard still in its box counts from here on.
        Editor?.TakeDates();
        Deadline?.TakeDates();
        if (Editor is { HasInput: false })
        {
            CloseEditor();
        }

        if (Deadline is { HasInput: false })
        {
            CloseDeadline();
        }

        Decisions.CloseIfUntouched();
        Responses.CloseIfUntouched();
        Correspondence.CloseIfUntouched();
    }

    // Discard, or a No on leaving: every editor closes, nothing is kept.
    public void ClearPending()
    {
        CloseEditor();
        CloseDeadline();
        Decisions.Clear();
        Responses.Clear();
        Responses.DropExport();
        Correspondence.Clear();
        Message = string.Empty;
        PortalMessage = string.Empty;
        NotePendingInput();
    }

    // A Route waypoint's submission selected (ApplyPendingRouteNavigation).
    public bool TryShow(ManuscriptRouteWaypoint waypoint)
    {
        ArgumentNullException.ThrowIfNull(waypoint);
        return waypoint.SubmissionId is Guid id && ShowSubmission(id);
    }

    // One submission selected (SelectSubmissionById), for a waypoint or a
    // deadline opened from the Deadlines page; the list keeps its row while
    // an editor is open.
    public bool ShowSubmission(Guid submissionId)
    {
        if (!IsListEnabled || !_rows.TryGetValue(submissionId, out SubmissionRow? row))
        {
            return false;
        }

        SelectedRow = row;
        return true;
    }

    public IReadOnlyList<FieldProblem> Problems()
    {
        List<FieldProblem> found = [];
        if (Editor is { HasInput: true } editor)
        {
            found.Add(new FieldProblem(EditorField, editor.RefusedDate?.Message ?? editor.Unfinished));
        }

        if (Deadline is { HasInput: true } deadline)
        {
            found.Add(new FieldProblem(DeadlineField, deadline.RefusedDate?.Message ?? DeadlineEditor.Unfinished));
        }

        Decisions.AddProblems(found);
        Responses.AddProblems(found);
        Correspondence.AddProblems(found);
        return found;
    }

    // Record Submission... (EditManuscriptForm.vb:3868-3918): the editor at
    // the target journal, its Journal Library link and that journal's portal.
    [RelayCommand(CanExecute = nameof(CanOpenEditor))]
    private void Record()
    {
        if (CanOpenEditor())
        {
            OpenNew(requestedStage: null);
        }
    }

    // Edit (EditManuscriptForm.vb:3955-4000): the selected submission's editor.
    [RelayCommand(CanExecute = nameof(CanUseSelected))]
    private void Edit()
    {
        if (!CanUseSelected() || Selected() is not { } submission)
        {
            return;
        }

        CloseDeadline();
        Message = string.Empty;
        Editor = SubmissionEditor.ForEdit(this, submission, Today);
        Editor.Chooser.CloseCommand.Execute(null);
        NotifyCommands();
        RequestFocus(SubmissionFocus.Journal);
    }

    // Delete (EditManuscriptForm.vb:4035-4105): refused, in today's words,
    // while a packet uses the submission; else today's question, default
    // No, and on Yes the submission leaves the working copy and the stage is
    // put right from the submissions left.
    [RelayCommand(CanExecute = nameof(CanUseSelected))]
    private async Task Delete()
    {
        if (!CanUseSelected() || Selected() is not { } submission)
        {
            return;
        }

        Guid id = submission.Id;
        if ((_frame.Copy.Working.SubmissionPackets ?? []).Any(packet => packet is not null && packet.SubmissionId == id))
        {
            Message = UsedByPacket;
            return;
        }

        Message = string.Empty;
        int token = _frame.Copy.Token;
        if (!await _frame.PageInteractions.ConfirmDeleteSubmissionAsync(DeleteQuestion(submission)) || !CanChange)
        {
            return;
        }

        bool removed = _frame.Copy.Edit(token, working =>
        {
            List<JournalSubmission> list = Submissions(working);
            int at = list.FindIndex(item => item is not null && item.Id == id);
            if (at < 0)
            {
                return;
            }

            JournalSubmission gone = list[at];
            list.RemoveAt(at);
            ManuscriptLifecycleService.ReconcileAfterSubmissionRemoval(working, gone);
        });
        if (removed)
        {
            RequestFocus(Rows.Count > 0 ? SubmissionFocus.List : SubmissionFocus.Record);
        }
    }

    // Open Portal: the selected submission's portal in the system's browser;
    // the line under the header says when it could not be opened.
    [RelayCommand(CanExecute = nameof(HasPortal))]
    private async Task OpenPortal()
    {
        PortalMessage = string.Empty;
        string? address = Selected()?.PortalUrl;
        if (address is null || !UrlSafetyService.IsSafeHttpUrl(address) ||
            !await _frame.PageInteractions.OpenLinkAsync(new Uri(address.Trim(), UriKind.Absolute)))
        {
            PortalMessage = PortalNotOpened;
        }
    }

    // Set / Edit... and Edit...: the latest decision's deadline in place;
    // with no decision yet, a new decision in the Editorial History, as
    // today's Set / Edit... opened Add Decision (EditManuscriptForm.vb:2564-2586).
    [RelayCommand(CanExecute = nameof(CanEditDeadline))]
    private void EditDeadline()
    {
        if (!CanEditDeadline() || LatestSubmission() is not { } latest)
        {
            return;
        }

        if (ManuscriptAttentionService.GetLatestDecision(latest) is not { } decision)
        {
            DetailTab = DecisionsTab;
            Decisions.StartAdd();
            return;
        }

        Deadline = new DeadlineEditor(this, latest.Id, decision.Id, decision.RevisionDeadline, Today);
        NotifyCommands();
        RequestFocus(SubmissionFocus.Deadline);
    }

    private bool CanEditDeadline() =>
        CanOpenEditor() && ShowsDeadline && StageShown() == PaperStage.Revision;

    // Off while any editor of the page is open (PageEditors), so that
    // opening one never drops what was typed into another, and two never
    // hold one decision.
    private bool CanOpenEditor() => CanChange && !_frame.Editors.IsAnyOpen;

    private bool CanUseSelected() => CanOpenEditor() && SelectedRow is not null;

    // The question Delete asks (EditManuscriptForm.vb:4109-4165): what goes
    // with the submission, only the kinds it holds and with real plurals,
    // and that the stage may move with it.
    public static string DeleteQuestion(JournalSubmission submission)
    {
        ArgumentNullException.ThrowIfNull(submission);
        List<string> parts = [];
        int decisions = submission.Decisions?.Count ?? 0;
        if (decisions > 0)
        {
            parts.Add(decisions.ToString(CultureInfo.CurrentCulture) + (decisions == 1 ? " editorial decision" : " editorial decisions"));
        }

        int correspondence = submission.Correspondence?.Count ?? 0;
        if (correspondence > 0)
        {
            parts.Add(correspondence.ToString(CultureInfo.CurrentCulture) + (correspondence == 1 ? " item" : " items") + " from Correspondence & Files");
        }

        int comments = submission.ReviewerResponses?.Count ?? 0;
        if (comments > 0)
        {
            parts.Add(comments.ToString(CultureInfo.CurrentCulture) + (comments == 1 ? " reviewer comment with its drafted response" : " reviewer comments with their drafted responses"));
        }

        string question = "Delete the submission to '" + submission.JournalName + "' (submitted " +
            submission.SubmittedDate.ToString(SubmissionRow.ShortDate, CultureInfo.CurrentCulture) + ")?";
        if (parts.Count == 1)
        {
            question += Environment.NewLine + Environment.NewLine + "This also removes " + parts[0] + ".";
        }
        else if (parts.Count > 1)
        {
            question += Environment.NewLine + Environment.NewLine + "This also removes " +
                string.Join(", ", parts.Take(parts.Count - 1)) + (parts.Count > 2 ? "," : string.Empty) +
                " and " + parts[^1] + ".";
        }

        return question + Environment.NewLine + Environment.NewLine +
            "The manuscript's stage may change to match the submissions left. " +
            "Discarding the manuscript's unsaved changes leaves the saved library unchanged.";
    }

    // Save stopped on a held stage that needs an active submission: the
    // section is shown with the new-submission editor and its Record and Save
    // (EditManuscriptForm.vb:4260-4300, 4310-4330). An editor already open
    // with typed values stays, so nothing typed is lost.
    internal void OpenRequired(PaperStage stage)
    {
        _frame.ShowSection(Key);
        if (!CanChange || Editor is { HasInput: true })
        {
            if (Editor is not null)
            {
                RequestFocus(SubmissionFocus.Journal);
            }

            return;
        }

        CloseEditor();
        Responses.DropExport();
        OpenNew(stage);
    }

    // Save stopped on a held stage that needs a decision (target map row 86):
    // the section is shown on the latest submission, with a new decision in
    // its Editorial History and Record and Save (EditManuscriptForm.vb:
    // 4357-4460). An editor already open with typed values stays, so nothing
    // typed is lost.
    internal void OpenRequiredDecision(PaperStage stage, Guid submissionId)
    {
        _frame.ShowSection(Key);
        if (Editor is { HasInput: true } || Deadline is { HasInput: true })
        {
            RequestFocus(Editor is not null ? SubmissionFocus.EditorSave : SubmissionFocus.Deadline);
            return;
        }

        // A reviewer comment typed and not kept stays, with the keyboard on
        // its Save Comment (REVIEWS).
        if (Responses.Editor is { HasInput: true } comment)
        {
            ShowResponsesTab();
            comment.RequestFocus(ResponseEditorFocus.Save);
            return;
        }

        // So does an export's text the person changed and did not save.
        if (Responses.Export is { HasInput: true } export)
        {
            ShowResponsesTab();
            export.RequestFocus();
            return;
        }

        // A correspondence item typed and not kept stays, with the keyboard
        // on the button that keeps it (CORRESPONDENCE).
        if (Correspondence.Editor is { HasInput: true } item)
        {
            ShowCorrespondenceTab();
            item.RequestFocus(CorrespondenceEditorFocus.Save);
            return;
        }

        if (!CanChange)
        {
            return;
        }

        if (Decisions.Editor is not { HasInput: true })
        {
            CloseEditor();
            CloseDeadline();
            Responses.Clear();
            Responses.DropExport();
            Correspondence.Clear();
            ShowSubmission(submissionId);
        }

        DetailTab = DecisionsTab;
        Decisions.OpenRequired(stage);
    }

    // An editor of the page opened or closed: the list, the tabs and the
    // section's buttons follow it.
    private void OnPageEditorsChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(IsListEnabled));
        NotifyCommands();
    }

    // The Reviewer Responses tab shown (REVIEWS), and the Editorial History's.
    internal void ShowResponsesTab() => DetailTab = ResponsesTab;

    // The Correspondence & Files tab shown (CORRESPONDENCE).
    internal void ShowCorrespondenceTab() => DetailTab = CorrespondenceTab;

    internal void ShowDecisionsTab() => DetailTab = DecisionsTab;

    // The editor's button: the submission checked and built, then added (a
    // new one, with the stage put right from it, ApplySubmission) or put in
    // place of the one edited (with the packet check first, and the stage
    // put right from the latest submission or decision). Record and Save
    // then holds the stage chosen again and finishes the Save.
    internal async Task CommitAsync(SubmissionEditor editor)
    {
        if (!CanChange || !ReferenceEquals(editor, Editor))
        {
            return;
        }

        // A journal typed into the chooser's form is added or cancelled
        // first, as on the Overview: closing this editor would drop it.
        if (_chooser is { HasFormInput: true } form)
        {
            form.ShowUnfinished(OverviewSection.JournalFormUnfinished, focus: true);
            return;
        }

        JournalSubmission? existing = editor.SubmissionId is Guid id ? Find(_frame.Copy.Working, id) : null;
        if (editor.IsEdit && existing is null)
        {
            CloseEditor();
            return;
        }

        if (editor.Build(existing, _frame.Copy.Library.Journals ?? []) is not { } built)
        {
            return;
        }

        if (existing is not null)
        {
            try
            {
                SubmissionReadinessValidationService.ValidateSubmissionJournalAssociations(_frame.Copy.Working, built);
            }
            catch (InvalidDataException ex)
            {
                editor.ShowJournalProblem(ex.Message);
                return;
            }
        }

        // The stage held now, which a step that changes the stage drops
        // (WorkingCopy.FollowAStepsStage): Record and Save holds it again.
        // It is the one the person holds when they press the button, which
        // may not be the one Save stopped on, if they chose another meanwhile.
        PaperStage? held = _frame.Copy.HeldStage;
        Guid builtId = built.Id;
        string? refusal = null;
        bool kept = editor.PacketId is Guid packetId ? _frame.Copy.Edit(working => refusal = RecordOnPacket(working, packetId, built))
            : existing is null
            ? _frame.Copy.Edit(working =>
            {
                Submissions(working).Add(built);
                ManuscriptLifecycleService.ApplySubmission(working, built);
            })
            : _frame.Copy.Edit(working =>
            {
                List<JournalSubmission> list = Submissions(working);
                int at = list.FindIndex(item => item is not null && item.Id == builtId);
                if (at >= 0)
                {
                    list[at] = built;
                    ManuscriptLifecycleService.ReconcileFromLatestWorkflow(working, allowSameDay: true);
                }
            });
        if (!kept)
        {
            return;
        }

        if (refusal is not null)
        {
            editor.ShowJournalProblem(refusal);
            return;
        }

        CloseEditor();
        if (_rows.TryGetValue(builtId, out SubmissionRow? row))
        {
            SelectedRow = row;
        }

        RequestFocus(SubmissionFocus.List);
        if (editor.IsRequired)
        {
            if (held is PaperStage stage)
            {
                _frame.Copy.HoldStage(stage);
            }

            await _frame.SaveAsync();
        }
    }

    // The editor's Cancel: nothing is written; the keyboard goes back.
    internal void CancelEditor(SubmissionEditor editor)
    {
        if (!ReferenceEquals(editor, Editor))
        {
            return;
        }

        CloseEditor();
        if (editor.PacketId is Guid packetId)
        {
            ReturnToPacket(packetId);
            return;
        }

        RequestFocus(Rows.Count > 0 ? SubmissionFocus.List : SubmissionFocus.Record);
    }

    // The deadline editor's Save Changes: the latest decision's deadline,
    // stamped as modified, and the manuscript put right from that decision
    // (EditManuscriptForm.vb:2580-2610).
    internal void CommitDeadline(DeadlineEditor editor)
    {
        if (!CanChange || !ReferenceEquals(editor, Deadline) || (editor.IsSet && !editor.DateTyped.TakeOrAsk()))
        {
            return;
        }

        DateTime? deadline = editor.Deadline;
        bool kept = _frame.Copy.Edit(working =>
        {
            JournalSubmission? submission = Find(working, editor.SubmissionId);
            EditorialDecisionEvent? decision = submission?.Decisions?.FirstOrDefault(item => item is not null && item.Id == editor.DecisionId);
            if (submission is null || decision is null)
            {
                return;
            }

            decision.RevisionDeadline = deadline;
            ChronologyProvenanceService.StampModified(decision);
            ManuscriptLifecycleService.ApplyDecision(working, submission, decision);
        });
        if (kept)
        {
            CloseDeadline();
            RequestFocus(SubmissionFocus.DeadlineButton);
        }
    }

    internal void CancelDeadline(DeadlineEditor editor)
    {
        if (!ReferenceEquals(editor, Deadline))
        {
            return;
        }

        CloseDeadline();
        RequestFocus(SubmissionFocus.DeadlineButton);
    }

    internal JournalRecord? JournalById(Guid id) =>
        (_frame.Copy.Library.Journals ?? []).FirstOrDefault(journal => journal is not null && journal.Id == id);

    internal void RequestFocus(SubmissionFocus part) => FocusRequested?.Invoke(this, part);

    // Typing in an editor began, or its typed values went: the page's
    // unsaved state follows.
    internal void NotePendingInput()
    {
        bool now = HasPendingInput();
        if (now != _inputSaid)
        {
            _inputSaid = now;
            PendingChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static DateTime Today => CoreClock.Now.Date;

    private void OpenNew(PaperStage? requestedStage)
    {
        CloseDeadline();
        Message = string.Empty;
        Manuscript working = _frame.Copy.Working;
        string name = (working.TargetJournal ?? string.Empty).Trim();
        Guid? journalId = ManuscriptRules.TargetJournalIdFor(working.TargetJournalId, _frame.Copy.Stamps.TargetJournal, name, _frame.Copy.Library.Journals);
        string portal = journalId is Guid linked && JournalById(linked) is { } journal ? journal.SubmissionPortalUrl ?? string.Empty : string.Empty;
        Editor = SubmissionEditor.ForNew(this, name, journalId, portal, Today, requestedStage);
        Editor.Chooser.CloseCommand.Execute(null);
        NotifyCommands();
        RequestFocus(SubmissionFocus.Journal);
    }

    private void CloseEditor()
    {
        if (Editor is null)
        {
            return;
        }

        _chooser?.CloseCommand.Execute(null);
        Editor = null;
        NotifyCommands();
        RaiseDetail();
        NotePendingInput();
    }

    private void CloseDeadline()
    {
        if (Deadline is null)
        {
            return;
        }

        Deadline = null;
        NotifyCommands();
        NotePendingInput();
    }


    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SubmissionEditor.HasInput) or nameof(DeadlineEditor.HasInput))
        {
            NotePendingInput();
        }
    }

    // The chooser of the open editor: choosing writes into the editor, and
    // a journal typed into its form is the editor's typed input.
    private JournalChooserViewModel MakeChooser()
    {
        JournalChooserViewModel chooser = JournalChooserViewModel.Over(_frame.Copy, () => WhyNoWrite, journal => Editor?.Choose(journal) == true);
        chooser.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(JournalChooserViewModel.HasFormInput))
            {
                NotePendingInput();
            }
        };
        return chooser;
    }

    private JournalSubmission? Selected() => SelectedRow is { } row ? Find(_frame.Copy.Working, row.Id) : null;

    private JournalSubmission? LatestSubmission() => ManuscriptAttentionService.GetLatestSubmission(_frame.Copy.Working);

    private PaperStage StageShown() => _frame.Copy.HeldStage ?? _frame.Copy.Working.CurrentStage;

    // The most recent submission by Submitted, the last of equals, as today.
    private SubmissionRow? MostRecent(List<JournalSubmission> submissions)
    {
        JournalSubmission? latest = null;
        foreach (JournalSubmission submission in submissions)
        {
            if (latest is null || submission.SubmittedDate >= latest.SubmittedDate)
            {
                latest = submission;
            }
        }

        return latest is not null && _rows.TryGetValue(latest.Id, out SubmissionRow? row) ? row : null;
    }

    private static List<JournalSubmission> Submissions(Manuscript manuscript)
    {
        manuscript.Submissions ??= [];
        return manuscript.Submissions;
    }

    private static JournalSubmission? Find(Manuscript manuscript, Guid id) =>
        (manuscript.Submissions ?? []).FirstOrDefault(item => item is not null && item.Id == id);

    private void RaiseDetail()
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(ShowsDetail));
        OnPropertyChanged(nameof(ShowsNothingSelected));
        OnPropertyChanged(nameof(DetailJournal));
        OnPropertyChanged(nameof(DetailMeta));
        OnPropertyChanged(nameof(DetailNotes));
        OnPropertyChanged(nameof(HasDetailNotes));
        OnPropertyChanged(nameof(HasPortal));
        OnPropertyChanged(nameof(ShowsDeadline));
        OnPropertyChanged(nameof(ShowsDeadlineButton));
        OnPropertyChanged(nameof(DeadlineText));
        OnPropertyChanged(nameof(DeadlineButtonText));
        OnPropertyChanged(nameof(DeadlineHint));
        OpenPortalCommand.NotifyCanExecuteChanged();
        Decisions.Show(SelectedRow?.Id);
        Responses.Show(SelectedRow?.Id);
        Correspondence.Show(SelectedRow?.Id);
        ShowDetailFor(SelectedRow?.Id);
    }

    // Another submission's detail opens on Editorial History, as today's
    // pane, made anew for each submission selected, opened on its first tab
    // (EditManuscriptForm.vb:3640-3712; REVIEWS). The same submission shown
    // again (after an edit, a save or a discard) keeps its tab.
    private void ShowDetailFor(Guid? submissionId)
    {
        if (submissionId != _detailFor)
        {
            _detailFor = submissionId;
            DetailTab = DecisionsTab;
        }
    }

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(WhyNoWrite));
        OnPropertyChanged(nameof(WhyOff));
        OnPropertyChanged(nameof(ViewPacketsHint));
        OnPropertyChanged(nameof(DeadlineHint));
        RecordCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        EditDeadlineCommand.NotifyCanExecuteChanged();
        ViewPacketsCommand.NotifyCanExecuteChanged();
        Editor?.NotifyCommands();
        Deadline?.NotifyCommands();
        Decisions.NotifyCommands();
        Responses.NotifyCommands();
        Correspondence.NotifyCommands();
        _chooser?.Refresh();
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

            case nameof(ManuscriptEditorViewModel.Problems):
                Editor?.ShowUnfinished();
                Deadline?.ShowUnfinished();
                if (_chooser is { HasFormInput: true } chooser && _frame.Problems.Any(problem => problem.Field == EditorField))
                {
                    chooser.ShowUnfinished(OverviewSection.JournalFormUnfinished, focus: false);
                }

                break;
        }
    }

    // Save stopped on an editor's typed values: this section is shown, and
    // the keyboard goes to the editor's button, its line under it, or to the
    // date box whose text is no date.
    private void OnProblemFocusRequested(object? sender, FieldProblem problem)
    {
        if (problem.Field == EditorField && Editor is { } editor)
        {
            _frame.ShowSection(Key);
            FocusStopped(editor.RefusedDate, SubmissionFocus.EditorSave);
        }
        else if (problem.Field == DeadlineField && Deadline is { } deadline)
        {
            _frame.ShowSection(Key);
            FocusStopped(deadline.RefusedDate, SubmissionFocus.Deadline);
        }
    }

    private void FocusStopped(TypedDate? refused, SubmissionFocus part)
    {
        if (refused is null)
        {
            RequestFocus(part);
        }
        else
        {
            refused.RequestFocus();
        }
    }
}
