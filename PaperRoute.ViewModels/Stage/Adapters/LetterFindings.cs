using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;

namespace PaperRoute.ViewModels.Stage.Adapters;

// What the assistant read in a decision letter, above the comments (#422,
// build 7, ASSISTLETTERS; DecisionLetterForm.vb:415-480, 744-793): for a new
// decision, the decision, the letter's own sentences and the dates, to check;
// for one already recorded, which one the comments belong to; and the
// comments' revision round.
public sealed partial class LetterFindings : ObservableObject
{
    public const string DecisionLabel = "Editorial _decision";
    public const string DecisionName = "Editorial decision";
    public const string RoundLabel = "Revision _round";
    public const string RoundName = "Revision round";
    public const decimal FirstRound = 1;
    public const decimal LastRound = 999;
    public const string CutShort = "The answer was cut short, so some comments may be missing.";

    [ObservableProperty]
    private IReadOnlyList<ResponseDecisionChoice> _decisions = [];

    [ObservableProperty]
    private ResponseDecisionChoice? _selectedDecision;

    [ObservableProperty]
    private decimal? _round = FirstRound;

    // decisions are those the comments may belong to; null for a new decision.
    // letter is the letter as sent where no comment shows it, else empty.
    internal LetterFindings(DecisionLetterProposal proposal, string origin, IReadOnlyList<ResponseDecisionChoice>? decisions, string letter)
    {
        Origin = origin;
        Letter = letter;
        IsCutShort = proposal.Truncated;
        ChoosesDecision = decisions is not null;
        Decision = proposal.Decision is EditorialDecision decision
            ? "Decision: " + EditorialDecisionDisplayService.Format(decision)
            : "Decision: not stated plainly; choose it in the next step";
        Details = string.Join(Environment.NewLine, DetailsOf(proposal));
        ShowDecisions(decisions ?? []);
    }

    // Who answered, where the panel's own line about it does not show: over a
    // review with no comments.
    public string Origin { get; }

    public bool HasOrigin => Origin.Length > 0;

    // The letter as sent, over a review with no comments, whose rows show it
    // else: 1.0.x had it beside every review (:391-405).
    public string Letter { get; }

    public bool HasLetter => Letter.Length > 0;

    public string Decision { get; }

    public string Details { get; }

    public bool ShowsDecision => !ChoosesDecision;

    // For a decision already recorded: the person says which.
    public bool ChoosesDecision { get; }

    public bool IsCutShort { get; }

    public int KeptRound => decimal.ToInt32(Math.Clamp(decimal.Truncate(Round ?? FirstRound), FirstRound, LastRound));

    // The submission's decisions as they are now: the one chosen stays while
    // it is there, and an only one is chosen (:447-450).
    internal void ShowDecisions(IReadOnlyList<ResponseDecisionChoice> decisions)
    {
        Guid? chosen = SelectedDecision?.Id;
        if (!decisions.SequenceEqual(Decisions))
        {
            Decisions = decisions;
        }

        SelectedDecision = Decisions.FirstOrDefault(choice => choice.Id == chosen) ?? (Decisions.Count == 1 ? Decisions[0] : null);
    }

    // DecisionDetails (:771-793).
    private static IEnumerable<string> DetailsOf(DecisionLetterProposal found)
    {
        if (found.DecisionQuote.Length > 0)
        {
            yield return LetterWords.Quoted(found.DecisionQuote);
        }

        yield return "Letter date: " + (
            found.DecisionDate is DateTime date ? LetterWords.DateText(date)
            : found.LetterDateNotUsed is DateTime far ? LetterWords.DateText(far) + " is far from today; check it in the next step"
            : "not found; check it in the next step");
        yield return "Revision deadline: " + (
            found.RevisionDeadline is DateTime deadline
                ? LetterWords.DateText(deadline) + (found.DeadlineBasis.Length > 0 ? " (" + LetterWords.LowerFirst(found.DeadlineBasis) + ")" : string.Empty)
            : found.DeadlineNotUsed ? "set it in the next step"
            : "none found");
        if (found.DeadlineQuote.Length > 0 && (found.RevisionDeadline is not null || found.DeadlineNotUsed))
        {
            yield return LetterWords.Quoted(found.DeadlineQuote);
        }
    }
}
