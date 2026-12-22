using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;

// One row of the Reviewer Responses list as today's drawn row
// (DrawResponseItem, ReviewerResponseMatrixForm.vb:225-290): the status as a
// pill in its tone (StatusPill, :293-313: Unresolved in warning, In progress
// in accent, Addressed in success, Not applicable neutral), then "Reviewer 1
// ·  Round 2" in bold, then the comment, else the action, on one line. A
// screen reader reads today's list text (RowName). It holds the comment's
// id, never the comment, because the working copy is a new object graph
// after each load, discard and save.
public sealed class ResponseRow : ObservableObject
{
    private string _statusText = string.Empty;
    private ReviewerResponseStatus _status;
    private string _who = string.Empty;
    private string _comment = string.Empty;
    private string _automationName = string.Empty;

    internal ResponseRow(Guid id)
    {
        Id = id;
    }

    public Guid Id { get; }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public bool IsUnresolved => _status == ReviewerResponseStatus.Unresolved;

    public bool IsInProgress => _status == ReviewerResponseStatus.InProgress;

    public bool IsAddressed => _status == ReviewerResponseStatus.Addressed;

    public bool IsNotApplicable => _status == ReviewerResponseStatus.NotApplicable;

    public string Who
    {
        get => _who;
        private set => SetProperty(ref _who, value);
    }

    public string Comment
    {
        get => _comment;
        private set => SetProperty(ref _comment, value);
    }

    public string AutomationName
    {
        get => _automationName;
        private set => SetProperty(ref _automationName, value);
    }

    public override string ToString() => AutomationName;

    internal void Show(ReviewerResponseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_status != item.Status)
        {
            _status = item.Status;
            OnPropertyChanged(nameof(IsUnresolved));
            OnPropertyChanged(nameof(IsInProgress));
            OnPropertyChanged(nameof(IsAddressed));
            OnPropertyChanged(nameof(IsNotApplicable));
        }

        StatusText = ReviewerResponseService.FormatStatus(item.Status);
        Who = ResponseTexts.Who(item);
        Comment = ResponseTexts.CommentLine(item);
        AutomationName = ResponseTexts.RowName(item);
    }
}
