using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Shared;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;

// What the decision editor was opened for.
public enum DecisionEditorKind
{
    // + Add Decision, or Set / Edit... with no decision yet: a new decision.
    New,

    // Edit Decision, or Edit... on the latest decision.
    Edit,

    // Save stopped on a held stage that needs a decision: a new decision
    // whose button records it and finishes the Save (Record and Save).
    Required,
}

// Where the editor's view puts the keyboard when the editor asks.
public enum DecisionEditorFocus
{
    Decision,
    Save,
}

// The place an editor is open in, which keeps or drops what it built: the
// Editorial History (DecisionsList) or the Overview's revision deadline
// (RevisionDeadlineEditing).
internal interface IDecisionHost
{
    // The working copy may change now: a record is loaded, the library can
    // be saved, and no save writes and no library work runs.
    bool CanChange { get; }

    Task CommitAsync(DecisionEditor editor);

    void Cancel(DecisionEditor editor);
}

// Today's Record / Edit Editorial Decision window (AddDecisionForm.vb) in
// place: the same fields in the same order (Decision, Decision date,
// Revision deadline with Set deadline, the notes), the same defaults (the
// first decision, today, a deadline thirty days ahead and off) and the same
// check, shown beside the buttons. Nothing reaches the working copy until
// its button (Add Decision, Save Changes, or Record and Save) builds the
// decision, as today's OK did; Cancel drops what was typed. Typed values
// that differ from what it opened with are its place's pending input. Read
// Decision Letter fills it, under a banner, in DecisionEditor.Letter.cs (#422).
public sealed partial class DecisionEditor : ObservableObject
{
    private readonly IDecisionHost _host;
    private readonly Opened _opened;
    private DateTime _decisionDate;
    private DateTime _deadlineDate;
    private DecisionEditorFocus? _focusWanted;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private DecisionChoice? _selectedChoice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private bool _isDeadlineSet;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _notes;

    // Beside the buttons: what to fix before the decision can be kept.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCheckText))]
    private string _checkText = string.Empty;

    // Save stopped on this editor's typed values.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnfinishedProblem))]
    private string _unfinishedProblem = string.Empty;

    private DecisionEditor(IDecisionHost host, DecisionEditorKind kind, Guid submissionId, EditorialDecisionEvent? existing, PaperStage? requestedStage, Opened opened, string field)
    {
        _host = host;
        Kind = kind;
        SubmissionId = submissionId;
        DecisionId = existing?.Id;
        Existing = existing;
        RequestedStage = requestedStage;
        Field = field;
        _opened = opened;
        _selectedChoice = opened.Choice;
        _decisionDate = opened.DecisionDate;
        _isDeadlineSet = opened.IsDeadlineSet;
        _deadlineDate = opened.DeadlineDate;
        _notes = opened.Notes;
        DecisionDateTyped = new TypedDate(() => DecisionDate, date => DecisionDate = date, () => OnPropertyChanged(nameof(HasInput)));
        DeadlineTyped = new TypedDate(() => DeadlineDate, date => DeadlineDate = date, () => OnPropertyChanged(nameof(HasInput)));
    }

    // Asked by the editor for the keyboard; the view takes it once shown.
    public event EventHandler? FocusRequested;

    public DecisionEditorKind Kind { get; }

    // The submission the decision belongs to.
    public Guid SubmissionId { get; }

    // The decision an edit changes; null for a new one.
    public Guid? DecisionId { get; }

    // The held stage Record and Save saves.
    public PaperStage? RequestedStage { get; }

    // The name Save's problem goes by, and the Save button's automation id
    // after "Manuscript.", so the page's view finds it.
    public string Field { get; }

    public string SaveAutomationId => "Manuscript." + Field;

    public bool IsEdit => Kind == DecisionEditorKind.Edit;

    public bool IsRequired => Kind == DecisionEditorKind.Required;

