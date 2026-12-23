using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;

// The Overview's Revision deadline line made editable in place (#427, build
// 12, DECISIONS; target map row 86 "The Overview's revision deadline edits
// the latest decision's deadline in place"): today's Set / Edit...
// (OpenRevisionDeadlineEditor, EditManuscriptForm.vb:2515-2633), off unless
// the stage shown is Revision. With no submission it says, in today's words,
// that the submission comes first; with no decision on the latest submission
// it opens a new decision (Add Decision), else that decision (Save Changes),
// in the decision editor under the line. What it keeps goes into the working
// copy through the edit door, as today's dialog OK did, and is saved by the
// page's Save.
public sealed partial class RevisionDeadlineEditing : ObservableObject, IDecisionHost
{
    // Save stopped on the editor's typed values, under this name.
    public const string EditorField = "Overview.RevisionDeadline.Editor";

    // The button's two texts (RefreshRevisionDeadlineDisplay, :2426-2512).
    public const string SetEditText = "Set / Edit...";

    public const string EditText = "Edit...";

    private readonly ManuscriptEditorViewModel _frame;
    private readonly string _sectionKey;
    private DecisionEditor? _editor;
    private string _notice = string.Empty;

    internal RevisionDeadlineEditing(ManuscriptEditorViewModel frame, string sectionKey)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frame = frame;
        _sectionKey = sectionKey;
        frame.PropertyChanged += OnFrameChanged;
        frame.ProblemFocusRequested += OnProblemFocusRequested;
        if (Submissions is { } submissions)
        {
            submissions.PropertyChanged += OnSubmissionsChanged;
        }
    }

    // Raised when the editor's typed values begin or end.
    public event EventHandler? PendingChanged;

    // The editor closed: the keyboard goes back to Set / Edit...; the view takes it.
    public event EventHandler? ButtonFocusRequested;

    // The decision editor open under the line, if any.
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
                OnPropertyChanged(nameof(ShowsButton));
                PendingChanged?.Invoke(this, EventArgs.Empty);
                Submissions?.DecisionEditorChanged();
            }
        }
    }

    public bool IsEditing => Editor is not null;

    public bool ShowsButton => !IsEditing;

    // "Edit..." for a decision's own deadline on Revision, else "Set / Edit...".
    public string ButtonText =>
        StageShown() == PaperStage.Revision && LatestDecision()?.RevisionDeadline is not null ? EditText : SetEditText;

    // Under the line: the submission comes first (today's message box,
    // "Journal Submission Required").
    public string Notice
    {
        get => _notice;
        private set
        {
            if (SetProperty(ref _notice, value))
            {
                OnPropertyChanged(nameof(HasNotice));
            }
        }
    }

    public bool HasNotice => Notice.Length > 0;

    // Why Set / Edit... is off and the stage is Revision: the library cannot
    // be written now. Off the Revision stage the line already says why.
    public string Hint =>
        StageShown() == PaperStage.Revision && !CanChange ? WhyNoWrite : string.Empty;

    public bool CanChange => _frame.IsLoaded && !_frame.IsReadOnly && !_frame.IsInputBlocked && !_frame.IsSaving;

    private string WhyNoWrite =>
        _frame.IsReadOnly || !_frame.IsLoaded ? (_frame.WhyReadOnly is { Length: > 0 } line ? line : LibraryWrites.ReadOnlyLine)
        : LibrarySaveReport.SavingText;

    // After the copy's Changed: the button and its text follow the stage
    // shown; an editor whose decision or submission went closes.
    internal void Refresh()
    {
        if (Editor is { } open && (DecisionSteps.Find(_frame.Copy.Working, open.SubmissionId) is null ||
            (open.DecisionId is Guid editing && DecisionSteps.FindDecision(_frame.Copy.Working, open.SubmissionId, editing) is null)))
        {
            CloseEditor();
        }

        // Today's message went with its box: the line goes off the Revision
        // stage, and once there is a submission.
        if (StageShown() != PaperStage.Revision || ManuscriptAttentionService.GetLatestSubmission(_frame.Copy.Working) is not null)
        {
            Notice = string.Empty;
        }

        NotifyCommands();
    }

    // A new record, a discard, a save, or a No on leaving: the editor closes.
    internal void Clear()
    {
        CloseEditor();
        Notice = string.Empty;
    }

    internal bool HasPendingInput() => Editor?.HasInput == true;

    internal void AddProblems(List<FieldProblem> found)
    {
        if (Editor is { HasInput: true } editor)
        {
            found.Add(new FieldProblem(EditorField, editor.RefusedDate?.Message ?? editor.Unfinished));
        }
    }

    internal void CloseIfUntouched()
    {
        Editor?.TakeDates();
        if (Editor is { HasInput: false })
        {
            CloseEditor();
        }
    }

    // Set / Edit...: the latest submission's latest decision, else a new one;
    // with no submission, today's message, here a line under the button.
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private void Open()
    {
        if (!CanOpen())
        {
            return;
        }

        Manuscript working = _frame.Copy.Working;
        if (ManuscriptAttentionService.GetLatestSubmission(working) is not { } latest)
        {
            Notice = DecisionTexts.SubmissionFirst;
            return;
        }

        Notice = string.Empty;
        Editor = ManuscriptAttentionService.GetLatestDecision(latest) is { } decision
            ? DecisionEditor.ForEdit(this, latest.Id, decision, Today, EditorField)
            : DecisionEditor.ForNew(this, latest.Id, Today, requestedStage: null, EditorField);
        NotifyCommands();
        Editor.RequestFocus(DecisionEditorFocus.Decision);
    }

    // Off while an editor of the Submissions section is open (its list is
    // off then), and the other way round (SubmissionsSection.
    // IsOverviewDeadlineEditing), as today's dialogs were modal: two editors
    // never hold one decision, so keeping one never undoes what was kept in
    // the other, and a decision or submission deleted there never closes
    // this editor with what was typed in it. Off beside a requirement's
    // notes too (READINESS), and while the Overview's Links card has a link
    // open in its editor (TAGSLINKS).
    private bool CanOpen() => CanChange && Editor is null && StageShown() == PaperStage.Revision && Submissions is not { IsListEnabled: false } && !_frame.IsReadinessEditing && !IsEditingLink;

    private bool IsEditingLink => _frame.Sections?.OfType<Overview.OverviewSection>().FirstOrDefault()?.IsEditingLink == true;

    private SubmissionsSection? Submissions => _frame.Sections?.OfType<SubmissionsSection>().FirstOrDefault();

    // Add Decision or Save Changes: the decision added to the latest
    // submission, or put in place of the one edited, and the manuscript put
    // right from it (EditManuscriptForm.vb:2576-2623).
    Task IDecisionHost.CommitAsync(DecisionEditor editor)
    {
        if (!CanChange || !ReferenceEquals(editor, Editor))
        {
            return Task.CompletedTask;
        }

        if (editor.Build() is not { } built)
        {
            return Task.CompletedTask;
        }

        Guid submissionId = editor.SubmissionId;
        bool kept = _frame.Copy.Edit(changing =>
        {
            if (editor.IsEdit)
            {
                DecisionSteps.Replace(changing, submissionId, built, reconcileWhenNotApplied: false);
            }
            else
            {
                DecisionSteps.Add(changing, submissionId, built, reconcile: false);
            }
        });
        if (kept)
        {
            CloseEditor();
            RequestButtonFocus();
        }

        return Task.CompletedTask;
    }

    void IDecisionHost.Cancel(DecisionEditor editor)
    {
        if (!ReferenceEquals(editor, Editor))
        {
            return;
        }

        CloseEditor();
        RequestButtonFocus();
    }

    private static DateTime Today => CoreClock.Now.Date;

    private void RequestButtonFocus() => ButtonFocusRequested?.Invoke(this, EventArgs.Empty);

    private PaperStage StageShown() => _frame.Copy.HeldStage ?? _frame.Copy.Working.CurrentStage;

    private EditorialDecisionEvent? LatestDecision() =>
        ManuscriptAttentionService.GetLatestDecision(ManuscriptAttentionService.GetLatestSubmission(_frame.Copy.Working));

    private void CloseEditor()
    {
        if (Editor is null)
        {
            return;
        }

        Editor = null;
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(ButtonText));
        OnPropertyChanged(nameof(Hint));
        OpenCommand.NotifyCanExecuteChanged();
        Editor?.NotifyCommands();
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DecisionEditor.HasInput))
        {
            PendingChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ManuscriptEditorViewModel.IsLoaded):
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

    // An editor of the Submissions section, or a requirement's notes
    // (SubmissionsSection.ReadinessEditorChanged), opened or closed.
    private void OnSubmissionsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SubmissionsSection.IsListEnabled))
        {
            NotifyCommands();
        }
    }

    // Save stopped on the editor's typed values: the Overview is shown, and
    // the keyboard goes where the editor stopped: its button, or a date box.
    private void OnProblemFocusRequested(object? sender, FieldProblem problem)
    {
        if (problem.Field == EditorField && Editor is { } editor)
        {
            _frame.ShowSection(_sectionKey);
            editor.FocusWhereItStopped();
        }
    }
}
