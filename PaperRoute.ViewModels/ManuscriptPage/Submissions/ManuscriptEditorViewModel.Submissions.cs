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
    // in-page step). A stage that needs a decision keeps the message alone
    // until the decision editor (wave 4 of #427).
    partial void HeldStageStoppedSave(SaveAttempt attempt)
    {
        if (Copy.HeldStage is PaperStage stage &&
            ManuscriptStagePolicyService.GetRequirement(stage) == ManuscriptStageWorkflowRequirement.ActiveSubmission &&
            Sections.OfType<SubmissionsSection>().FirstOrDefault() is { } submissions)
        {
            submissions.OpenRequired(stage);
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
