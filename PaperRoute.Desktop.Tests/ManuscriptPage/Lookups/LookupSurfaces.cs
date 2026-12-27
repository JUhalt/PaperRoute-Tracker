using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.Desktop.ManuscriptPage.Overview.Lookups;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Lookups;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Lookups;

// The FINDDOI item's target surfaces (TargetSurfaceCatalog; #422, build 7),
// made as the shell makes the manuscript page, at the Overview of an example
// manuscript: DOI & Crossref Metadata before Look Up and in review of what
// the test's own Crossref gave; Find Journals before Search and with the
// journals the test's own OpenAlex gave. Nothing is sent anywhere. Each
// brings its open panel into view once it is shown, as the page does when
// the panel opens.
internal static class LookupSurfaces
{
    public static ManuscriptPageView CrossrefBefore(ILibrarySession? session) => View(Crossref(session).Page);

    public static ManuscriptPageView CrossrefReview(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, OverviewLookups lookups) = Crossref(session);
        Run(lookups, "Stage/CrossrefMetadata");
        return View(page);
    }

    public static ManuscriptPageView FindJournalsBefore(ILibrarySession? session) => View(FindJournals(session).Page);

    public static ManuscriptPageView FindJournalsReview(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, OverviewLookups lookups) = FindJournals(session);
        StageViewModel panel = Run(lookups, "Stage/FindJournals");

        // The journal whose examples came with the search, so no more is read.
        panel.SelectedRow = panel.Review!.Rows.First(row => row.Id is JournalSuggestion { ExamplesLoaded: true });
        Dispatcher.UIThread.RunJobs();
        return View(page);
    }

    // The page's view; once it is loaded, its open panel is scrolled into
    // view: laid out first, as the page does it (LookupKeyboard), and once
    // more when the parts that draw later have their full height.
    private static ManuscriptPageView View(ManuscriptEditorViewModel page)
    {
        var view = new ManuscriptPageView { DataContext = page };
        view.Loaded += (_, _) =>
        {
            Dispatcher.UIThread.Post(Scroll, DispatcherPriority.Background);
            Dispatcher.UIThread.Post(Scroll, DispatcherPriority.ContextIdle);
        };
        return view;

        void Scroll()
        {
            view.UpdateLayout();
            view.GetVisualDescendants().OfType<LookupPanel>().FirstOrDefault(panel => panel.IsEffectivelyVisible)?.BringIntoView();
        }
    }

    private static StageViewModel Run(OverviewLookups lookups, string surface)
    {
        StageViewModel panel = lookups.Slot!.Panel!;
        panel.RunCommand.Execute(null);
        return BoardWindow.WaitFor(() => panel is { Step: StageStep.Review, HasRows: true }, StageMachineTests.Limit)
            ? panel
            : throw new InvalidOperationException(surface + ": the catalog's lookup did not reach its review: " + panel.StatusLine);
    }

    private static (ManuscriptEditorViewModel Page, OverviewLookups Lookups) Crossref(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, OverviewLookups lookups) = Show(session, paper => DoiNormalizer.IsValid(DoiNormalizer.Normalize(paper.Metadata?.Doi ?? string.Empty)));
        lookups.PublicationSource = () => new FakeCrossref();
        lookups.OpenCrossrefCommand.Execute(null);
        if (lookups.CrossrefPanel is not { Adapter: CrossrefMetadataStage stage })
        {
            throw new InvalidOperationException("Stage/CrossrefMetadata: the panel did not open: " + lookups.CrossrefWhyOff);
        }

        if (stage.CheckInput().Count > 0)
        {
            stage.Input.Doi = "10.5555/example.lookup";
        }

        return (page, lookups);
    }

    private static (ManuscriptEditorViewModel Page, OverviewLookups Lookups) FindJournals(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, OverviewLookups lookups) = Show(session, paper => (paper.Metadata?.Keywords?.Count ?? 0) > 0);
        lookups.JournalsSource = () => new FakeJournals();
        lookups.OpenFindJournalsCommand.Execute(null);
        if (lookups.FindJournalsPanel is not { Adapter: FindJournalsStage stage })
        {
            throw new InvalidOperationException("Stage/FindJournals: the panel did not open: " + lookups.FindJournalsWhyOff);
        }

        if (stage.CheckInput().Count > 0)
        {
            stage.Input.NewKeyword = "anchoring";
            stage.Input.AddKeywordCommand.Execute(null);
        }

        return (page, lookups);
    }

    // The manuscript page at the Overview of the first example manuscript
    // that suits the lookup, else of the first.
    private static (ManuscriptEditorViewModel Page, OverviewLookups Lookups) Show(ILibrarySession? session, Func<Manuscript, bool> suits)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("The manuscript page needs a library."));
        Manuscript paper = session.Manuscripts.FirstOrDefault(suits) ?? session.Manuscripts.FirstOrDefault()
            ?? throw new InvalidOperationException("The example has no manuscript.");
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id, OverviewSection.SectionKey));
        return (page, page.Sections.OfType<OverviewSection>().Single().Lookups);
    }
}
