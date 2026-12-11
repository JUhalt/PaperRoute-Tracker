using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// The manuscript page's target surfaces (TargetSurfaceCatalog), each made
// as the shell makes the page (the catalog's row over the shell's services)
// and shown at a manuscript of the example library: the frame with a title
// edited (the bar shown), the missing manuscript, and the Overview with a
// stage that needs a step held (the stage message shown).
internal static class ManuscriptSurfaces
{
    public static ManuscriptPageView Edited(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, _) = Show(session, paper => paper.Location == ManuscriptLocation.Pipeline);
        Overview(page).TitleText.Text = page.Copy.Working.Title + " (revised)";
        return new ManuscriptPageView { DataContext = page };
    }

    public static ManuscriptPageView Missing(ILibrarySession? session)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("Page/Manuscript/Missing needs a library."));
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(Services(shell));
        page.Shown(new PageRequest(PageKey.Manuscript, Guid.NewGuid()));
        return new ManuscriptPageView { DataContext = page };
    }

    public static ManuscriptPageView StageMessage(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, _) = Show(session, paper => paper.Location == ManuscriptLocation.Pipeline && paper.CurrentStage is PaperStage.Idea or PaperStage.Draft);
        OverviewSection overview = Overview(page);
        overview.SelectedStage = overview.Stages.Single(stage => stage.Stage == PaperStage.Accepted);
        if (page.SaveAsync().GetAwaiter().GetResult() || !overview.HasStageMessage)
        {
            throw new InvalidOperationException("Page/Manuscript/Overview: the held stage did not show its message.");
        }

        return new ManuscriptPageView { DataContext = page };
    }

    private static (ManuscriptEditorViewModel Page, Manuscript Paper) Show(ILibrarySession? session, Func<Manuscript, bool> which)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("The manuscript page needs a library."));
        Manuscript paper = session.Manuscripts.First(which);
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(Services(shell));
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id));
        return (page, paper);
    }

    private static ShellServices Services(ShellViewModel shell) =>
        (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services;

    private static OverviewSection Overview(ManuscriptEditorViewModel page) =>
        page.Sections.OfType<OverviewSection>().Single();
}
