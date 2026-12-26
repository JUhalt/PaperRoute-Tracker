using System.Globalization;
using System.Text;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;

// One status in the Show status list or the editor's Status list: its value
// (null for All statuses) and today's words (ReviewerResponseService.FormatStatus).
public sealed record ResponseStatusChoice(ReviewerResponseStatus? Status, string Label)
{
    public override string ToString() => Label;
}

// One decision in the editor's Editorial decision list: its id and today's
// "Decision 1 — Mar 2, 2026 — Major revision" (ReviewerResponseItemForm.vb
// DecisionChoice).
public sealed record ResponseDecisionChoice(Guid Id, string Label)
{
    public override string ToString() => Label;
}

// Today's words of the Reviewer Responses tab (ReviewerResponseMatrixForm.vb
// inline), of the reviewer comment window (ReviewerResponseItemForm.vb) and
// of Export Reviewer Responses (ReviewerResponseExportForm.vb), in one place.
public static class ResponseTexts
{
    // The filter row (ReviewerResponseMatrixForm.vb:98-112).
    public const string FilterLabel = "Show status";

    public const string FilterName = "Filter response status";

    public const string AllStatuses = "All statuses";

    // The list and the details box (:121-142).
    public const string ListName = "Reviewer comments";

    public const string DetailsName = "Selected reviewer comment details";

    // The actions row (:150-160): the text, then what a screen reader reads.
    public const string AddText = "Add Comment...";

    public const string AddName = "Add reviewer comment";

    public const string EditText = "Edit...";

    public const string EditName = "Edit reviewer comment";

    public const string RemoveText = "Remove";

    public const string RemoveName = "Remove reviewer comment";

    public const string MoveUpText = "Move Up";

    public const string MoveUpName = "Move reviewer comment up";

    public const string MoveDownText = "Move Down";

    public const string MoveDownName = "Move reviewer comment down";

    // The line under the actions, inline (:161-166), and the footer's button (:172).
    public const string SaveNote = "Changes here join the manuscript's unsaved changes. Save the manuscript to store them.";

    public const string ExportText = "Export Markdown...";

    // The list's hint when it is empty (EmptyHint, :59-69).
    public const string NoDecisionHint = "Record the editorial decision under Editorial History first; reviewer comments belong to a decision.";

    public const string NoCommentsHint = "No reviewer comments yet. Choose Add Comment... to record the first request.";

    public const string NoneWithStatusHint = "No comments have this status. Choose All statuses to see the complete matrix.";

    // Remove's question (:428-432): Yes and No, No the default.
    public const string RemoveCaption = "Remove Reviewer Comment";

    public const string RemoveQuestion = "Remove this reviewer comment and its response draft?";

    // The editor (ReviewerResponseItemForm.vb:53-130).
    public const string AddHeading = "Add Reviewer Comment";

    public const string EditHeading = "Edit Reviewer Comment";

    public const string Intro = "Link this comment to a recorded decision and enter its revision round.";

    public const string DecisionLabel = "Editorial decision";

    public const string RoundLabel = "Revision round";

    public const string ReviewerLabel = "Reviewer (required)";

    public const string StatusLabel = "Status";

    public const string DecisionName = "Editorial decision";

    public const string RoundName = "Revision round";

    public const string ReviewerName = "Reviewer label";

    public const string StatusName = "Response status";

    // The three tabs of today's window, here three sections in one column,
    // and its group name (:107-118).
    public const string FieldsName = "Reviewer response fields";

    public const string CommentSection = "Comment & action";

    public const string ResponseSection = "Draft response";

    public const string NotesSection = "Location & notes";

    public const string CommentLabel = "Reviewer comment (enter a comment or action)";

    public const string ActionLabel = "Planned or completed action";

    public const string ResponseLabel = "Response draft for the journal";

    public const string LocationLabel = "Manuscript location (page, line, or section)";

    public const string NotesLabel = "Working notes (included in export)";

    public const string SaveText = "Save Comment";

    public const string CancelText = "Cancel";

    // Save stopped on the editor's typed values, in the words of the other
    // editors of the section (DecisionTexts.NewUnfinished).
    public const string Unfinished = "Choose Save Comment to keep this comment, or Cancel.";

    // Export Reviewer Responses (ReviewerResponseExportForm.vb:14-70).
    public const string ExportHeading = "Export Reviewer Responses";

    public const string ExportSavedHeading = "Export Reviewer Responses — Saved";

    public const string ExportIntro = "Review and edit this Markdown before saving. This draft includes unsaved matrix edits; changes here affect only the exported file.";

    // Save stopped on the text changed there and not saved to a file.
    public const string ExportUnfinished = "Choose Save Markdown... to keep your changes to this text, or Close.";

    public const string ExportBoxName = "Editable Markdown export";

    public const string SaveMarkdownText = "Save Markdown...";

    public const string CloseText = "Close";

    public const string PickerTitle = "Save Reviewer Responses";

    public const string SuggestedFileName = "Reviewer responses.md";

    public const string MarkdownFiles = "Markdown";

    public const string TextFiles = "Text";

    public const string CouldNotSave = "The Markdown file could not be saved.";

