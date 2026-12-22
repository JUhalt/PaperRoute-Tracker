using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Correspondence;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Correspondence;

// The Correspondence & Files' target surface (TargetSurfaceCatalog), made as
// the shell makes the page (the catalog's row over the shell's services) and
// shown at the example's first Pipeline manuscript with a submission, on the
// Correspondence & Files tab of its latest submission, the one the section
// selects: + Add Item open with today's check shown under the title (88).
internal static class CorrespondenceSurfaces
{
    public static ManuscriptPageView Editing(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, CorrespondenceList list) = Open(session);
        list.AddCommand.Execute(null);
        CorrespondenceEditor editor = list.Editor ?? throw new InvalidOperationException("Page/Manuscript/Submissions/CorrespondenceEditor: the editor did not open.");
        editor.SaveCommand.Execute(null);
        if (!editor.HasTitleProblem)
        {
            throw new InvalidOperationException("Page/Manuscript/Submissions/CorrespondenceEditor: the check did not show.");
        }

        return new ManuscriptPageView { DataContext = page };
    }

    // The first Pipeline manuscript with a submission.
    public static Manuscript WithSubmission(ILibrarySession session) =>
        session.Manuscripts.FirstOrDefault(item => item.Location == ManuscriptLocation.Pipeline && item.Submissions.Count > 0)
        ?? throw new InvalidOperationException("The example has no Pipeline manuscript with a submission.");

    public static JournalSubmission Latest(Manuscript paper) =>
        paper.Submissions.OrderBy(item => item.SubmittedDate).Last();

    private static (ManuscriptEditorViewModel Page, CorrespondenceList List) Open(ILibrarySession? session)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("The manuscript page needs a library."));
        Manuscript paper = WithSubmission(session);
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id, SubmissionsSection.SectionKey));
        SubmissionsSection section = page.Sections.OfType<SubmissionsSection>().Single();
        section.DetailTab = SubmissionsSection.CorrespondenceTab;
        return (page, section.Correspondence);
    }
}
