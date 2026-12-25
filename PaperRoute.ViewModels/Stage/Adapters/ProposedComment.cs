using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Stage.Adapters;

// One reviewer comment the assistant read in a decision letter, as the person
// reviews and edits it (#422, build 7, ASSISTLETTERS): 1.0.x's
// LetterCommentRow and its grid's columns (DecisionLetterForm.vb:38-60,
// 515-555, 795-905). The review's list shows it as a UseRow; this is the
// row's own part, where the reviewer and the comment are edited over the
// letter as it was sent.
public sealed partial class ProposedComment : ObservableObject
{
    // The statuses (:73-75), the first that holds.
    public const string AlreadyInMatrix = "Already in the matrix";
    public const string InLetter = "In the letter";
    public const string NotFound = "Not found in the letter: check it";

    public const string ReviewerLabel = "Reviewer";
    public const string NoReviewer = "not given";
    public const int LongestReviewer = 80;
    public const string CommentLabel = "Selected _comment (edit it before adding)";
    public const string CommentName = "Selected comment";
    public const string LetterLabel = "The letter";
    public const string LetterName = "The decision letter as sent";

    [ObservableProperty]
    private string _reviewer;

    [ObservableProperty]
    private string _text;

    // letter is the letter as sent; isInMatrix that the submission already
    // has this comment.
    internal ProposedComment(LetterCommentCandidate candidate, string letter, bool isInMatrix)
    {
        Candidate = candidate;
        Letter = letter;
        _reviewer = candidate.ReviewerLabel;
        _text = AuthorInstructionsInput.Lines(candidate.Text);
        IsInMatrix = isInMatrix;

        // Only what is in the letter, and not yet recorded, starts checked (:763).
        Row = new UseRow(candidate, LetterWords.OneLine(Text), startsChecked: candidate.Found && !isInMatrix, facts: Facts(), status: Status) { Detail = this };
    }

    public LetterCommentCandidate Candidate { get; }

    public UseRow Row { get; }

    // The letter as sent, and where the comment is in it; both 0 when it is
    // not there.
    public string Letter { get; }

    public int SourceStart => IsPlaced ? Candidate.SourceStart : 0;

    public int SourceLength => IsPlaced ? Candidate.SourceLength : 0;

    public bool IsInMatrix { get; private set; }

    public string Status => IsInMatrix ? AlreadyInMatrix : Candidate.Found ? InLetter : NotFound;

    // As they are added (AcceptReview, :965-972).
    public string KeptReviewer => LetterWords.Collapse(Reviewer);

    public string KeptText => AuthorInstructionsInput.Lines(Text).Trim();

    // The letter's own words the comment came from; empty when it is not in
    // the letter, so that nothing else is recorded as its source.
    public string SourceExcerpt => IsPlaced ? Letter.Substring(SourceStart, SourceLength).Trim() : string.Empty;

    private bool IsPlaced =>
        Candidate is { Found: true, SourceStart: >= 0, SourceLength: > 0 } && Candidate.SourceStart + Candidate.SourceLength <= Letter.Length;

    // The submission's comments changed while the review is open: the status
    // follows; the box is the person's.
    internal void ShowInMatrix(bool isInMatrix)
    {
        if (isInMatrix != IsInMatrix)
        {
            IsInMatrix = isInMatrix;
            Row.Status = Status;
            OnPropertyChanged(nameof(Status));
        }
    }

    partial void OnReviewerChanged(string value) => Row.ShowFacts(Facts());

    partial void OnTextChanged(string value) => Row.ShowText(LetterWords.OneLine(value));

    private List<RowFact> Facts() => [new(ReviewerLabel, KeptReviewer.Length > 0 ? KeptReviewer : NoReviewer)];
}
