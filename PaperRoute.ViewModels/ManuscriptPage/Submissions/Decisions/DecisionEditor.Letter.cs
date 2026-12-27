using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;

// The decision step of Read Decision Letter (#422, build 7, ASSISTLETTERS;
// target map row 87): 1.0.x's AddDecisionForm.UseProposal (:356-590). The
// editor of a new decision, filled from what the assistant read, under a
// banner with the letter's own sentences: a decision the letter does not
// state plainly is left for the person to choose, the date is the letter's or
// today, the notes are the letter, and a deadline the letter gave as a period
// follows a corrected decision date until the person sets it. What was filled
// in counts as typed, so Save stops on it as on any editor.
public sealed partial class DecisionEditor
{
    public const string BannerHeading = "AI suggestion: check the decision and dates before adding.";
    public const string BannerName = "What the decision letter says";

    private DecisionLetterProposal? _proposal;
    private AssistantSuggestion? _suggestion;
    private DateTime? _proposedDeadline;
    private string _banner = string.Empty;

    // The letter's sentences and where the dates came from; empty for a
    // decision that was not read from a letter.
    public string Banner
    {
        get => _banner;
        private set
        {
            if (SetProperty(ref _banner, value))
            {
                OnPropertyChanged(nameof(HasBanner));
            }
        }
    }

    public bool HasBanner => Banner.Length > 0;

    internal static DecisionEditor ForLetter(IDecisionHost host, Guid submissionId, DateTime today, AcceptedLetter accepted, string field)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        DecisionEditor editor = ForNew(host, submissionId, today, requestedStage: null, field);
        editor.UseProposal(accepted);
        return editor;
    }

    private void UseProposal(AcceptedLetter accepted)
    {
        DecisionLetterProposal proposal = accepted.Proposal;
        _suggestion = accepted.DecisionSuggestion();
        SelectedChoice = proposal.Decision is EditorialDecision decision ? DecisionTexts.Choices.FirstOrDefault(choice => choice.Decision == decision) : null;
        if (proposal.DecisionDate is DateTime date)
        {
            DecisionDate = date;
        }

        if (proposal.RevisionDeadline is DateTime found)
        {
            DeadlineDate = found.Date < _decisionDate ? _decisionDate : found;
            IsDeadlineSet = true;
            _proposedDeadline = proposal.DeadlineDays is null ? null : _deadlineDate;
        }

        _proposal = proposal;
        Notes = accepted.Letter.Trim();
        Banner = BannerText(proposal, string.Empty);
    }

    // DecisionDateChanged (:430-478): a deadline worked out from a period is
    // counted from the decision date, so it follows a corrected one, while
    // unchecked too, until the person sets another.
    private void FollowTheDecisionDate()
    {
        if (_proposal is not { DeadlineDays: int days } proposal || _proposedDeadline is not DateTime proposed || _deadlineDate != proposed || DeadlineTyped.DiffersFrom(proposed))
        {
            return;
        }

        DateTime deadline = _decisionDate > DateTime.MaxValue.Date.AddDays(-days) ? DateTime.MaxValue.Date : _decisionDate.AddDays(days);
        _proposedDeadline = deadline;
        DeadlineDate = deadline;
        Banner = BannerText(proposal, AssistantService.PeriodBasis(days, _decisionDate, "the decision date"));
    }

    // BannerText (:484-522).
    private static string BannerText(DecisionLetterProposal proposal, string deadlineBasis)
    {
        string decision = proposal.Decision is not EditorialDecision found ? "not stated plainly in the letter. Choose it below."
            : proposal.DecisionQuote.Length > 0 ? LetterWords.Quoted(proposal.DecisionQuote)
            : EditorialDecisionDisplayService.Format(found);
        string date = proposal.DecisionDate is DateTime given ? LetterWords.DateText(given) + ", the letter's date"
            : proposal.LetterDateNotUsed is DateTime far ? "the letter's date, " + LetterWords.DateText(far) + ", is far from today, so today's date is filled in. Check it."
            : "not found in the letter; today's date is filled in.";
        string basis = deadlineBasis.Length > 0 ? deadlineBasis : proposal.DeadlineBasis;
        bool quoted = proposal.DeadlineQuote.Length > 0;
        string deadline = proposal.RevisionDeadline is not null
                ? (basis.Length > 0 ? basis : "from the letter") + (quoted ? ", from " + LetterWords.Quoted(proposal.DeadlineQuote) : string.Empty)
            : proposal.DeadlineNotUsed
                ? "not filled in, because the letter's date needs checking" + (quoted ? "; the letter says " + LetterWords.Quoted(proposal.DeadlineQuote) : string.Empty) + ". Set it below."
            : "none found in the letter.";
        return string.Join(Environment.NewLine, "Decision: " + decision, "Decision date: " + date, "Revision deadline: " + deadline);
    }
}
