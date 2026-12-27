using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;

// Where the editor's view puts the keyboard when the editor asks.
public enum ResponseEditorFocus
{
    Decision,
    Round,
    Reviewer,
    Comment,
    Response,
    Save,
}

// Today's reviewer comment window (ReviewerResponseItemForm.vb, Add / Edit
// Reviewer Comment) in place of the Reviewer Responses list: the same fields
// in the same order (Editorial decision, Revision round, Reviewer (required),
// Status; then the comment and action, the draft response, the location and
// working notes, today's three tabs as three sections), the same defaults
// (Unresolved, round 1, the decision chosen when the submission has only
// one, none otherwise) and the same checks, the core's
// (ReviewerResponseService.AddItem or UpdateItem on a copy of the
// submission), each shown beside the field it is about. The round is
// entered, never inferred from the order of decisions. Nothing reaches the
// working copy until Save Comment, as today's OK; Cancel drops what was
// typed. Typed values that differ from what it opened with are the
// section's pending input. Suggest a Starting Point (the assistant's) is in
// ResponseEditor.StartingPoint.cs (#422).
public sealed partial class ResponseEditor : ObservableObject
{
    private readonly ReviewerResponsesList _host;
    private readonly Opened _opened;
    private ResponseEditorFocus? _focusWanted;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private ResponseDecisionChoice? _selectedDecision;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private decimal? _revisionRound;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _reviewerLabel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private ResponseStatusChoice _selectedStatus;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _commentText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _actionText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _responseText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _manuscriptLocation;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _notes;

