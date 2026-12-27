using System.Globalization;
using PaperRoute.ViewModels.Board;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;

// One decision in the editor's Decision list: its value and today's label.
public sealed record DecisionChoice(EditorialDecision Decision, string Label)
{
    public override string ToString() => Label;
}

// Today's words of the Editorial History tab (SubmissionDetailsForm.vb:
// 992-1495, 2508-2578), of Record / Edit Editorial Decision
// (AddDecisionForm.vb), of the Overview's revision deadline
// (EditManuscriptForm.vb:2515-2633) and of a Save whose held stage needs a
// decision (EditManuscriptForm.vb:4357-4430), in one place.
public static class DecisionTexts
{
    // The tab's help line and the details box with nothing selected
    // (SubmissionDetailsForm.vb:1148-1158, 1210-1218).
    public const string NoDecisionsHelp = "No editorial decisions recorded yet.";

    public const string SelectHelp = "Select a decision to view, edit, or delete it.";

    public const string NoDecisionsDetails = "No editorial decisions recorded.";

    public const string SelectDetails = "Select a decision to view its details.";

    // The buttons (:1026-1040), and what a screen reader reads for the list
    // and the details box (:1065, 1078).
    public const string EditText = "Edit Decision";

    public const string DeleteText = "Delete Decision";

    public const string AddText = "+ Add Decision";

    public const string AddName = "Add Decision";

    public const string ListName = "Editorial history";

    public const string DetailsName = "Selected decision details";

    // Delete (:1451-1475): refused while reviewer responses use the decision,
    // in the core's words, then today's question.
    public const string DeleteCaption = "Delete Editorial Decision";

    public const string RejectionCountLine = "This may change the manuscript's rejection count.";

    // The editor (AddDecisionForm.vb:94-260).
    public const string RecordHeading = "Record Editorial Decision";

    public const string EditHeading = "Edit Editorial Decision";

    public const string DecisionLabel = "Decision";

    public const string DateLabel = "Decision date";

    public const string DeadlineLabel = "Revision deadline";

    public const string SetDeadlineText = "Set deadline";

    public const string NotesLabel = "Decision / Editor / Reviewer Notes";

    public const string AddDecisionText = "Add Decision";

    public const string SaveChangesText = "Save Changes";

    public const string RecordAndSaveText = "Record and Save";

    public const string CancelText = "Cancel";

    public const string ChooseDecision = "Choose the decision.";

    // The revision deadline's default: thirty days ahead (:186).
    public const int DeadlineDays = 30;

    // Save stopped on an editor's typed values, in the words of the
    // submission editor (SubmissionEditor.NewUnfinished).
    public const string NewUnfinished = "Choose Add Decision to keep this decision, or Cancel.";

    public const string EditUnfinished = "Choose Save Changes to keep these changes, or Cancel.";

    public const string RequiredUnfinished = "Choose Record and Save to keep this decision, or Cancel.";

    // The Overview's Set / Edit... with no submission (EditManuscriptForm.vb:
    // 2542-2555), today a message box captioned "Journal Submission Required".
    public static readonly string SubmissionFirst =
        "Revision deadlines belong to an editorial decision." + Environment.NewLine + Environment.NewLine +
        "Add the journal submission first, then use Revision deadline > Set / Edit to record the decision and its deadline.";

    // A held stage that needs a decision when there is no submission yet
    // (EditManuscriptForm.vb:4366-4379): the submission editor's line.
    public static readonly string RecordSubmissionFirst =
        "This stage requires an editorial decision attached to a Journal Submission." + Environment.NewLine + Environment.NewLine +
        "Record the submission first?";

