using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Assistant;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;

// Read Decision Letter... (#422, build 7, ASSISTLETTERS; target map row 87):
// 1.0.x's button after + Add Decision (SubmissionDetailsForm.vb:1041-1060,
// 1307-1385), there only while the AI assistant is turned on. Its panel shows
// under the list. Add Decision... in it opens the decision step in the panel's
// place, filled from the letter: Add Decision there records the decision and
// the comments accepted with it, both or neither, and its Cancel goes back to
// what the letter gave, with every edit. Nothing is saved here: both wait for
// the page's Save.
//
// The panel belongs to the submission it was opened for: it shows only with
// that one, so that a letter is never read into another, and it goes when the
// submission does.
public sealed partial class DecisionsList
{
    public const string ReadLetterText = "Read Decision Letter...";
    public const string ReadLetterName = "Read a decision letter with the AI assistant";
    public const string LetterOpener = "Manuscript.Decisions.ReadLetter";
    public const string LetterElsewhere = "Read Decision Letter is open for another submission. Finish or close it there first.";
    public const string NotAdded = "The decision was not added. Nothing was changed.";

    private AssistantPlace? _letter;
    private Guid _letterFor;
    private LetterStep? _letterStep;

    // The decision step whose comments the core refused, kept with what was
    // typed there for when the same letter's proposals are added again.
    private LetterStep? _refusedStep;

    public AssistantPlace Letter => _letter ??= new AssistantPlace(_frame, LetterOpener, NotifyLetter);

    public bool IsReadLetterShown => Letter.IsTurnedOn;

    // The panel shows under its own submission's decisions, and makes way for
    // the editor while one is open.
    public bool IsLetterShown => Letter.IsOpen && !IsEditing && _letterFor == _submissionId;

    // Why the button is off; empty when it may be pressed. Pressed while its
    // panel shows, it puts the keyboard there.
    public string WhyNoReadLetter =>
        WhyOff is { Length: > 0 } line ? line
        : !Letter.IsOpen ? Letter.WhyBlocked
        : _letterFor == _submissionId ? string.Empty
        : LetterElsewhere;

    // Under the buttons, unless the section says the same already.
    public string ReadLetterLine => IsReadLetterShown && WhyOff.Length == 0 ? WhyNoReadLetter : string.Empty;

    public bool HasReadLetterLine => ReadLetterLine.Length > 0;

    internal AssistantPlace? LetterIfMade => _letter;

    [RelayCommand(CanExecute = nameof(CanReadLetter))]
    private void ReadLetter()
    {
        if (!CanReadLetter() || _submissionId is not Guid submissionId)
        {
            return;
        }

        if (Letter.IsOpen)
        {
            Letter.FocusThePanel();
            return;
        }

        Message = string.Empty;
        _letterFor = submissionId;
        _refusedStep = null;
        var adapter = new DecisionLetterStage(Letter.Online!, new LetterDoor(this, submissionId), new DecisionLetterInput(), () => Today, Letter.Source);
        if (Letter.Open(adapter) is { } panel)
        {
            adapter.Attach(panel);
        }
    }

    private bool CanReadLetter() => CanChange && _submissionId is not null && IsReadLetterShown && WhyNoReadLetter.Length == 0;

    // The panel's Add Decision...: the decision step opens, and the panel
    // waits for how it ends.
    private Task<StageOutcome> DecideAsync(Guid submissionId, AcceptedLetter accepted)
    {
        if (WhyOff is { Length: > 0 } why)
        {
            return Task.FromResult(StageOutcome.Refused(why));
        }

        if (_submissionId != submissionId)
        {
            return Task.FromResult(StageOutcome.Refused(LetterElsewhere));
        }

        DecisionEditor editor = _refusedStep is { } refused && ReferenceEquals(refused.Accepted.Proposal, accepted.Proposal)
            ? refused.Editor
            : DecisionEditor.ForLetter(this, submissionId, Today, accepted, EditorField);
        _refusedStep = null;
        _letterStep = new LetterStep(editor, accepted, new TaskCompletionSource<StageOutcome>());
        Task<StageOutcome> ended = _letterStep.Ended.Task;
        Message = string.Empty;
        Editor = editor;
        NotifyCommands();
        _section.NotePendingInput();
        editor.RequestFocus(DecisionEditorFocus.Decision);
        return ended;
    }