    // Today's checks, beside their fields; the rest beside the buttons.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDecisionProblem))]
    private string _decisionProblem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRoundProblem))]
    private string _roundProblem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReviewerProblem))]
    private string _reviewerProblem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCommentProblem))]
    private string _commentProblem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCheckText))]
    private string _checkText = string.Empty;

    // Save stopped on this editor's typed values.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnfinishedProblem))]
    private string _unfinishedProblem = string.Empty;

    private ResponseEditor(ReviewerResponsesList host, Guid submissionId, ReviewerResponseItem? existing, IReadOnlyList<ResponseDecisionChoice> decisions, Opened opened)
    {
        _host = host;
        SubmissionId = submissionId;
        ItemId = existing?.Id;
        Existing = existing;
        Decisions = decisions;
        _opened = opened;
        _selectedDecision = opened.Decision;
        _revisionRound = opened.Round;
        _reviewerLabel = opened.Reviewer;
        _selectedStatus = opened.Status;
        _commentText = opened.Comment;
        _actionText = opened.Action;
        _responseText = opened.Response;
        _manuscriptLocation = opened.Location;
        _notes = opened.Notes;
    }

    // Asked by the editor for the keyboard; the view takes it once shown.
    public event EventHandler? FocusRequested;

    // The submission the comment belongs to.
    public Guid SubmissionId { get; }

    // The comment an edit changes; null for a new one.
    public Guid? ItemId { get; }

    public bool IsEdit => ItemId is not null;

    public string Heading => IsEdit ? ResponseTexts.EditHeading : ResponseTexts.AddHeading;

    // The submission's decisions, numbered in its order, as today's list.
    public IReadOnlyList<ResponseDecisionChoice> Decisions { get; }

    public IReadOnlyList<ResponseStatusChoice> Statuses => ResponseTexts.Statuses;

    public bool HasDecisionProblem => DecisionProblem.Length > 0;

    public bool HasRoundProblem => RoundProblem.Length > 0;

    public bool HasReviewerProblem => ReviewerProblem.Length > 0;

    public bool HasCommentProblem => CommentProblem.Length > 0;

    public bool HasCheckText => CheckText.Length > 0;

    public bool HasUnfinishedProblem => UnfinishedProblem.Length > 0;

    // Typed values that differ from what the editor opened with.
    public bool HasInput =>
        SelectedDecision != _opened.Decision ||
        RevisionRound != _opened.Round ||
        SelectedStatus != _opened.Status ||
        !Same(ReviewerLabel, _opened.Reviewer) ||
        !Same(CommentText, _opened.Comment) ||
        !Same(ActionText, _opened.Action) ||
        !Same(ResponseText, _opened.Response) ||
        !Same(ManuscriptLocation, _opened.Location) ||
        !Same(Notes, _opened.Notes) ||
        HasNewOrigin ||
        HasEditedSuggestion;

    // The comment as an edit found it; null for a new one.
    internal ReviewerResponseItem? Existing { get; }

    // Add Comment... (ReviewerResponseItemForm.LoadItem with no comment):
    // Unresolved, round 1, the decision chosen only when there is one.
    internal static ResponseEditor ForNew(ReviewerResponsesList host, JournalSubmission submission)
    {
        ArgumentNullException.ThrowIfNull(submission);
        IReadOnlyList<ResponseDecisionChoice> decisions = Choices(submission);
        var opened = new Opened(decisions.Count == 1 ? decisions[0] : null, 1m, string.Empty, ResponseTexts.Statuses[0], string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        return new ResponseEditor(host, submission.Id, null, decisions, opened);
    }

    // Edit... or a double-click: the comment as it stands (LoadItem, :282-306).
    internal static ResponseEditor ForEdit(ReviewerResponsesList host, JournalSubmission submission, ReviewerResponseItem item)
    {
        ArgumentNullException.ThrowIfNull(submission);
        ArgumentNullException.ThrowIfNull(item);
        IReadOnlyList<ResponseDecisionChoice> decisions = Choices(submission);
        ResponseDecisionChoice? decision = decisions.FirstOrDefault(choice => choice.Id == item.DecisionId) ?? (decisions.Count == 1 ? decisions[0] : null);
        var opened = new Opened(
            decision,
            Math.Max(1, item.RevisionRoundNumber),
            item.ReviewerLabel ?? string.Empty,
            ResponseTexts.Statuses.FirstOrDefault(choice => choice.Status == item.Status) ?? ResponseTexts.Statuses[0],
            item.CommentText ?? string.Empty,
            item.ActionText ?? string.Empty,
            item.ResponseText ?? string.Empty,
            item.ManuscriptLocation ?? string.Empty,
            item.Notes ?? string.Empty);
        return new ResponseEditor(host, submission.Id, item, decisions, opened);
    }

    // The keyboard asked for, if the view has not taken it yet.
    public ResponseEditorFocus? TakeFocusWanted()
    {
        ResponseEditorFocus? wanted = _focusWanted;
        _focusWanted = null;
        return wanted;
    }

    internal void RequestFocus(ResponseEditorFocus part)
    {
        _focusWanted = part;
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    // Save stopped on this editor: its line, under its button.
    internal void ShowUnfinished() => UnfinishedProblem = HasInput ? ResponseTexts.Unfinished : string.Empty;

    // The comment as typed (SaveItem, :308-336): a copy of the one edited, or
    // a new one; where its response began goes with an empty response.
    internal ReviewerResponseItem Build()
    {
        ReviewerResponseItem draft = Existing is { } existing ? ManuscriptCloneService.CloneReviewerResponse(existing) : new ReviewerResponseItem();
        draft.DecisionId = SelectedDecision?.Id ?? Guid.Empty;
        draft.RevisionRoundNumber = RevisionRound is decimal round ? decimal.ToInt32(Math.Clamp(decimal.Truncate(round), int.MinValue, int.MaxValue)) : 0;
        draft.ReviewerLabel = ReviewerLabel ?? string.Empty;
        draft.Status = SelectedStatus.Status ?? ReviewerResponseStatus.Unresolved;
        draft.CommentText = CommentText ?? string.Empty;
        draft.ActionText = ActionText ?? string.Empty;
        draft.ResponseText = ResponseText ?? string.Empty;
        draft.ManuscriptLocation = ManuscriptLocation ?? string.Empty;
        draft.Notes = Notes ?? string.Empty;

        // Where the response began: a starting point used now, else the one
        // it already had; none once the response is empty (:321-324).
        if (_pendingSuggestion is not null)
        {
            draft.ResponseSuggestion = _pendingSuggestion;
        }

        if (string.IsNullOrWhiteSpace(draft.ResponseText))
        {
            draft.ResponseSuggestion = null;
        }

        return draft;
    }

    // The core's check, beside the field it is about: the field the typed
    // comment leaves wrong in the core's order of checks, else the buttons.
    internal void ShowCheck(ReviewerResponseItem draft, string message)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ClearChecks();
        ResponseEditorFocus at;
        if (draft.DecisionId == Guid.Empty || Decisions.All(choice => choice.Id != draft.DecisionId))
        {
            DecisionProblem = message;
            at = ResponseEditorFocus.Decision;
        }
        else if (draft.RevisionRoundNumber <= 0)
        {
            RoundProblem = message;
            at = ResponseEditorFocus.Round;
        }
        else if (string.IsNullOrWhiteSpace(draft.ReviewerLabel))
        {
            ReviewerProblem = message;
            at = ResponseEditorFocus.Reviewer;
        }
        else if (string.IsNullOrWhiteSpace(draft.CommentText) && string.IsNullOrWhiteSpace(draft.ActionText))
        {
            CommentProblem = message;
            at = ResponseEditorFocus.Comment;
        }
        else
        {
            CheckText = message;
            at = ResponseEditorFocus.Save;
        }

        RequestFocus(at);
    }

    internal void ClearChecks()
    {
        DecisionProblem = string.Empty;
        RoundProblem = string.Empty;
        ReviewerProblem = string.Empty;
        CommentProblem = string.Empty;
        CheckText = string.Empty;
        UnfinishedProblem = string.Empty;
    }

    // Save Comment.
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task Save() => _host.CommitAsync(this);

    private bool CanSave() => _host.CanChange;

    // Cancel: nothing is kept.
    [RelayCommand]
    private void Cancel() => _host.Cancel(this);

    internal void NotifyCommands() => SaveCommand.NotifyCanExecuteChanged();

    // A field changed clears its own check.
    partial void OnSelectedDecisionChanged(ResponseDecisionChoice? value) => DecisionProblem = string.Empty;

    partial void OnRevisionRoundChanged(decimal? value) => RoundProblem = string.Empty;

    partial void OnReviewerLabelChanged(string value) => ReviewerProblem = string.Empty;

    partial void OnCommentTextChanged(string value) => CommentProblem = string.Empty;

    partial void OnActionTextChanged(string value) => CommentProblem = string.Empty;

    private static bool Same(string? typed, string opened) => string.Equals(typed ?? string.Empty, opened, StringComparison.Ordinal);

    // The submission's decisions, numbered from 1 in its order (:89-91).
    internal static List<ResponseDecisionChoice> Choices(JournalSubmission submission)
    {
        List<ResponseDecisionChoice> choices = [];
        foreach (EditorialDecisionEvent decision in (submission.Decisions ?? []).Where(item => item is not null))
        {
            choices.Add(new ResponseDecisionChoice(decision.Id, ResponseTexts.DecisionChoiceLabel(decision, choices.Count + 1)));
        }

        return choices;
    }

    // What the editor opened with.
    private sealed record Opened(
        ResponseDecisionChoice? Decision,
        decimal? Round,
        string Reviewer,
        ResponseStatusChoice Status,
        string Comment,
        string Action,
        string Response,
        string Location,
        string Notes);
}
