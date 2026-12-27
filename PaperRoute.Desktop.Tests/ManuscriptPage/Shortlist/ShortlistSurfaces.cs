using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Shortlist;

// The SHORTLIST item's target surfaces (TargetSurfaceCatalog; #424, build 9),
// made as the shell makes the manuscript page and shown at the example
// library's manuscript whose submission was rejected: the Overview with the
// Journal shortlist card and its offer of the next journal, and the same
// card with the candidate editor open under the journal that carries Find
// Journals' evidence (its hints shown beside the questions).
internal static class ShortlistSurfaces
{
    public static ManuscriptPageView Offer(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, JournalShortlist card) = Show(session);
        if (!card.HasOffer || card.Rows.Count == 0)
        {
            throw new InvalidOperationException("Page/Manuscript/ShortlistEditor: the example's rejected manuscript did not offer its next journal.");
        }

        return new ManuscriptPageView { DataContext = page };
    }

    public static ManuscriptPageView Editor(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, JournalShortlist card) = Show(session);
        Guid id = page.Copy.Working.JournalShortlist.FirstOrDefault(item => item.Evidence is not null)?.Id
            ?? throw new InvalidOperationException("Page/Manuscript/ShortlistEditor: no shortlisted journal of the example carries evidence.");
        card.Rows.Single(row => row.Id == id).EditCommand.Execute(null);
        if (card.Editor is null)
        {
            throw new InvalidOperationException("Page/Manuscript/ShortlistEditor: Edit... opened no editor.");
        }

        return new ManuscriptPageView { DataContext = page };
    }

    private static (ManuscriptEditorViewModel Page, JournalShortlist Card) Show(ILibrarySession? session)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("The manuscript page needs a library."));
        Manuscript paper = session.Manuscripts.FirstOrDefault(item => item.JournalShortlist.Count > 0 && JournalShortlistService.RerouteOfferFor(item, CoreClock.Now.Date) is not null)
            ?? throw new InvalidOperationException("Page/Manuscript/ShortlistEditor: the example has no rejected manuscript with a shortlist.");
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id));
        return (page, page.Sections.OfType<OverviewSection>().Single().Shortlist);
    }
}
