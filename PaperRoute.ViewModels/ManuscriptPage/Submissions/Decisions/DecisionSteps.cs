namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;

// What a decision kept, changed or deleted does to the working copy, as
// today's windows did it to the manuscript they edited; each runs inside
// the working copy's edit door (WorkingCopy.Edit), never on its own.
internal static class DecisionSteps
{
    // + Add Decision (RecordDecision, SubmissionDetailsForm.vb:1287-1305) and
    // the Overview's Set / Edit... with no decision yet
    // (EditManuscriptForm.vb:2576-2584): the decision joins the submission's
    // history and the manuscript is put right from it. Record and Save then
    // puts the manuscript right from its latest workflow event, as today's
    // Save did after the submission's window closed (:4449-4458).
    public static void Add(Manuscript working, Guid submissionId, EditorialDecisionEvent built, bool reconcile)
    {
        if (Find(working, submissionId) is not { } submission)
        {
            return;
        }

        submission.Decisions ??= [];
        submission.Decisions.Add(built);
        ManuscriptLifecycleService.ApplyDecision(working, submission, built);
        if (reconcile)
        {
            ManuscriptLifecycleService.ReconcileFromLatestWorkflow(working, allowSameDay: true);
            ManuscriptLifecycleService.ReconcileAfterWorkflowMutation(working);
        }
    }

    // Edit Decision (SubmissionDetailsForm.vb:1399-1425): the decision put in
    // place of the one edited, and the manuscript put right from it, or else
    // from what is left (reconcileWhenNotApplied). The Overview's Edit...
    // (EditManuscriptForm.vb:2602-2623) applies it alone.
    public static void Replace(Manuscript working, Guid submissionId, EditorialDecisionEvent built, bool reconcileWhenNotApplied)
    {
        if (Find(working, submissionId) is not { Decisions: { } decisions } submission)
        {
            return;
        }

        int at = decisions.FindIndex(item => item is not null && item.Id == built.Id);
        if (at < 0)
        {
            return;
        }

        decisions[at] = built;
        if (!ManuscriptLifecycleService.ApplyDecision(working, submission, built) && reconcileWhenNotApplied)
        {
            ManuscriptLifecycleService.ReconcileAfterWorkflowMutation(working);
        }
    }

    // Delete Decision (SubmissionDetailsForm.vb:1481-1491): the decision
    // leaves the submission and the stage is put right from what is left.
    public static void Remove(Manuscript working, Guid submissionId, Guid decisionId)
    {
        if (Find(working, submissionId) is not { Decisions: { } decisions } ||
            decisions.FirstOrDefault(item => item is not null && item.Id == decisionId) is not { } gone)
        {
            return;
        }

        decisions.Remove(gone);
        ManuscriptLifecycleService.ReconcileAfterDecisionRemoval(working, gone);
    }

    public static JournalSubmission? Find(Manuscript manuscript, Guid submissionId) =>
        (manuscript.Submissions ?? []).FirstOrDefault(item => item is not null && item.Id == submissionId);

    public static EditorialDecisionEvent? FindDecision(Manuscript manuscript, Guid submissionId, Guid decisionId) =>
        (Find(manuscript, submissionId)?.Decisions ?? []).FirstOrDefault(item => item is not null && item.Id == decisionId);
}