    public string Heading => IsEdit ? DecisionTexts.EditHeading : DecisionTexts.RecordHeading;

    public string SaveText => Kind switch
    {
        DecisionEditorKind.Edit => DecisionTexts.SaveChangesText,
        DecisionEditorKind.Required => DecisionTexts.RecordAndSaveText,
        _ => DecisionTexts.AddDecisionText,
    };

    // What Save says when this editor holds typed values.
    public string Unfinished => Kind switch
    {
        DecisionEditorKind.Edit => DecisionTexts.EditUnfinished,
        DecisionEditorKind.Required => DecisionTexts.RequiredUnfinished,
        _ => DecisionTexts.NewUnfinished,
    };

    // Record and Save's line: what the held stage needs, in today's words.
    public string StepLine => RequestedStage is PaperStage stage ? DecisionTexts.Needed(stage) : string.Empty;

    public bool HasStepLine => StepLine.Length > 0;

    public IReadOnlyList<DecisionChoice> Choices => DecisionTexts.Choices;

    // The decision date; a cleared date takes back the one before.
    public DateTime? DecisionDate
    {
        get => _decisionDate;
        set
        {
            if (value is not DateTime date)
            {
                OnPropertyChanged();
                return;
            }

            if (_decisionDate == date.Date)
            {
                return;
            }

            _decisionDate = date.Date;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasInput));
            FollowTheDecisionDate();
        }
    }

    // The revision deadline, on only while Set deadline is ticked; a cleared
    // date takes back the one before.
    public DateTime? DeadlineDate
    {
        get => _deadlineDate;
        set
        {
            if (value is not DateTime date)
            {
                OnPropertyChanged();
                return;
            }

            if (_deadlineDate == date.Date)
            {
                return;
            }

            _deadlineDate = date.Date;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasInput));
        }
    }

    // What is typed in the two date boxes and not taken yet.
    public TypedDate DecisionDateTyped { get; }

    public TypedDate DeadlineTyped { get; }

    // The first date box whose text is no date; the deadline's counts only
    // while ticked.
    internal TypedDate? RefusedDate =>
        DecisionDateTyped.IsRefused ? DecisionDateTyped
        : IsDeadlineSet && DeadlineTyped.IsRefused ? DeadlineTyped
        : null;

    public bool HasCheckText => CheckText.Length > 0;

    public bool HasUnfinishedProblem => UnfinishedProblem.Length > 0;

    // Typed values that differ from what the editor opened with.
    public bool HasInput =>
        SelectedChoice != _opened.Choice ||
        DecisionDateTyped.DiffersFrom(_opened.DecisionDate) ||
        IsDeadlineSet != _opened.IsDeadlineSet ||
        (IsDeadlineSet && DeadlineTyped.DiffersFrom(_opened.DeadlineDate)) ||
        !string.Equals(Notes, _opened.Notes, StringComparison.Ordinal);

    // The decision as an edit found it; null for a new one.
    internal EditorialDecisionEvent? Existing { get; }

    // A new decision (AddDecisionForm.New): the first decision, today, and a
    // deadline thirty days ahead, off.
    internal static DecisionEditor ForNew(IDecisionHost host, Guid submissionId, DateTime today, PaperStage? requestedStage, string field)
    {
        var opened = new Opened(DecisionTexts.Choices[0], today.Date, false, today.Date.AddDays(DecisionTexts.DeadlineDays), string.Empty);
        return new DecisionEditor(host, requestedStage is null ? DecisionEditorKind.New : DecisionEditorKind.Required, submissionId, null, requestedStage, opened, field);
    }

    // The decision as it stands (LoadExistingDecision, AddDecisionForm.vb:314-349).
    internal static DecisionEditor ForEdit(IDecisionHost host, Guid submissionId, EditorialDecisionEvent decision, DateTime today, string field)
    {
        ArgumentNullException.ThrowIfNull(decision);
        var opened = new Opened(
            DecisionTexts.Choices.FirstOrDefault(choice => choice.Decision == decision.Decision) ?? DecisionTexts.Choices[0],
            decision.DecisionDate.Date,
            decision.RevisionDeadline.HasValue,
            (decision.RevisionDeadline ?? today.Date.AddDays(DecisionTexts.DeadlineDays)).Date,
            decision.Notes ?? string.Empty);
        return new DecisionEditor(host, DecisionEditorKind.Edit, submissionId, decision, null, opened, field);
    }

    // The keyboard asked for, if the view has not taken it yet.
    public DecisionEditorFocus? TakeFocusWanted()
    {
        DecisionEditorFocus? wanted = _focusWanted;
        _focusWanted = null;
        return wanted;
    }

    internal void RequestFocus(DecisionEditorFocus part)
    {
        _focusWanted = part;
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    // Save stopped on this editor: a date box says what it needs, else the
    // line under the button.
    internal void ShowUnfinished()
    {
        RefusedDate?.ShowProblem();
        UnfinishedProblem = HasInput && RefusedDate is null ? Unfinished : string.Empty;
    }

    // Where Save stopped: the date box whose text is no date, else the button.
    internal void FocusWhereItStopped()
    {
        if (RefusedDate is { } refused)
        {
            refused.RequestFocus();
        }
        else
        {
            RequestFocus(DecisionEditorFocus.Save);
        }
    }

    // The dates typed are taken; text that is no date stays.
    internal void TakeDates()
    {
        DecisionDateTyped.Take();
        if (IsDeadlineSet)
        {
            DeadlineTyped.Take();
        }
    }

    // Today's check and the decision it allows (SaveDecision,
    // AddDecisionForm.vb:605-681): null, with the check shown, when no
    // decision is chosen. An edit keeps its id, its stamps and where it came
    // from, and is stamped as modified; a new one is stamped as created.
    internal EditorialDecisionEvent? Build()
    {
        UnfinishedProblem = string.Empty;
        if (SelectedChoice is not { } choice)
        {
            CheckText = DecisionTexts.ChooseDecision;
            RequestFocus(DecisionEditorFocus.Decision);
            return null;
        }

        CheckText = string.Empty;
        if (!DecisionDateTyped.TakeOrAsk() || (IsDeadlineSet && !DeadlineTyped.TakeOrAsk()))
        {
            return null;
        }

        var built = new EditorialDecisionEvent
        {
            DecisionDate = _decisionDate.Date,
            Decision = choice.Decision,
            RevisionDeadline = IsDeadlineSet ? _deadlineDate.Date : null,
            Notes = (Notes ?? string.Empty).Trim(),
        };
        if (Existing is { } existing)
        {
            built.Id = existing.Id;
            built.RecordedAtUtc = existing.RecordedAtUtc;
            built.LastModifiedAtUtc = existing.LastModifiedAtUtc;
            built.Suggestion = existing.Suggestion;
            ChronologyProvenanceService.StampModified(built);
        }
        else
        {
            built.Suggestion = _suggestion;
            ChronologyProvenanceService.StampCreated(built);
        }

        return built;
    }

    // Add Decision, Save Changes, or Record and Save.
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task Save() => _host.CommitAsync(this);

    private bool CanSave() => _host.CanChange;

    // Cancel: nothing is written; a Record and Save's stage stays held.
    [RelayCommand]
    private void Cancel() => _host.Cancel(this);

    internal void NotifyCommands() => SaveCommand.NotifyCanExecuteChanged();

    // Choosing a decision clears the check (cmbDecision.SelectedIndexChanged).
    partial void OnSelectedChoiceChanged(DecisionChoice? value) => CheckText = string.Empty;

    // What the editor opened with.
    private sealed record Opened(DecisionChoice? Choice, DateTime DecisionDate, bool IsDeadlineSet, DateTime DeadlineDate, string Notes);
}
