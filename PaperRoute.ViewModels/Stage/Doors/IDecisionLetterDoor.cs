using PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;

namespace PaperRoute.ViewModels.Stage.Doors;

// Where what is accepted from a decision letter goes (#422, build 7,
// ASSISTLETTERS): Editorial History, for the decision itself and its comments
// (DecisionLetterMode.NewDecision, DecisionLetterForm.vb:15-22), or Reviewer
// Responses, for the comments of a decision already recorded. The door holds
// its submission's id and reads the page's working copy as it is then; what
// it adds waits there for the page's Save.
public interface IDecisionLetterDoor
{
    // The submission's comments and its recorded decisions, as they are now.
    IReadOnlyList<ReviewerResponseItem> Comments { get; }

    // The decisions the comments may belong to; null where the letter's own
    // decision is recorded with them.
    IReadOnlyList<ResponseDecisionChoice>? Decisions { get; }

    // Adds what was accepted, all of it or nothing.
    Task<StageOutcome> AddAsync(AcceptedLetter accepted);
}

// A comment the person accepted, as edited (AcceptedLetterComment, :26-37).
public sealed record AcceptedComment(string Reviewer, string Text, string SourceExcerpt);

// What the person accepted from a letter: the proposal and the letter exactly
// as it was sent, the decision chosen where it is recorded already, the
// revision round and the comments, in the letter's order.
public sealed record AcceptedLetter(DecisionLetterProposal Proposal, string Letter, Guid? DecisionId, int Round, IReadOnlyList<AcceptedComment> Comments)
{
    private AssistantReply From => new() { ProviderName = Proposal.ProviderName, Model = Proposal.Model };

    // Where the decision came from: the letter's sentences stating the
    // decision and the deadline (DecisionSuggestion, :203-207).
    public AssistantSuggestion DecisionSuggestion() =>
        AssistantService.SuggestionFor(
            AssistantService.DecisionLetterFeature,
            From,
            string.Join(Environment.NewLine, new[] { Proposal.DecisionQuote, Proposal.DeadlineQuote }.Where(quote => !string.IsNullOrWhiteSpace(quote))),
            Proposal.SuggestedUtc);

    // The comments as items for a decision, each recording the letter's text
    // it came from (DraftItems, :212-228).
    public IReadOnlyList<ReviewerResponseItem> DraftItems(Guid decisionId) =>
        [.. Comments.Select(comment => new ReviewerResponseItem
        {
            DecisionId = decisionId,
            RevisionRoundNumber = Round,
            ReviewerLabel = comment.Reviewer,
            CommentText = comment.Text,
            Status = ReviewerResponseStatus.Unresolved,
            CommentSuggestion = AssistantService.SuggestionFor(AssistantService.DecisionLetterFeature, From, comment.SourceExcerpt, Proposal.SuggestedUtc),
        })];
}
