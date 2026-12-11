using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Versions;

// The Versions section's target surfaces (TargetSurfaceCatalog), each made as
// the shell makes the page (the catalog's row over the shell's services) and
// shown at the example's Pipeline manuscript with the most versions: the list
// with the selected version's details, and the selected version's edit mode.
internal static class VersionsSurfaces
{
    public static ManuscriptPageView List(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, _) = Show(session);
        return new ManuscriptPageView { DataContext = page };
    }

    public static ManuscriptPageView Editing(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, VersionsSection section) = Show(session);
        section.EditDetailsCommand.Execute(null);
        if (section.Editor is null)
        {
            throw new InvalidOperationException("Page/Manuscript/Versions/VersionEditor: the edit mode did not open.");
        }

        return new ManuscriptPageView { DataContext = page };
    }

    // The example's Pipeline manuscript with the most versions.
    internal static Manuscript Paper(ILibrarySession session) =>
        session.Manuscripts
            .Where(item => item.Location == ManuscriptLocation.Pipeline && item.Versions.Count > 0)
            .OrderByDescending(item => item.Versions.Count)
            .FirstOrDefault()
        ?? throw new InvalidOperationException("The example has no Pipeline manuscript with a version.");

    private static (ManuscriptEditorViewModel Page, VersionsSection Section) Show(ILibrarySession? session)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("The manuscript page needs a library."));
        Manuscript paper = Paper(session);
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id, VersionsSection.SectionKey));
        return (page, page.Sections.OfType<VersionsSection>().Single());
    }
}
