using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.NewManuscript.TitlePage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript.TitlePage;

// Paste a Title Page's target surface (TargetSurfaceCatalog,
// Page/Manuscript/New/TitlePage): the new page over the example library,
// made as the shell makes it, opened as the welcome's chip opens it (the
// panel ready), with today's fictional Word title page pasted, so every
// field, the authors' grid and the summary show.
internal static class TitlePageSurfaces
{
    public static ManuscriptPageView Pasted(ILibrarySession? session)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("Page/Manuscript/New/TitlePage needs a library."));
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(PageRequest.NewManuscript() with { Section = TitlePagePanel.RequestKey });
        TitlePagePanel panel = page.Sections.OfType<OverviewSection>().Single().TitlePage;
        if (!page.IsNewManuscript || !panel.IsOpen)
        {
            throw new InvalidOperationException("Page/Manuscript/New/TitlePage: the new page did not open with its panel.");
        }

        panel.SourceText = TitlePageModelTests.WordTitlePage;
        return new ManuscriptPageView { DataContext = page };
    }
}
