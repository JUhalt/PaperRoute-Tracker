using System.ComponentModel;
using System.Globalization;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Stage.Adapters;

// What a run of Read Decision Letter is given: the letter as sent, and the
// day its dates are checked against.
public sealed record DecisionLetterText(string Letter, DateTime Today);

// What it found: the proposal, and the letter it was read from.
public sealed record DecisionLetterFound(DecisionLetterProposal Proposal, string Letter);

// Read Decision Letter (#84; build issue #422, build 7, ASSISTLETTERS; target
// map row 87): the assistant reads a decision letter the person pastes, and
// proposes the decision, its dates and the reviewers' comments. 1.0.x's
// window (Forms\DecisionLetterForm.vb) in its words, order and rules, as a
// stage, in its two places: Editorial History, where the decision step
// follows, and Reviewer Responses, for a decision already recorded. Only the
// letter is sent; every comment is looked for in it on this computer; and
// nothing changes until the person adds what is checked.
//
// What is new: what will be sent is always in sight, not behind "Show what
// will be sent"; and the reviewer is edited under the list, beside the
// comment, instead of in it.
public sealed class DecisionLetterStage : AssistantStage<DecisionLetterText, DecisionLetterFound>
{
    // The window's titles and buttons (:252, 583-586, 735-740).
    public const string NewTitle = "Read Decision Letter";
    public const string RecordedTitle = "Add Comments from a Decision Letter";
    public const string RunText = "Read Letter";
    public const string AgainText = "Read Again";
    public const string AgainName = "Read the letter again";
    public const string CancelText = "Cancel";

    public const string Stopped = "Stopped. Nothing was changed.";
    public const string NoneFound = "No reviewer comments were found in the letter.";
    public const string ListName = "Reviewer comments the assistant found";

    // What stops Add (AcceptReview, :935-962).
    public const string ReviewerNeeded = "Enter the reviewer for each comment you add.";
    public const string TextNeeded = "Enter the text of each comment you add, or uncheck it.";
    public const string DecisionNeeded = "Choose the decision these comments belong to.";

    private readonly IDecisionLetterDoor _door;
    private readonly Func<DateTime> _today;
    private DecisionLetterProposal? _proposal;
    private StageViewModel? _machine;

    public DecisionLetterStage(IOnlineServices services, IDecisionLetterDoor door, DecisionLetterInput input, Func<DateTime> today, Func<IAssistantProvider?>? provider = null)
        : base(services, provider)
    {
        ArgumentNullException.ThrowIfNull(door);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(today);
        _door = door;
        _today = today;
        IsForNewDecision = door.Decisions is null;
        Input = input;
        Input.Changed += (_, _) => OnInputChanged();
    }

    public DecisionLetterInput Input { get; }

    public override object InputPart => Input;

    public bool IsForNewDecision { get; }

    // The introductions name who is sent to now (:579) and who answered
    // (:742), so the words are made when they are read.
    public override StageTexts Texts => new(IsForNewDecision ? NewTitle : RecordedTitle, RunText, Stopped, Stopped, NoneFound, ApplyLabel, AgainText)
    {
        Lead = "Read Letter sends only the letter's text to " + Recipient + ", with PaperRoute's instructions. Nothing else from your library is sent.",
        ReviewLead = Origin(_proposal),
        CloseLabel = CancelText,
        BackName = AgainName,
        ReviewListName = ListName,
    };

    protected override string Feature => AssistantService.DecisionLetterFeature;

    protected override string RunningLine => "Reading the letter with " + Recipient + "...";

    // The machine of the panel: the first comment found is the one selected,
    // so that it shows with its place in the letter (:826), and a comment
    // that stops Add is selected. Given by the place that opens the panel.
    public void Attach(StageViewModel machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        _machine = machine;
        machine.PropertyChanged += OnMachineChanged;
    }

    public override IReadOnlyList<FieldProblem> CheckInput() =>
        Input.Problem is { } problem ? [new FieldProblem(DecisionLetterInput.LetterName, problem)] : [];

    protected override DecisionLetterText CopyInput() => new(Input.Pasted, _today());

    protected override AssistantRequest RequestFor(DecisionLetterText input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return AssistantService.BuildLetterRequest(input.Letter);
    }

    protected override DecisionLetterFound Read(AssistantReply reply, DecisionLetterText input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return new(AssistantService.ReadLetterReply(reply, input.Letter, input.Today), input.Letter);
    }

