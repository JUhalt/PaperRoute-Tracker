using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Assistant;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;

// Add from Letter... (#422, build 7, ASSISTLETTERS; target map row 87): Read
// Decision Letter for a decision already recorded (ReviewerResponseMatrixForm.vb:
// 387-413), there only while the AI assistant is turned on, and on when Add
// Comment... is. Its panel shows under the list, and makes way for the
// comment editor and the export; with one decision, that decision's notes
// start as the letter. The comments checked are added together or not at all,
// a refusal says why over them, and what is added waits for the page's Save.
public sealed partial class ReviewerResponsesList
{
    public const string LetterText = "Add from Letter...";
    public const string LetterName = "Add reviewer comments from a decision letter";
    public const string LetterOpener = "Manuscript.Responses.AddFromLetter";
    public const string LetterElsewhere = "Add from Letter is open for another submission. Finish or close it there first.";

    private AssistantPlace? _letter;
    private Guid _letterFor;

    public AssistantPlace Letter => _letter ??= new AssistantPlace(_frame, LetterOpener, NotifyLetter);

    public bool IsAddFromLetterShown => Letter.IsTurnedOn;

    // The panel shows with its own submission's list, so that a letter is
    // never read into another.
    public bool IsLetterShown => Letter.IsOpen && ShowsList && _letterFor == _submissionId;

    // Why the button is off; empty when it may be pressed, or when the
    // submission has no decision yet, as the list's own line then says.
    // Pressed while its panel shows, it puts the keyboard there.
    public string WhyNoAddFromLetter =>
        WhyOff is { Length: > 0 } line ? line
        : !Letter.IsOpen ? Letter.WhyBlocked
        : _letterFor == _submissionId ? string.Empty
        : LetterElsewhere;

    // Under the buttons, unless the section says the same already.
    public string AddFromLetterLine => IsAddFromLetterShown && WhyOff.Length == 0 ? WhyNoAddFromLetter : string.Empty;

    public bool HasAddFromLetterLine => AddFromLetterLine.Length > 0;

    internal AssistantPlace? LetterIfMade => _letter;

    // Suggest a Starting Point's panel, in the open comment editor
    // (ResponseEditor.StartingPoint.cs); it goes with that editor.
    public const string StartingPointOpener = "Manuscript.Responses.SuggestStartingPoint";

    private AssistantPlace? _startingPoint;

    public AssistantPlace StartingPoint => _startingPoint ??= new AssistantPlace(_frame, StartingPointOpener, () => Editor?.NotifyStartingPoint());

    internal AssistantPlace? StartingPointIfMade => _startingPoint;

    [RelayCommand(CanExecute = nameof(CanAddFromLetter))]
    private void AddFromLetter()
    {
        if (!CanAddFromLetter() || Submission() is not { } submission)
        {
            return;
        }

        if (Letter.IsOpen)
        {
            Letter.FocusThePanel();
            return;
        }

        Message = string.Empty;
        _letterFor = submission.Id;
        List<EditorialDecisionEvent> decisions = [.. (submission.Decisions ?? []).Where(decision => decision is not null)];

        // With one decision, its notes may already hold the letter (:396-397).
        var input = new DecisionLetterInput(decisions.Count == 1 ? decisions[0].Notes : null);
        var adapter = new DecisionLetterStage(Letter.Online!, new LetterDoor(this, submission.Id), input, () => CoreClock.Now.Date, Letter.Source);
        if (Letter.Open(adapter) is { } panel)
        {
            adapter.Attach(panel);
        }
    }

    private bool CanAddFromLetter() => CanAdd() && IsAddFromLetterShown && WhyNoAddFromLetter.Length == 0;

    // The panel's Add Comments (:401-413): tried on a copy of the submission
    // first, as every step of this list, then added in one edit.
    private StageOutcome AddFrom(Guid submissionId, AcceptedLetter accepted)
    {
        if (WhyOff is { Length: > 0 } why)
        {
            return StageOutcome.Refused(why);
        }

        if (_submissionId != submissionId || Submission() is not { } submission || accepted.DecisionId is not Guid decision)
        {
            return StageOutcome.Refused(LetterElsewhere);
        }

        IReadOnlyList<ReviewerResponseItem> drafts = accepted.DraftItems(decision);
        try
        {
            ReviewerResponseService.AddItems(ManuscriptCloneService.CloneSubmission(submission), drafts);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or InvalidDataException)
        {
            return StageOutcome.Refused(ex.Message);
        }

        Guid first = Guid.Empty;
        if (!Step(_frame.Copy.Token, working => first = ReviewerResponseService.AddItems(working, drafts)[0].Id, submissionId))
        {
            return StageOutcome.Refused(Message.Length > 0 ? Message : _section.WhyNoWrite);
        }

        Letter.GivesTheKeyboardBack = false;
        ShowAdded(first);
        return StageOutcome.Done(null);
    }

    // The submission's own changes: an open review follows them, and the
    // panel goes with its submission.
    private void FollowLetter()
    {
        if (_letter is not { Panel.Adapter: DecisionLetterStage stage } place)
        {
            return;
        }

        if (!_frame.IsLoaded || Find(_frame.Copy.Working, _letterFor) is null)
        {
            place.Abandon();
        }
        else
        {
            stage.FollowTheSubmission();
        }
    }

    private void NotifyLetter()
    {
        OnPropertyChanged(nameof(IsAddFromLetterShown));
        OnPropertyChanged(nameof(IsLetterShown));
        OnPropertyChanged(nameof(WhyNoAddFromLetter));
        OnPropertyChanged(nameof(AddFromLetterLine));
        OnPropertyChanged(nameof(HasAddFromLetterLine));
        AddFromLetterCommand.NotifyCanExecuteChanged();
    }

    // Reviewer Responses as the letter's door: the decision is recorded
    // already, and the person says which.
    private sealed class LetterDoor(ReviewerResponsesList list, Guid submissionId) : IDecisionLetterDoor
    {
        public IReadOnlyList<ReviewerResponseItem> Comments =>
            Find(list._frame.Copy.Working, submissionId) is { } submission ? ReviewerResponseService.GetItems(submission) : [];

        public IReadOnlyList<ResponseDecisionChoice>? Decisions =>
            Find(list._frame.Copy.Working, submissionId) is { } submission ? ResponseEditor.Choices(submission) : [];

        public Task<StageOutcome> AddAsync(AcceptedLetter accepted) => Task.FromResult(list.AddFrom(submissionId, accepted));
    }
}