    // The decision options, in today's order, the first chosen at first
    // (AddDecisionForm.vb:137-146).
    public static IReadOnlyList<DecisionChoice> Choices { get; } =
    [
        new(EditorialDecision.Rejected, "Rejected"),
        new(EditorialDecision.DeskRejected, "Desk Rejected"),
        new(EditorialDecision.RejectedAfterReview, "Rejected After Review"),
        new(EditorialDecision.MajorRevision, "Major Revision"),
        new(EditorialDecision.MinorRevision, "Minor Revision"),
        new(EditorialDecision.ReviseAndResubmit, "Revise and Resubmit"),
        new(EditorialDecision.Accepted, "Accepted"),
        new(EditorialDecision.Withdrawn, "Withdrawn"),
    ];

    // Today's FormatDecision (SubmissionDetailsForm.vb:2543-2578).
    public static string Format(EditorialDecision decision) =>
        Choices.FirstOrDefault(choice => choice.Decision == decision)?.Label ?? "None";

    // Today's DescribeDecisionWorkflowEffect (SubmissionDetailsForm.vb:2508-2540).
    public static string WorkflowEffect(EditorialDecision decision) => decision switch
    {
        EditorialDecision.MajorRevision or EditorialDecision.MinorRevision or EditorialDecision.ReviseAndResubmit =>
            "If this is the latest workflow event, the manuscript is in Revision.",
        EditorialDecision.Accepted =>
            "If this is the latest workflow event, the manuscript is Accepted.",
        EditorialDecision.Rejected or EditorialDecision.DeskRejected or EditorialDecision.RejectedAfterReview =>
            "This closes the submission and returns the manuscript to Draft for rerouting unless a later workflow event exists.",
        EditorialDecision.Withdrawn =>
            "Withdrawn closes this submission and returns the manuscript to Draft for rerouting unless a later workflow event exists.",
        _ => "No lifecycle change is associated with this decision.",
    };

    // A row of the list (FormatDecisionRow, :1173-1177).
    public static string Row(EditorialDecisionEvent decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return decision.DecisionDate.ToString("MMM d, yyyy", CultureInfo.CurrentCulture) + " - " + Format(decision.Decision);
    }

    // The selected decision's details (DecisionSelectionChanged, :1222-1265).
    public static string Details(EditorialDecisionEvent decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        string details = "Decision: " + Format(decision.Decision) + Environment.NewLine +
            "Date: " + decision.DecisionDate.ToString("MMMM d, yyyy", CultureInfo.CurrentCulture);
        if (decision.RevisionDeadline is DateTime deadline)
        {
            details += Environment.NewLine + "Revision deadline: " + deadline.ToString("MMMM d, yyyy", CultureInfo.CurrentCulture);
        }

        details += Environment.NewLine + "Workflow effect: " + WorkflowEffect(decision.Decision);
        string origin = AssistantSuggestionService.Describe(decision.Suggestion);
        if (origin.Length > 0)
        {
            details += Environment.NewLine + origin;
        }

        details += Environment.NewLine + Environment.NewLine + "Notes:" + Environment.NewLine;
        return details + (string.IsNullOrWhiteSpace(decision.Notes) ? "No decision notes were recorded." : decision.Notes);
    }

    // Delete's question (:1459-1475).
    public static string DeleteQuestion(EditorialDecisionEvent decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return "Delete this editorial decision?" + Environment.NewLine + Environment.NewLine +
            Format(decision.Decision) + " - " + decision.DecisionDate.ToString("MMM d, yyyy", CultureInfo.CurrentCulture) +
            Environment.NewLine + Environment.NewLine + RejectionCountLine;
    }

    // What a held stage needs, as today's question begins it
    // (EditManuscriptForm.vb:4401-4416); its "Open the latest submission
    // ... now?" is answered here by opening it.
    public static string Needed(PaperStage stage) =>
        ManuscriptStagePolicyService.GetRequirement(stage) == ManuscriptStageWorkflowRequirement.RevisionDecision
            ? "Revision is driven by a Major Revision, Minor Revision, or Revise & Resubmit decision."
            : BoardRules.FormatStage(stage) + " requires an Accepted editorial decision.";
}
