using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Responses;

// The Reviewer Responses' target surfaces (TargetSurfaceCatalog), made as the
// shell makes the page (the catalog's row over the shell's services) and
// shown at the example's first Pipeline manuscript whose latest submission,
// the one the section selects, has reviewer comments, on its Reviewer
// Responses tab: Add Comment... open with today's check shown beside the
// reviewer field (92), and Export Markdown...'s panel open (93).
internal static class ResponsesSurfaces
{
    public static ManuscriptPageView Editing(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, ReviewerResponsesList responses) = Open(session);
        responses.AddCommand.Execute(null);
        ResponseEditor editor = responses.Editor ?? throw new InvalidOperationException("Page/Manuscript/Submissions/ReviewerCommentEditor: the editor did not open.");
        editor.SelectedDecision ??= editor.Decisions[^1];
        editor.SaveCommand.Execute(null);
        if (!editor.HasReviewerProblem)
        {
            throw new InvalidOperationException("Page/Manuscript/Submissions/ReviewerCommentEditor: the check did not show.");
        }

        return new ManuscriptPageView { DataContext = page };
    }

    public static ManuscriptPageView Exporting(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, ReviewerResponsesList responses) = Open(session);
        responses.OpenExportCommand.Execute(null);
        if (responses.Export is not { Markdown.Length: > 0 })
        {
            throw new InvalidOperationException("Page/Manuscript/Submissions/ResponseExport: the export panel did not open.");
        }

        return new ManuscriptPageView { DataContext = page };
    }

    // The Pipeline manuscript whose latest submission has reviewer comments.
    public static Manuscript WithComments(ILibrarySession session) =>
        session.Manuscripts.FirstOrDefault(item => item.Location == ManuscriptLocation.Pipeline && item.Submissions.Count > 0 && Latest(item).ReviewerResponses.Count > 0)
        ?? throw new InvalidOperationException("The example has no Pipeline manuscript whose latest submission has reviewer comments.");

    public static JournalSubmission Latest(Manuscript paper) =>
        paper.Submissions.OrderBy(item => item.SubmittedDate).Last();

    private static (ManuscriptEditorViewModel Page, ReviewerResponsesList Responses) Open(ILibrarySession? session)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("The manuscript page needs a library."));
        Manuscript paper = WithComments(session);
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id, SubmissionsSection.SectionKey));
        SubmissionsSection section = page.Sections.OfType<SubmissionsSection>().Single();
        section.DetailTab = SubmissionsSection.ResponsesTab;
        return (page, section.Responses);
    }
}