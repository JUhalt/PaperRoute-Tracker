using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;

// Where the Editorial History's view puts the keyboard when it asks.
public enum DecisionsFocus
{
    // + Add Decision.
    Add,

    // The list, on its selected row.
    List,
}

// The selected submission's Editorial History tab (#427, build 12,
// DECISIONS; target map rows 20 and 86), in place of today's tab
// (SubmissionDetailsForm.vb:992-1495): the help line, Edit Decision and
// Delete Decision while a decision is selected, + Add Decision, the list of
// decisions beside the selected one's details, and Record / Edit Editorial
// Decision (AddDecisionForm.vb) in place of the details box (DecisionEditor).
//
// Every change goes through the frame's working copy (Copy.Edit), so Save
// writes it and Discard drops it; rows hold ids, and a new record, a discard
// or a save closes the editor. A Save whose held stage needs a decision
// stops before writing anything and opens a new decision here with "Record
// and Save" (OpenRequired): it records the decision and finishes the Save;
// its Cancel writes nothing and the stage stays held.
//
// While the library is read-only, or a save writes, or library work runs,
// every control that writes is off and says why (the section's WhyNoWrite),
// and refuses when it runs anyway.
public sealed partial class DecisionsList : ObservableObject, IDecisionHost
{
    // Save stopped on the editor's typed values, under this name.
    public const string EditorField = "Submissions.Decisions.Editor";

    private readonly ManuscriptEditorViewModel _frame;
    private readonly SubmissionsSection _section;
    private readonly Dictionary<Guid, DecisionRow> _rows = [];
    private Guid? _submissionId;
    private DecisionRow? _selected;
    private DecisionEditor? _editor;
    private string _message = string.Empty;

    internal DecisionsList(ManuscriptEditorViewModel frame, SubmissionsSection section)
    {
        _frame = frame;
        _section = section;
        frame.PropertyChanged += OnFrameChanged;
        frame.ProblemFocusRequested += OnProblemFocusRequested;
        frame.Editors.Join(this, nameof(Editor), () => IsEditing, PageEditors.FinishOrCancel(SubmissionsSection.SectionKey));
    }

    // The view moves the keyboard as asked, once laid out.
    public event EventHandler<DecisionsFocus>? FocusRequested;

    // The submission's decisions, in its order, as today's list.
    public SyncedCollection<DecisionRow> Rows { get; } = [];

    public bool HasDecisions => Rows.Count > 0;

    // Today's help line over the list.
    public string HelpText => Rows.Count == 0 ? DecisionTexts.NoDecisionsHelp : DecisionTexts.SelectHelp;