    // ShowReview (:725-775), against the submission as it is now.
    public override StageReview ReviewOf(DecisionLetterFound result)
    {
        ArgumentNullException.ThrowIfNull(result);
        _proposal = result.Proposal;
        HashSet<string> matrix = MatrixKeys();
        List<UseRow> rows = [.. result.Proposal.Comments.Select(candidate => new ProposedComment(candidate, result.Letter, matrix.Contains(KeyOf(candidate.ReviewerLabel, candidate.Text))).Row)];
        (string origin, string letter) = rows.Count == 0 ? (Origin(result.Proposal), result.Letter) : (string.Empty, string.Empty);
        var findings = new LetterFindings(result.Proposal, origin, _door.Decisions, letter);
        return new StageReview(result, rows, findings, review => SummaryOf(review.CheckedRows.Count()))
        {
            // A letter with no comments still gives its decision (:895-899).
            AppliesWithNothingChecked = IsForNewDecision,
        };
    }

    // The submission changed while the review is open: what is recorded
    // already, and the decisions to choose from, follow it.
    public void FollowTheSubmission()
    {
        if (_machine?.Review is not { ExtraPart: LetterFindings findings } review)
        {
            return;
        }

        HashSet<string> matrix = MatrixKeys();
        foreach (ProposedComment comment in review.Rows.Select(row => row.Detail).OfType<ProposedComment>())
        {
            comment.ShowInMatrix(matrix.Contains(KeyOf(comment.Candidate.ReviewerLabel, comment.Candidate.Text)));
        }

        if (_door.Decisions is { } decisions)
        {
            findings.ShowDecisions(decisions);
        }
    }

    // AcceptReview (:930-985): the checked comments as they were edited, in
    // the list's order.
    public override Task<StageOutcome> ApplyAsync(StageReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        var found = (DecisionLetterFound)review.Result;
        var findings = (LetterFindings)review.ExtraPart!;
        List<ProposedComment> used = [.. review.CheckedRows.Select(row => (ProposedComment)row.Detail!)];
        foreach (ProposedComment comment in used)
        {
            if (comment.KeptReviewer.Length == 0 || comment.KeptText.Length == 0)
            {
                if (_machine is not null)
                {
                    _machine.SelectedRow = comment.Row;
                }

                return Task.FromResult(StageOutcome.Refused(comment.KeptReviewer.Length == 0 ? ReviewerNeeded : TextNeeded));
            }
        }

        if (findings.ChoosesDecision && findings.SelectedDecision is null)
        {
            return Task.FromResult(StageOutcome.Refused(DecisionNeeded));
        }

        return _door.AddAsync(new AcceptedLetter(
            found.Proposal,
            found.Letter,
            findings.SelectedDecision?.Id,
            findings.KeptRound,
            [.. used.Select(comment => new AcceptedComment(comment.KeptReviewer, comment.KeptText, comment.SourceExcerpt))]));
    }

    private void OnMachineChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StageViewModel.Step) && _machine is { Step: StageStep.Review, SelectedRow: null, Review.Rows: [var first, ..] } machine)
        {
            machine.SelectedRow = first;
        }
    }

    // The same reviewer and comment, ignoring spacing and letter case (:1025-1043).
    private HashSet<string> MatrixKeys() => [.. _door.Comments.Select(item => KeyOf(item.ReviewerLabel, item.CommentText))];

    private static string KeyOf(string? reviewer, string? comment) =>
        LetterWords.Collapse(reviewer).ToUpperInvariant() + "|" + LetterWords.Collapse(comment).ToUpperInvariant();

    private static string Origin(DecisionLetterProposal? proposal) =>
        "AI suggestion from " + (string.IsNullOrEmpty(proposal?.ProviderName) ? AssistantWords.NoRecipient : proposal.ProviderName)
        + (string.IsNullOrEmpty(proposal?.Model) ? string.Empty : " (" + proposal.Model + ")") + ": check each item before adding.";

    // RefreshReview (:905-920).
    private string ApplyLabel(int count)
    {
        string comments = count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " Comment" : " Comments");
        return IsForNewDecision
            ? count == 0 ? "Add Decision..." : "Add Decision & " + comments + "..."
            : count == 0 ? "Add Comments" : "Add " + comments;
    }

    private static string SummaryOf(int count) =>
        count == 0 ? "No comments to add" : count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " comment to add" : " comments to add");
}
