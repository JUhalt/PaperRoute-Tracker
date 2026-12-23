using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Shared;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions;

// What the editor was opened for.
public enum SubmissionEditorKind
{
    // Record Submission...: a new submission.
    New,

    // Edit: the selected submission's journal, dates and portal.
    Edit,

    // Save stopped on a held stage that needs a submission: a new submission
    // whose button records it and finishes the Save (Record and Save).
    Required,
}

// Today's Record / Edit Journal Submission window (AddSubmissionForm.vb) in
// the Submissions section's detail area: the same fields in the same order
// (Journal, with the Journal Library chooser in place of Use Library...;
// Journal manuscript ID; Submitted; Publisher portal URL; Follow-up; and
// Submission Notes), the same defaults and the same checks, each shown
// under its field instead of in a message box. Nothing reaches the working
// copy until its button (Add Submission, Save Changes, or Record and Save)
// checks and builds the submission, as today's dialog OK did; Cancel drops
// what was typed. Typed values that differ from what it opened with are the
// section's pending input.
public sealed partial class SubmissionEditor : ObservableObject
{
    public const string RecordHeading = "Record Journal Submission";

    public const string EditHeading = "Edit Journal Submission";

    // The field labels, in today's order (AddSubmissionForm.vb:335-420).
    public const string JournalLabel = "Journal";

    public const string IdLabel = "Journal manuscript ID";

    public const string SubmittedLabel = "Submitted";

    public const string PortalLabel = "Publisher portal URL";

    public const string FollowUpLabel = "Follow-up";

    public const string RemindText = "Remind me to follow up";

    public const string FollowUpDateName = "Follow-up date";

    public const string NotesLabel = "Submission Notes";

    // The buttons.
    public const string AddText = "Add Submission";

    public const string SaveChangesText = "Save Changes";

    public const string RecordAndSaveText = "Record and Save";

    public const string CancelText = "Cancel";

    // Today's checks (AddSubmissionForm.vb:712-756), beside their fields.
    public const string JournalRequired = "Please enter the journal name.";

    public const string PortalFieldName = "Publisher portal";

    public const string LeaveBlank = "You may also leave this field blank.";

    // The follow-up date's default: thirty days after Submitted.
    public const int FollowUpDays = 30;

    // Save stopped on typed values not kept yet, in the words of the Authors
    // section's New person (NewPersonForm.Unfinished).
    public const string NewUnfinished = "Choose Add Submission to keep this submission, or Cancel.";

    public const string EditUnfinished = "Choose Save Changes to keep these changes, or Cancel.";

    public const string RequiredUnfinished = "Choose Record and Save to keep this submission, or Cancel.";

    private readonly SubmissionsSection _section;
    private readonly Opened _opened;

    // The name and portal it opened with, for the portal that belongs to
    // that journal (KeepThePortalWithItsJournal, AddSubmissionForm.vb:69-101);
    // empty for an edit, which does not follow it.
    private readonly string _initialJournalName;
    private readonly string _initialPortal;

