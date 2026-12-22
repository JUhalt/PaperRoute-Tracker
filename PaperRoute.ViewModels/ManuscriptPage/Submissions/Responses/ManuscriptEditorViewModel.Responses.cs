using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.ManuscriptPage;

// The frame's side of the Reviewer Responses tab (#427, build 12, REVIEWS).
public sealed partial class ManuscriptEditorViewModel
{
    // The window's dialogs, asked when they are used (the shell gives its
    // window's once shown): Export Markdown's save picker.
    internal IWindowDialogs Dialogs => _interactions.Dialogs;

    // The Submissions section on one submission's Reviewer Responses, for a
    // revision with reviewer comments opened from the Deadlines page
    // (EditManuscriptForm.vb ShowSubmission with showResponses, :718-733):
    // true when that row is selected and its tab shown.
    public bool ShowReviewerResponses(Guid submissionId)
    {
        if (!ShowSubmission(submissionId) || Sections.OfType<SubmissionsSection>().FirstOrDefault() is not { } submissions)
        {
            return false;
        }

        submissions.ShowResponsesTab();
        return true;
    }
}
