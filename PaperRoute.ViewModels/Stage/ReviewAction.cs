namespace PaperRoute.ViewModels.Stage;

// One of an adapter's review actions from the fixed list (build 7's design,
// 2.3 (5)): a second apply (Replace Draft, Add Below), Copy, Save As, Open
// link. Back has its label in StageTexts, Select all and none are the
// machine's (SelectAction), and row actions are RowActions. The machine runs
// it only when its button is pressed (StageViewModel.PressReviewActionAsync),
// with input waiting as for Apply.
public sealed class ReviewAction
{
    public ReviewAction(string label, Func<StageReview, Task<StageOutcome>> act, bool closesWhenDone)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(act);
        Label = label;
        Act = act;
        ClosesWhenDone = closesWhenDone;
    }

    public string Label { get; }

    // On the interface thread; a second apply goes through the adapter's door.
    public Func<StageReview, Task<StageOutcome>> Act { get; }

    // True for a second apply, which closes the panel as Apply does when it
    // succeeds; false for Copy, Save As and Open link, after which the review
    // stays with the outcome's sentence in its line.
    public bool ClosesWhenDone { get; }
}
