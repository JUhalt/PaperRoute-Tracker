using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;

// One row of the Editorial History list: today's "Mar 2, 2026 - Major
// Revision" (FormatDecisionRow, SubmissionDetailsForm.vb:1173-1177), which a
// screen reader reads too. It holds the decision's id, never the decision,
// because the working copy is a new object graph after each load, discard
// and save.
public sealed class DecisionRow : ObservableObject
{
    private string _text = string.Empty;

    internal DecisionRow(Guid id)
    {
        Id = id;
    }

    public Guid Id { get; }

    public string Text
    {
        get => _text;
        private set => SetProperty(ref _text, value);
    }

    public override string ToString() => Text;

    internal void Show(EditorialDecisionEvent decision) => Text = DecisionTexts.Row(decision);
}