    // The row selected, kept by id; none at first, as today.
    public DecisionRow? SelectedRow
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value))
            {
                return;
            }

            if (value is null && IsEditing && _selected is not null)
            {
                // The list keeps its row while the editor is open.
                OnPropertyChanged();
                return;
            }

            _selected = value;
            Message = string.Empty;
            OnPropertyChanged();
            RaiseDetails();
            NotifyCommands();
        }
    }

    public bool HasSelection => SelectedRow is not null;

    // The details box: the selected decision's, else today's line.
    public string DetailsText =>
        Selected() is { } decision ? DecisionTexts.Details(decision)
        : Rows.Count == 0 ? DecisionTexts.NoDecisionsDetails
        : DecisionTexts.SelectDetails;

    // The editor open in place of the details box, if any.
    public DecisionEditor? Editor
    {
        get => _editor;
        private set
        {
            DecisionEditor? old = _editor;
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
                OnPropertyChanged(nameof(ShowsDetails));
                OnPropertyChanged(nameof(IsListEnabled));
            }
        }
    }

    public bool IsEditing => Editor is not null;

    public bool ShowsDetails => !IsEditing;

    // The list is not changed while the editor is open, as today's dialog was modal.
    public bool IsListEnabled => !IsEditing;

    // Why Delete was refused: reviewer responses use the decision, in the
    // core's words (today a message box, "Decision Has Reviewer Responses").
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

    // Why a control that writes is off now, as the section says it.
    public string WhyNoWrite => _section.WhyNoWrite;

    // Why a button that opens the editor or changes the list is off now.
    public string WhyOff => _section.WhyOff;

    public bool CanChange => _section.CanChange;

    // The submission shown, as the section's list selects it.
    internal void Show(Guid? submissionId)
    {
        if (_submissionId == submissionId)
        {
            return;
        }

        _submissionId = submissionId;
        CloseEditor();
        _selected = null;
        Message = string.Empty;
        Refresh();
    }

    // After the copy's Changed: rows reconciled by id, the selection kept.
    internal void Refresh()
    {
        List<EditorialDecisionEvent> decisions = _submissionId is Guid id && DecisionSteps.Find(_frame.Copy.Working, id) is { } submission
            ? [.. (submission.Decisions ?? []).Where(item => item is not null)]
            : [];
        var wanted = new List<DecisionRow>(decisions.Count);
        var kept = new HashSet<Guid>();
        foreach (EditorialDecisionEvent decision in decisions)
        {
            if (!kept.Add(decision.Id))
            {
                continue;
            }

            if (!_rows.TryGetValue(decision.Id, out DecisionRow? row))
            {
                row = new DecisionRow(decision.Id);
                _rows[decision.Id] = row;
            }

            row.Show(decision);
            wanted.Add(row);
        }

        foreach (Guid gone in _rows.Keys.Where(item => !kept.Contains(item)).ToList())
        {
            _rows.Remove(gone);
        }

        Rows.SyncInto(wanted, int.MaxValue);
        if (Editor is { } open && (_submissionId != open.SubmissionId || (open.DecisionId is Guid editing && !kept.Contains(editing))))
        {
            CloseEditor();
        }

        if (_selected is not null && !_rows.ContainsKey(_selected.Id))
        {
            _selected = null;
        }

        OnPropertyChanged(nameof(SelectedRow));
        OnPropertyChanged(nameof(HasDecisions));
        OnPropertyChanged(nameof(HelpText));
        RaiseDetails();
        FollowLetter();
        NotifyCommands();
    }

    // A new record, a discard, a save, or a No on leaving: the editor closes.
    internal void Clear()
    {
        CloseEditor();
        Message = string.Empty;
    }

    internal bool HasPendingInput() => Editor?.HasInput == true;

    internal void AddProblems(List<FieldProblem> found)
    {
        if (Editor is { HasInput: true } editor)
        {
            found.Add(new FieldProblem(EditorField, editor.RefusedDate?.Message ?? editor.Unfinished));
        }
    }

    // Save (step 3): an editor with nothing typed closes; one with typed
    // values stays and is a problem.
    internal void CloseIfUntouched()
    {
        Editor?.TakeDates();
        if (Editor is { HasInput: false })
        {
            CloseEditor();
        }
    }

    // + Add Decision (AddDecision, SubmissionDetailsForm.vb:1270-1282).
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private void Add() => StartAdd();

    // Edit Decision, or a double-click on a row (EditSelectedDecision, :1385-1440).
    [RelayCommand(CanExecute = nameof(CanUseSelected))]
    private void Edit()
    {
        if (!CanUseSelected() || _submissionId is not Guid submissionId || Selected() is not { } decision)
        {
            return;
        }

        Message = string.Empty;
        Editor = DecisionEditor.ForEdit(this, submissionId, decision, Today, EditorField);
        NotifyCommands();
        Editor.RequestFocus(DecisionEditorFocus.Decision);
    }

    // Delete Decision (DeleteSelectedDecision, :1443-1495): refused, in the
    // core's words, while reviewer responses use the decision; else today's
    // question, default No, and on Yes the decision leaves the working copy
    // and the stage is put right from what is left.
    [RelayCommand(CanExecute = nameof(CanUseSelected))]
    private async Task Delete()
    {
        if (!CanUseSelected() || _submissionId is not Guid submissionId ||
            DecisionSteps.Find(_frame.Copy.Working, submissionId) is not { } submission || Selected() is not { } decision)
        {
            return;
        }

        try
        {
            ReviewerResponseService.EnsureDecisionCanBeRemoved(submission, decision.Id);
        }
        catch (InvalidOperationException ex)
        {
            Message = ex.Message;
            return;
        }

        Message = string.Empty;
        Guid decisionId = decision.Id;
        int token = _frame.Copy.Token;
        if (!await _frame.PageInteractions.ConfirmDeleteDecisionAsync(DecisionTexts.DeleteQuestion(decision)) || !CanChange)
        {
            return;
        }

        if (_frame.Copy.Edit(token, working => DecisionSteps.Remove(working, submissionId, decisionId)))
        {
            RequestFocus(Rows.Count > 0 ? DecisionsFocus.List : DecisionsFocus.Add);
        }
    }

    // A new decision for the submission shown: + Add Decision, and the
    // revision deadline's Set / Edit... with no decision yet.
    internal void StartAdd()
    {
        if (!CanOpen() || _submissionId is not Guid submissionId)
        {
            return;
        }

        Message = string.Empty;
        Editor = DecisionEditor.ForNew(this, submissionId, Today, requestedStage: null, EditorField);
        NotifyCommands();
        Editor.RequestFocus(DecisionEditorFocus.Decision);
    }

    // Save stopped on a held stage that needs a decision: a new decision for
    // the submission shown, with Record and Save. An editor already open
    // with typed values stays, so nothing typed is lost.
    internal void OpenRequired(PaperStage stage)
    {
        if (Editor is { HasInput: true } typed)
        {
            typed.RequestFocus(DecisionEditorFocus.Save);
            return;
        }

        CloseEditor();
        if (!CanChange || _submissionId is not Guid submissionId)
        {
            return;
        }

        Editor = DecisionEditor.ForNew(this, submissionId, Today, stage, EditorField);
        NotifyCommands();
        Editor.RequestFocus(DecisionEditorFocus.Decision);
    }

    // The editor's button: the decision built, then added (with the stage
    // put right from it) or put in place of the one edited. Record and Save
    // then holds the stage chosen again and finishes the Save.
    async Task IDecisionHost.CommitAsync(DecisionEditor editor)
    {
        if (!CanChange || !ReferenceEquals(editor, Editor))
        {
            return;
        }

        Manuscript working = _frame.Copy.Working;
        if (DecisionSteps.Find(working, editor.SubmissionId) is null ||
            (editor.DecisionId is Guid editing && DecisionSteps.FindDecision(working, editor.SubmissionId, editing) is null))
        {
            CloseEditor();
            return;
        }

        if (editor.Build() is not { } built)
        {
            return;
        }

        // The decision step of Read Decision Letter: with its comments, or not at all (#422).
        if (_letterStep is { } step && ReferenceEquals(step.Editor, editor))
        {
            RecordFromLetter(step, built);
            return;
        }

        // The stage held now, which a step that changes the stage drops
        // (WorkingCopy.FollowAStepsStage): Record and Save holds it again.
        PaperStage? held = _frame.Copy.HeldStage;
        Guid submissionId = editor.SubmissionId;
        bool kept = _frame.Copy.Edit(changing =>
        {
            if (editor.IsEdit)
            {
                DecisionSteps.Replace(changing, submissionId, built, reconcileWhenNotApplied: true);
            }
            else
            {
                DecisionSteps.Add(changing, submissionId, built, reconcile: editor.IsRequired);
            }
        });
        if (!kept)
        {
            return;
        }

        CloseEditor();
        if (_rows.TryGetValue(built.Id, out DecisionRow? row))
        {
            SelectedRow = row;
        }

        RequestFocus(DecisionsFocus.List);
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
    void IDecisionHost.Cancel(DecisionEditor editor)
    {
        if (!ReferenceEquals(editor, Editor))
        {
            return;
        }

        // The decision step of Read Decision Letter goes back to the letter's proposals (#422).
        bool backToTheLetter = _letterStep is not null;
        CloseEditor();
        if (backToTheLetter)
        {
            Letter.FocusThePanel();
            return;
        }

        RequestFocus(Rows.Count > 0 ? DecisionsFocus.List : DecisionsFocus.Add);
    }

    internal void NotifyCommands()
    {
        OnPropertyChanged(nameof(WhyNoWrite));
        OnPropertyChanged(nameof(WhyOff));
        AddCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        NotifyLetter();
        Editor?.NotifyCommands();
    }

    private static DateTime Today => CoreClock.Now.Date;

    // Off while any editor of the page is open (PageEditors), so that opening
    // one never drops what was typed into another and two never hold one
    // decision.
    private bool CanOpen() => CanChange && _submissionId is not null && !_frame.Editors.IsAnyOpen;

    private bool CanUseSelected() => CanOpen() && SelectedRow is not null;

    private EditorialDecisionEvent? Selected() =>
        SelectedRow is { } row && _submissionId is Guid id ? DecisionSteps.FindDecision(_frame.Copy.Working, id, row.Id) : null;

    private void RequestFocus(DecisionsFocus part) => FocusRequested?.Invoke(this, part);

    private void CloseEditor()
    {
        if (Editor is null)
        {
            return;
        }

        Editor = null;
        NotifyCommands();
        RaiseDetails();
        _section.NotePendingInput();

        // Closed by anything but its Add Decision, the decision step of Read
        // Decision Letter adds nothing, and the letter's proposals stay (#422).
        EndLetterStep(StageOutcome.Refused(NotAdded));
    }

    private void RaiseDetails()
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(DetailsText));
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DecisionEditor.HasInput))
        {
            _section.NotePendingInput();
        }
    }

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ManuscriptEditorViewModel.IsLoaded):
                FollowLetter();
                NotifyCommands();
                break;

            case nameof(ManuscriptEditorViewModel.IsInputBlocked):
            case nameof(ManuscriptEditorViewModel.IsSaving):
            case nameof(ManuscriptEditorViewModel.IsLibraryBusy):
                NotifyCommands();
                break;

            case nameof(ManuscriptEditorViewModel.Problems):
                Editor?.ShowUnfinished();
                break;
        }
    }

    // Save stopped on the editor's typed values: the section is shown, and
    // the keyboard goes where the editor stopped: its button, or a date box.
    private void OnProblemFocusRequested(object? sender, FieldProblem problem)
    {
        if (problem.Field == EditorField && Editor is { } editor)
        {
            _frame.ShowSection(SubmissionsSection.SectionKey);
            _section.ShowDecisionsTab();
            editor.FocusWhereItStopped();
        }
    }
}
