using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Decisions;

// The decision editor's target surface (TargetSurfaceCatalog), made as the
// shell makes the page (the catalog's row over the shell's services) and
// shown at the example's first Pipeline manuscript with a submission: + Add
// Decision open in the Editorial History, with no decision chosen and
// today's check shown beside its buttons.
internal static class DecisionsSurfaces
{
    public static ManuscriptPageView Editing(ILibrarySession? session)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("The manuscript page needs a library."));
        Manuscript paper = session.Manuscripts.FirstOrDefault(item => item.Location == ManuscriptLocation.Pipeline && item.Submissions.Count > 0)
            ?? throw new InvalidOperationException("The example has no Pipeline manuscript with a submission.");
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id, SubmissionsSection.SectionKey));
        DecisionsList decisions = page.Sections.OfType<SubmissionsSection>().Single().Decisions;
        decisions.AddCommand.Execute(null);
        DecisionEditor editor = decisions.Editor ?? throw new InvalidOperationException("Page/Manuscript/Submissions/DecisionEditor: the editor did not open.");
        editor.SelectedChoice = null;
        editor.SaveCommand.Execute(null);
        if (!editor.HasCheckText)
        {
            throw new InvalidOperationException("Page/Manuscript/Submissions/DecisionEditor: the check did not show.");
        }

        return new ManuscriptPageView { DataContext = page };
    }
}
