using Avalonia.Threading;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Insights;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Insights;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.Insights;

// Your Citations and Update from OpenAlex in the harness's target catalog
// (TargetSurfaceCatalog; #433, build 18, CITATIONS): the view on the
// example with its fictional figures; with nothing saved, where it says
// what to do; with saved figures; and the Stage panel before its lookup and
// at its review, over a person's own library held in memory. The answers are the
// tests' own (FakeCitationSource): no surface sends anything. Call on the
// interface thread.
internal static class CitationsSurfaces
{
    // The example: fictional figures, the table, and no update.
    public static InsightsView Example(ILibrarySession session) => View(Shown(session));

    // Nothing saved and no ORCID iD marked: what to do first.
    public static InsightsView Empty() => View(Shown(Own(withOrcid: false, saved: false)));

    // Saved figures in a person's own library, with Update from OpenAlex... on.
    public static InsightsView Saved() => View(Shown(Own(withOrcid: true, saved: true)));

    public static InsightsView Before() => View(Opened(new FakeCitationSource()));

    public static InsightsView Review()
    {
        InsightsViewModel page = Opened(new FakeCitationSource());
        StageViewModel panel = page.Stage.Panel!;
        panel.RunCommand.Execute(null);
        if (!BoardWindow.WaitFor(() => panel.Step == StageStep.Review, StageMachineTests.Limit))
        {
            throw new InvalidOperationException("The lookup did not reach its review: " + panel.StatusLine);
        }

        Dispatcher.UIThread.RunJobs();
        return View(page);
    }

    // A person's own library held in memory, which can be saved: one
    // published manuscript with a DOI and a draft, and the person marked,
    // with or without an ORCID iD.
    public static MemorySession Own(bool withOrcid, bool saved)
    {
        Manuscript mine = Papers.Paper("A Made-Up Study of Mine", PaperStage.Published, ManuscriptLocation.Published);
        mine.Metadata.Doi = CitationAnswers.MineDoi;
        mine.Metadata.PublishedDate = LargeLibraryFixture.Today.AddDays(-400);
        var library = new AuthorLibraryData();
        library.Authors.Add(new AuthorRecord { GivenName = "Avery", FamilyName = "Example", IsMe = true, Orcid = withOrcid ? CitationAnswers.Orcid : string.Empty });
        var session = new MemorySession([mine, Papers.Paper("A Draft")], LargeLibraryFixture.Today, authorLibrary: library)
        {
            Kind = LibraryKind.Own,
            SaveAnswer = SaveOutcome.Saved(null),
        };
        session.Writable();
        if (saved)
        {
            var snapshot = new CitationSnapshot { Orcid = CitationAnswers.Orcid, Source = JournalFactCatalog.OpenAlexSource, RetrievedUtc = CitationAnswers.Retrieved };
            snapshot.Works.AddRange([CitationAnswers.Mine, CitationAnswers.Other]);
            session.Citations = new SavedCitations(snapshot, Unreadable: false);
        }

        return session;
    }

    private static InsightsViewModel Shown(ILibrarySession session)
    {
        InsightsViewModel page = InsightsSurfaces.Visit(session);
        page.SelectedViewIndex = InsightsViewModel.CitationsIndex;
        Dispatcher.UIThread.RunJobs();
        return page;
    }

    private static InsightsViewModel Opened(FakeCitationSource source)
    {
        InsightsViewModel page = Shown(Own(withOrcid: true, saved: true));
        page.CitationSource = () => source;
        page.UpdateCitationsCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        if (page.Stage.Panel is null)
        {
            throw new InvalidOperationException("Update from OpenAlex did not open: " + page.CitationsWhyOff);
        }

        return page;
    }

    private static InsightsView View(InsightsViewModel page) => new() { DataContext = page };
}
