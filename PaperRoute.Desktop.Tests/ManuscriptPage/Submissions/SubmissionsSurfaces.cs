using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions;

// The Submissions section's target surfaces (TargetSurfaceCatalog), each made
// as the shell makes the page (the catalog's row over the shell's services)
// and shown at the example's first Pipeline manuscript with a submission:
// the list with its most recent submission selected and its detail pane, and
// the selected submission's editor with the journal emptied and its problem
// shown.
internal static class SubmissionsSurfaces
{
    public static ManuscriptPageView Rows(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, SubmissionsSection section) = Show(session);
        if (section.SelectedRow is null)
        {
            throw new InvalidOperationException("Page/Manuscript/Submissions: no submission was selected.");
        }

        return new ManuscriptPageView { DataContext = page };
    }

    public static ManuscriptPageView Editing(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, SubmissionsSection section) = Show(session);
        section.EditCommand.Execute(null);
        SubmissionEditor editor = section.Editor ?? throw new InvalidOperationException("Page/Manuscript/Submissions/SubmissionEditor: the editor did not open.");
        editor.JournalName = string.Empty;
        editor.SaveCommand.Execute(null);
        if (!editor.HasJournalProblem)
        {
            throw new InvalidOperationException("Page/Manuscript/Submissions/SubmissionEditor: the journal's problem did not show.");
        }

        return new ManuscriptPageView { DataContext = page };
    }

    private static (ManuscriptEditorViewModel Page, SubmissionsSection Section) Show(ILibrarySession? session)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("The manuscript page needs a library."));
        Manuscript paper = session.Manuscripts.FirstOrDefault(item => item.Location == ManuscriptLocation.Pipeline && item.Submissions.Count > 0)
            ?? throw new InvalidOperationException("The example has no Pipeline manuscript with a submission.");
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id, SubmissionsSection.SectionKey));
        return (page, page.Sections.OfType<SubmissionsSection>().Single());
    }
}