    // The statuses in the core's order, as today's lists add them.
    public static IReadOnlyList<ResponseStatusChoice> Statuses { get; } =
        [.. Enum.GetValues<ReviewerResponseStatus>().Select(status => new ResponseStatusChoice(status, ReviewerResponseService.FormatStatus(status)))];

    // Show status: All statuses first, chosen at first, then each status.
    public static IReadOnlyList<ResponseStatusChoice> Filters { get; } = [new ResponseStatusChoice(null, AllStatuses), .. Statuses];

    // The comment's line on a row: the comment, else the action, on one line.
    public static string CommentLine(ReviewerResponseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        string comment = string.IsNullOrWhiteSpace(item.CommentText) ? item.ActionText : item.CommentText;
        return (comment ?? string.Empty).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
    }

    // The row's second part, drawn bold beside the pill: "Reviewer 1  ·  Round 2".
    public static string Who(ReviewerResponseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.ReviewerLabel + "  " + '·' + "  Round " + item.RevisionRoundNumber.ToString(CultureInfo.CurrentCulture);
    }

    // What a screen reader reads for a row (ResponseChoice.ToString, :476-483).
    public static string RowName(ReviewerResponseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return ReviewerResponseService.FormatStatus(item.Status) + " " + '·' + " " + item.ReviewerLabel +
            " " + '·' + " Round " + item.RevisionRoundNumber.ToString(CultureInfo.CurrentCulture) + " — " + CommentLine(item);
    }

    // The count beside the filter (RefreshItems, :219): "3 shown / 4 comments".
    public static string Count(int shown, int total) =>
        shown.ToString(CultureInfo.CurrentCulture) + " shown / " + total.ToString(CultureInfo.CurrentCulture) + (total == 1 ? " comment" : " comments");

    // How many comments are done, in the words of today's Deadlines row
    // (DeadlineRow.vb:229-238): addressed and not applicable count as done
    // (DeadlineService.SetCommentProgress); empty with no comment.
    public static string Addressed(int done, int total) =>
        total == 0 ? string.Empty
        : done.ToString(CultureInfo.CurrentCulture) + " of " + total.ToString(CultureInfo.CurrentCulture) + (total == 1 ? " comment addressed" : " comments addressed");

    // A decision in the editor's list (DecisionChoice, ReviewerResponseItemForm.vb:381-391).
    public static string DecisionChoiceLabel(EditorialDecisionEvent decision, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return "Decision " + ordinal.ToString(CultureInfo.CurrentCulture) + " — " +
            decision.DecisionDate.ToString("MMM d, yyyy", CultureInfo.CurrentCulture) + " — " + EditorialDecisionDisplayService.Format(decision.Decision);
    }

    // The selected comment's details (RefreshSelection, ReviewerResponseMatrixForm.vb:333-362).
    public static string Details(JournalSubmission submission, ReviewerResponseItem item)
    {
        ArgumentNullException.ThrowIfNull(submission);
        ArgumentNullException.ThrowIfNull(item);
        List<EditorialDecisionEvent> decisions = [.. (submission.Decisions ?? []).Where(candidate => candidate is not null)];
        var details = new StringBuilder();
        details.AppendLine(item.ReviewerLabel + " — Revision round " + item.RevisionRoundNumber.ToString(CultureInfo.CurrentCulture));
        details.AppendLine("Status: " + ReviewerResponseService.FormatStatus(item.Status));
        int at = decisions.FindIndex(candidate => candidate.Id == item.DecisionId);
        if (at >= 0)
        {
            EditorialDecisionEvent decision = decisions[at];
            details.AppendLine("Decision " + (at + 1).ToString(CultureInfo.CurrentCulture) + ": " +
                decision.DecisionDate.ToString("MMM d, yyyy", CultureInfo.CurrentCulture) + " — " + EditorialDecisionDisplayService.Format(decision.Decision));
        }

        string commentOrigin = AssistantSuggestionService.Describe(item.CommentSuggestion);
        if (commentOrigin.Length > 0)
        {
            details.AppendLine("Comment: " + commentOrigin);
        }

        string responseOrigin = AssistantSuggestionService.Describe(item.ResponseSuggestion);
        if (responseOrigin.Length > 0)
        {
            details.AppendLine("Draft response: " + responseOrigin);
        }

        AppendSection(details, "COMMENT", item.CommentText);
        if (item.CommentSuggestion is { } suggestion && !string.IsNullOrWhiteSpace(suggestion.SourceText))
        {
            AppendSection(details, "SOURCE (FROM THE DECISION LETTER)", suggestion.SourceText);
        }

        AppendSection(details, "ACTION", item.ActionText);
        AppendSection(details, "DRAFT RESPONSE", item.ResponseText);
        AppendSection(details, "MANUSCRIPT LOCATION", item.ManuscriptLocation);
        AppendSection(details, "WORKING NOTES", item.Notes);
        return details.ToString();
    }

    private static void AppendSection(StringBuilder builder, string heading, string? value) =>
        builder.AppendLine().AppendLine(heading).AppendLine(string.IsNullOrWhiteSpace(value) ? "Not recorded" : value);
}