    // The decision step's Add Decision (RecordDecisionFromLetter, :1347-1385):
    // the comments are first tried on a copy of the submission, so that the
    // decision never comes without them; then both join the working copy in
    // one edit.
    private void RecordFromLetter(LetterStep step, EditorialDecisionEvent built)
    {
        Guid submissionId = step.Editor.SubmissionId;
        IReadOnlyList<ReviewerResponseItem> drafts = step.Accepted.DraftItems(built.Id);
        if (drafts.Count > 0)
        {
            try
            {
                JournalSubmission probe = ManuscriptCloneService.CloneSubmission(DecisionSteps.Find(_frame.Copy.Working, submissionId)!);
                probe.Decisions ??= [];
                probe.Decisions.Add(built);
                ReviewerResponseService.AddItems(probe, drafts);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or InvalidDataException)
            {
                _refusedStep = step;
                EndLetterStep(StageOutcome.Refused(ex.Message));
                Letter.FocusThePanel();
                return;
            }
        }

        Guid? firstAdded = null;
        bool kept = _frame.Copy.Edit(working =>
        {
            DecisionSteps.Add(working, submissionId, built, reconcile: false);
            if (drafts.Count > 0 && DecisionSteps.Find(working, submissionId) is { } submission)
            {
                firstAdded = ReviewerResponseService.AddItems(submission, drafts)[0].Id;
            }
        });
        if (!kept)
        {
            return;
        }

        Letter.GivesTheKeyboardBack = false;
        EndLetterStep(StageOutcome.Done(null));
        if (_rows.TryGetValue(built.Id, out DecisionRow? row))
        {
            SelectedRow = row;
        }

        if (firstAdded is Guid added)
        {
            _section.ShowResponsesTab();
            _section.Responses.ShowAdded(added);
        }
        else
        {
            RequestFocus(DecisionsFocus.List);
        }
    }

    // The decision step ends: its editor closes, and the panel hears how.
    private void EndLetterStep(StageOutcome outcome)
    {
        if (_letterStep is not { } step)
        {
            return;
        }

        _letterStep = null;
        CloseEditor();
        step.Ended.TrySetResult(outcome);
    }

    // The submission's own changes: an open review follows them, and the
    // panel goes with its submission.
    private void FollowLetter()
    {
        if (_letter is not { Panel.Adapter: DecisionLetterStage stage } place)
        {
            return;
        }

        if (!_frame.IsLoaded || DecisionSteps.Find(_frame.Copy.Working, _letterFor) is null)
        {
            _refusedStep = null;
            place.Abandon();
        }
        else
        {
            stage.FollowTheSubmission();
        }
    }

    private void NotifyLetter()
    {
        OnPropertyChanged(nameof(IsReadLetterShown));
        OnPropertyChanged(nameof(IsLetterShown));
        OnPropertyChanged(nameof(WhyNoReadLetter));
        OnPropertyChanged(nameof(ReadLetterLine));
        OnPropertyChanged(nameof(HasReadLetterLine));
        ReadLetterCommand.NotifyCanExecuteChanged();
    }

    private sealed record LetterStep(DecisionEditor Editor, AcceptedLetter Accepted, TaskCompletionSource<StageOutcome> Ended);

    // Editorial History as the letter's door: the letter's decision is new,
    // so there is none to choose.
    private sealed class LetterDoor(DecisionsList list, Guid submissionId) : IDecisionLetterDoor
    {
        public IReadOnlyList<ReviewerResponseItem> Comments =>
            DecisionSteps.Find(list._frame.Copy.Working, submissionId) is { } submission ? ReviewerResponseService.GetItems(submission) : [];

        public IReadOnlyList<ResponseDecisionChoice>? Decisions => null;

        public Task<StageOutcome> AddAsync(AcceptedLetter accepted) => list.DecideAsync(submissionId, accepted);
    }
}
