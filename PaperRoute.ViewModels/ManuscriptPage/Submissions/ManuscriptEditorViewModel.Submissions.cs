using PaperRoute.ViewModels.ManuscriptPage.Submissions;

namespace PaperRoute.ViewModels.ManuscriptPage;

// The frame's side of the Submissions section (#427, build 12, SUBMISSIONS).
public sealed partial class ManuscriptEditorViewModel
{
    // Save's step 6 stopped on a held stage. When the stage needs an active
    // Journal Submission record (Submitted, Under Review), today's window
    // asked to record the submission and then saved
    // (EditManuscriptForm.vb:4260-4330); here, nothing has been written, the
    // stage stays held with its message, and the Submissions section opens
    // its new-submission editor with Record and Save (#161 question 12, an
    // in-page step). When it needs a decision (Revision, Accepted, In Press,
    // Published; target map row 86, DECISIONS), the latest submission's
    // Editorial History opens a new decision with Record and Save
    // (EditManuscriptForm.vb:4357-4460); with no submission yet, the
    // submission comes first, as today's "Record the submission first?",
    // and its Record and Save stops here again for the decision.
    partial void HeldStageStoppedSave(SaveAttempt attempt)
    {
        if (Copy.HeldStage is not PaperStage stage ||
            Sections.OfType<SubmissionsSection>().FirstOrDefault() is not { } submissions)
        {
            return;
        }

        switch (ManuscriptStagePolicyService.GetRequirement(stage))
        {
            case ManuscriptStageWorkflowRequirement.ActiveSubmission:
                submissions.OpenRequired(stage);
                break;

            case ManuscriptStageWorkflowRequirement.RevisionDecision:
            case ManuscriptStageWorkflowRequirement.AcceptanceDecision:
                if (ManuscriptAttentionService.GetLatestSubmission(Copy.Working) is { } latest)
                {
                    submissions.OpenRequiredDecision(stage, latest.Id);
                }
                else
                {
                    submissions.OpenRequired(stage);
                }

                break;
        }
    }

    // The Submissions section on one submission, for a deadline opened from
    // the Deadlines page (EditManuscriptForm.vb ShowSubmission; its reviewer
    // responses wait for their own tab): true when that row is selected.
    public bool ShowSubmission(Guid submissionId) =>
        ShowSection(ManuscriptSectionKeys.Submissions) &&
        Sections.OfType<SubmissionsSection>().FirstOrDefault() is { } submissions &&
        submissions.ShowSubmission(submissionId);
}
