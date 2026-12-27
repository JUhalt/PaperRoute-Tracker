using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Authors;

// The Authors section's target surfaces (TargetSurfaceCatalog), each made as
// the shell makes the page (the catalog's row over the shell's services) and
// shown at the example's manuscript with three authors: the rows as they
// open, and a row's editor open with New person... open and its name
// problem shown.
internal static class AuthorsSurfaces
{
    public static ManuscriptPageView Rows(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, _) = Show(session);
        return new ManuscriptPageView { DataContext = page };
    }

    public static ManuscriptPageView Editing(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, AuthorsSection section) = Show(session);
        section.Rows[1].EditCommand.Execute(null);
        AuthorEditor editor = section.Editor ?? throw new InvalidOperationException("Page/Manuscript/Authors/AuthorRow: the editor did not open.");
        editor.StartNewPersonCommand.Execute(null);
        NewPersonForm person = editor.NewPerson ?? throw new InvalidOperationException("Page/Manuscript/Authors/AuthorRow: New person did not open.");
        person.AddCommand.Execute(null);
        if (!person.HasNameProblem)
        {
            throw new InvalidOperationException("Page/Manuscript/Authors/AuthorRow: New person's problem did not show.");
        }

        return new ManuscriptPageView { DataContext = page };
    }

    private static (ManuscriptEditorViewModel Page, AuthorsSection Section) Show(ILibrarySession? session)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("The manuscript page needs a library."));
        Manuscript paper = session.Manuscripts.FirstOrDefault(item => item.Location == ManuscriptLocation.Pipeline && item.Authors.Count == 3)
            ?? throw new InvalidOperationException("The example has no Pipeline manuscript with three authors.");
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id, AuthorsSection.SectionKey));
        return (page, page.Sections.OfType<AuthorsSection>().Single());
    }
}
