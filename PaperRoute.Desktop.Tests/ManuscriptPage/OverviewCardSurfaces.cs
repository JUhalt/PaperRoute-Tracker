using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Shared;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// The OVERVIEW item's target surfaces (TargetSurfaceCatalog; #424, build 9),
// made as the shell makes the manuscript page and shown at a manuscript of
// the example library: the Overview of the filed manuscript (the File Drawer
// card), and the Journal Library chooser open under the Target journal
// field, at its list with a journal selected and at its Add a journal form
// with the name's problem shown.
internal static class OverviewCardSurfaces
{
    public static ManuscriptPageView FileDrawer(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, OverviewSection overview) = Show(session, paper => paper.Location == ManuscriptLocation.FileDrawer);
        if (!overview.ShowsFileDrawer)
        {
            throw new InvalidOperationException("Page/Manuscript/Overview: the filed manuscript did not show its File Drawer card.");
        }

        return new ManuscriptPageView { DataContext = page };
    }

    public static ManuscriptPageView ChooserList(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, OverviewSection overview) = Show(session, Linked);
        JournalChooserViewModel chooser = Opened(overview);
        chooser.SelectedMatch = chooser.Matches.FirstOrDefault();
        return new ManuscriptPageView { DataContext = page };
    }

    public static ManuscriptPageView ChooserForm(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, OverviewSection overview) = Show(session, Linked);
        JournalChooserViewModel chooser = Opened(overview);
        chooser.StartAddingCommand.Execute(null);
        chooser.AddCommand.Execute(null);
        if (!chooser.HasNameProblem)
        {
            throw new InvalidOperationException("Part/JournalChooser: Add with no name did not show its problem.");
        }

        return new ManuscriptPageView { DataContext = page };
    }

    // A Pipeline draft linked to a journal of the library.
    private static bool Linked(Manuscript paper) =>
        paper.Location == ManuscriptLocation.Pipeline && paper.CurrentStage == PaperStage.Draft && paper.TargetJournalId is not null;

    private static JournalChooserViewModel Opened(OverviewSection overview)
    {
        JournalChooserViewModel chooser = overview.Chooser;
        chooser.OpenCommand.Execute(null);
        if (!chooser.IsOpen || chooser.Matches.Count == 0)
        {
            throw new InvalidOperationException("Part/JournalChooser: the chooser did not open on the example's journals.");
        }

        return chooser;
    }

    private static (ManuscriptEditorViewModel Page, OverviewSection Overview) Show(ILibrarySession? session, Func<Manuscript, bool> which)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("The manuscript page needs a library."));
        Manuscript paper = session.Manuscripts.First(which);
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id));
        return (page, page.Sections.OfType<OverviewSection>().Single());
    }
}
