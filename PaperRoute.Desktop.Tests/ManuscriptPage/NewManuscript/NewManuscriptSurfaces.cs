using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;

// The new-manuscript page's target surface (TargetSurfaceCatalog,
// Page/Manuscript/New): the page as Add Manuscript opens it over the example
// library, made as the shell makes it, with a title typed and Remind me
// checked, so the bar and every field of the new state show.
internal static class NewManuscriptSurfaces
{
    public const string Title = "A Study Begun on the New Page";

    public static ManuscriptPageView Filled(ILibrarySession? session)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("Page/Manuscript/New needs a library."));
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(PageRequest.NewManuscript());
        if (!page.IsNewManuscript)
        {
            throw new InvalidOperationException("Page/Manuscript/New: the page did not open a new manuscript.");
        }

        OverviewSection overview = page.Sections.OfType<OverviewSection>().Single();
        overview.TitleText.Text = Title;
        overview.RemindMe = true;
        return new ManuscriptPageView { DataContext = page };
    }
}