    private string _journalName;
    private Guid? _journalId;
    private DateTime _submittedDate;
    private DateTime _followUpDate;
    private bool _remindFollowUp;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _manuscriptNumber;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _portalUrl;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _notes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasJournalProblem))]
    private string _journalProblem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPortalProblem))]
    private string _portalProblem = string.Empty;

    // Save stopped on this editor's typed values.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnfinishedProblem))]
    private string _unfinishedProblem = string.Empty;

    private SubmissionEditor(SubmissionsSection section, SubmissionEditorKind kind, Guid? submissionId, PaperStage? requestedStage, Opened opened, bool followsJournal)
    {
        _section = section;
        Kind = kind;
        SubmissionId = submissionId;
        RequestedStage = requestedStage;
        _opened = opened;
        _journalName = opened.JournalName;
        _journalId = opened.JournalId;
        _manuscriptNumber = opened.ManuscriptNumber;
        _submittedDate = opened.SubmittedDate;
        _portalUrl = opened.PortalUrl;
        _remindFollowUp = opened.RemindFollowUp;
        _followUpDate = opened.FollowUpDate;
        _notes = opened.Notes;
        _initialJournalName = followsJournal ? opened.JournalName : string.Empty;
        _initialPortal = followsJournal ? opened.PortalUrl : string.Empty;
        SubmittedTyped = new TypedDate(() => SubmittedDate, date => SubmittedDate = date, () => OnPropertyChanged(nameof(HasInput)));
        FollowUpTyped = new TypedDate(() => FollowUpDate, date => FollowUpDate = date, () => OnPropertyChanged(nameof(HasInput)));
    }

    public SubmissionEditorKind Kind { get; }

    // The submission an edit changes; null for a new one.
    public Guid? SubmissionId { get; }

    // The packet this submission is recorded for, which joins it (#428,
    // build 13, PACKETS); null for a submission of its own.
    internal Guid? PacketId { get; set; }

    // The held stage Record and Save saves.
    public PaperStage? RequestedStage { get; }

    public bool IsEdit => Kind == SubmissionEditorKind.Edit;

    public bool IsRequired => Kind == SubmissionEditorKind.Required;

    public string Heading => IsEdit ? EditHeading : RecordHeading;

    public string SaveText => Kind switch
    {
        SubmissionEditorKind.Edit => SaveChangesText,
        SubmissionEditorKind.Required => RecordAndSaveText,
        _ => AddText,
    };

    // What Save says when this editor holds typed values.
    public string Unfinished => Kind switch
    {
        SubmissionEditorKind.Edit => EditUnfinished,
        SubmissionEditorKind.Required => RequiredUnfinished,
        _ => NewUnfinished,
    };

    // Record and Save's line: today's question (EditManuscriptForm.vb:4310-4330);
    // for a stage that needs a decision, today's "Record the submission
    // first?" (:4366-4379), whose Save then opens the decision (DECISIONS).
    public string StepLine => RequestedStage is not PaperStage stage ? string.Empty
        : ManuscriptStagePolicyService.GetRequirement(stage) == ManuscriptStageWorkflowRequirement.ActiveSubmission
            ? "PaperRoute ties " + BoardRulesStage(stage) + " to an active Journal Submission record." + Environment.NewLine + Environment.NewLine + "Record the submission details now?"
            : Decisions.DecisionTexts.RecordSubmissionFirst;

    public bool HasStepLine => StepLine.Length > 0;

    // Today's help beside the ID's label (WorkflowHelpCatalog).
    public static string IdHelp => WorkflowHelpCatalog.JournalManuscriptId;

    // The section's one Journal Library chooser, which writes into this editor.
    public JournalChooserViewModel Chooser => _section.Chooser;

    public string JournalName
    {
        get => _journalName;
        set
        {
            string typed = value ?? string.Empty;
            if (string.Equals(_journalName, typed, StringComparison.Ordinal))
            {
                return;
            }

            _journalName = typed;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasInput));
            KeepThePortalWithItsJournal();
            if (JournalProblem == JournalRequired && !string.IsNullOrWhiteSpace(typed))
            {
                JournalProblem = string.Empty;
            }
        }
    }

    // The Journal Library journal the name was chosen from, if any.
    public Guid? JournalId => _journalId;

    // Submitted; a cleared date takes back the one before. On a new
    // submission whose follow-up is not ticked, the follow-up date follows it
    // (AddSubmissionForm.vb:298-309).
    public DateTime? SubmittedDate
    {
        get => _submittedDate;
        set
        {
            if (value is not DateTime date)
            {
                OnPropertyChanged();
                return;
            }

            if (_submittedDate == date.Date)
            {
                return;
            }

            _submittedDate = date.Date;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasInput));
            if (!IsEdit && !RemindFollowUp)
            {
                FollowUpDate = _submittedDate.AddDays(FollowUpDays);
            }
        }
    }

    public bool RemindFollowUp
    {
        get => _remindFollowUp;
        set
        {
            if (SetProperty(ref _remindFollowUp, value))
            {
                OnPropertyChanged(nameof(HasInput));
            }
        }
    }

    // The follow-up date, on only while Remind me to follow up is ticked; a
    // cleared date takes back the one before.
    public DateTime? FollowUpDate
    {
        get => _followUpDate;
        set
        {
            if (value is not DateTime date)
            {
                OnPropertyChanged();
                return;
            }

            if (_followUpDate == date.Date)
            {
                return;
            }

            _followUpDate = date.Date;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasInput));
        }
    }

    // What is typed in the two date boxes and not taken yet.
    public TypedDate SubmittedTyped { get; }

    public TypedDate FollowUpTyped { get; }

    // The first date box whose text is no date; the follow-up's counts only
    // while ticked.
    internal TypedDate? RefusedDate =>
        SubmittedTyped.IsRefused ? SubmittedTyped
        : RemindFollowUp && FollowUpTyped.IsRefused ? FollowUpTyped
        : null;

    public bool HasJournalProblem => JournalProblem.Length > 0;

    public bool HasPortalProblem => PortalProblem.Length > 0;

    public bool HasUnfinishedProblem => UnfinishedProblem.Length > 0;

    // Typed values that differ from what the editor opened with, or a
    // journal typed into the chooser's form and not added yet.
    public bool HasInput =>
        Chooser.HasFormInput ||
        !string.Equals(JournalName, _opened.JournalName, StringComparison.Ordinal) ||
        _journalId != _opened.JournalId ||
        !string.Equals(ManuscriptNumber, _opened.ManuscriptNumber, StringComparison.Ordinal) ||
        SubmittedTyped.DiffersFrom(_opened.SubmittedDate) ||
        !string.Equals(PortalUrl, _opened.PortalUrl, StringComparison.Ordinal) ||
        RemindFollowUp != _opened.RemindFollowUp ||
        (RemindFollowUp && FollowUpTyped.DiffersFrom(_opened.FollowUpDate)) ||
        !string.Equals(Notes, _opened.Notes, StringComparison.Ordinal);

    // A new submission, starting at the target journal with its Journal
    // Library link and that journal's portal (EditManuscriptForm.vb:3868-3958).
    internal static SubmissionEditor ForNew(SubmissionsSection section, string journalName, Guid? journalId, string portal, DateTime today, PaperStage? requestedStage)
    {
        string name = (journalName ?? string.Empty).Trim();
        var opened = new Opened(name, journalId, string.Empty, today.Date, portal ?? string.Empty, false, today.Date.AddDays(FollowUpDays), string.Empty);
        return new SubmissionEditor(section, requestedStage is null ? SubmissionEditorKind.New : SubmissionEditorKind.Required, null, requestedStage, opened, followsJournal: true);
    }

    // The submission as it stands (AddSubmissionForm.vb:520-555).
    internal static SubmissionEditor ForEdit(SubmissionsSection section, JournalSubmission submission, DateTime today)
    {
        var opened = new Opened(
            submission.JournalName ?? string.Empty,
            submission.JournalId,
            submission.ManuscriptNumber ?? string.Empty,
            submission.SubmittedDate.Date,
            submission.PortalUrl ?? string.Empty,
            submission.FollowUpDate.HasValue,
            (submission.FollowUpDate ?? today.Date.AddDays(FollowUpDays)).Date,
            submission.Notes ?? string.Empty);
        return new SubmissionEditor(section, SubmissionEditorKind.Edit, submission.Id, null, opened, followsJournal: false);
    }

    // A journal chosen in the Journal Library chooser (Use Library...,
    // AddSubmissionForm.vb:620-700): its name and id, and its portal when the
    // portal is empty or is the standard portal of the journal chosen before.
    internal bool Choose(JournalRecord journal)
    {
        ArgumentNullException.ThrowIfNull(journal);
        if (!_section.CanChange)
        {
            return false;
        }

        string priorPortal = _journalId is Guid prior && _section.JournalById(prior) is { } priorJournal
            ? priorJournal.SubmissionPortalUrl ?? string.Empty
            : string.Empty;
        bool replacePortal = string.IsNullOrWhiteSpace(PortalUrl) ||
            (!string.IsNullOrWhiteSpace(priorPortal) && string.Equals(PortalUrl.Trim(), priorPortal.Trim(), StringComparison.OrdinalIgnoreCase));
        _journalId = journal.Id;
        JournalName = journal.Name ?? string.Empty;
        if (replacePortal)
        {
            PortalUrl = journal.SubmissionPortalUrl ?? string.Empty;
        }

        OnPropertyChanged(nameof(JournalId));
        OnPropertyChanged(nameof(HasInput));
        return true;
    }

    // Save stopped on this editor: a date box says what it needs, else the
    // line under the button.
    internal void ShowUnfinished()
    {
        RefusedDate?.ShowProblem();
        UnfinishedProblem = HasInput && RefusedDate is null ? Unfinished : string.Empty;
    }

    // The dates typed are taken; text that is no date stays.
    internal void TakeDates()
    {
        SubmittedTyped.Take();
        if (RemindFollowUp)
        {
            FollowUpTyped.Take();
        }
    }

    // The checks and the submission they allow, as today's SaveSubmission
    // builds it (AddSubmissionForm.vb:705-830): null, with the first problem
    // shown under its field, when a check fails.
    internal JournalSubmission? Build(JournalSubmission? existing, IEnumerable<JournalRecord> journals)
    {
        JournalProblem = string.Empty;
        PortalProblem = string.Empty;
        UnfinishedProblem = string.Empty;
        if (string.IsNullOrWhiteSpace(JournalName))
        {
            JournalProblem = JournalRequired;
            _section.RequestFocus(SubmissionFocus.Journal);
            return null;
        }

        if (!SubmittedTyped.TakeOrAsk())
        {
            return null;
        }

        string portal;
        try
        {
            portal = UrlSafetyService.NormalizeOptionalHttpUrl(PortalUrl, PortalFieldName);
        }
        catch (ArgumentException ex)
        {
            PortalProblem = ex.Message + " " + LeaveBlank;
            _section.RequestFocus(SubmissionFocus.Portal);
            return null;
        }

        if (RemindFollowUp && !FollowUpTyped.TakeOrAsk())
        {
            return null;
        }

        string name = JournalName.Trim();
        Guid? journalId = _journalId;
        if (journalId is Guid linkedId)
        {
            string original = existing is null ? _initialJournalName : (existing.JournalName ?? string.Empty).Trim();
            if (!string.Equals(original, name, StringComparison.CurrentCultureIgnoreCase))
            {
                JournalRecord? linked = journals.FirstOrDefault(journal => journal is not null && journal.Id == linkedId);
                if (linked is null || !string.Equals(linked.Name, name, StringComparison.CurrentCultureIgnoreCase))
                {
                    journalId = null;
                }
            }
        }

        // An edit keeps every child list of the submission (a clone of it).
        JournalSubmission built = existing is null ? new JournalSubmission() : ManuscriptCloneService.CloneSubmission(existing);
        built.JournalName = name;
        built.JournalId = journalId;
        built.ManuscriptNumber = (ManuscriptNumber ?? string.Empty).Trim();
        built.SubmittedDate = _submittedDate.Date;
        built.FollowUpDate = RemindFollowUp ? _followUpDate.Date : null;
        built.PortalUrl = portal;
        built.Notes = (Notes ?? string.Empty).Trim();
        if (existing is null)
        {
            ChronologyProvenanceService.StampCreated(built);
        }
        else
        {
            ChronologyProvenanceService.StampModified(built);
        }

        return built;
    }

    // Add Submission, Save Changes, or Record and Save.
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task Save() => _section.CommitAsync(this);

    private bool CanSave() => _section.CanChange;

    // Cancel: nothing is written; a Record and Save's stage stays held.
    [RelayCommand]
    private void Cancel() => _section.CancelEditor(this);

    internal void NotifyCommands() => SaveCommand.NotifyCanExecuteChanged();

    // The journal problem from a packet that uses this submission
    // (SubmissionReadinessValidationService), in the core's words.
    internal void ShowJournalProblem(string message)
    {
        JournalProblem = message;
        _section.RequestFocus(SubmissionFocus.Journal);
    }

    partial void OnPortalUrlChanged(string value)
    {
        if (HasPortalProblem && string.IsNullOrWhiteSpace(value))
        {
            PortalProblem = string.Empty;
        }
    }

    // A portal filled in from the journal the editor opened with belongs to
    // that journal: it goes when the name is changed to another one, and
    // comes back if the name is changed back. A portal typed or chosen since
    // then stays.
    private void KeepThePortalWithItsJournal()
    {
        if (string.IsNullOrWhiteSpace(_initialPortal))
        {
            return;
        }

        bool namesItsJournal = string.Equals(_initialJournalName, JournalName.Trim(), StringComparison.CurrentCultureIgnoreCase);
        if (!namesItsJournal && string.Equals((PortalUrl ?? string.Empty).Trim(), _initialPortal.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            PortalUrl = string.Empty;
        }
        else if (namesItsJournal && string.IsNullOrWhiteSpace(PortalUrl))
        {
            PortalUrl = _initialPortal;
        }
    }

    // "Under Review", "In Press": today's FormatStageForPrompt.
    private static string BoardRulesStage(PaperStage stage) => BoardRules.FormatStage(stage);

    // What the editor opened with.
    private sealed record Opened(
        string JournalName,
        Guid? JournalId,
        string ManuscriptNumber,
        DateTime SubmittedDate,
        string PortalUrl,
        bool RemindFollowUp,
        DateTime FollowUpDate,
        string Notes);
}
