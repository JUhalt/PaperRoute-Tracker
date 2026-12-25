using Avalonia.Controls;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.Journals;

// The Journals page with Look Up Facts open, as the surface catalog makes
// it (#431, build 16, JOURNALFACTS): before the start, the name search of a
// journal without an ISSN with what OpenAlex found, and the review of what
// the test's own indexes gave. The example's journals are fictional and are
// not looked up, so each surface adds one journal of its own to its library
// (in memory; nothing is saved).
internal static class LookUpFactsSurfaces
{
    public const string Journal = "Open Letters";

    // The review's rows, all drawn.
    public const double ReviewHeight = 1100;

    public static Control Before(ILibrarySession? session) => new Desktop.Journals.JournalsView { DataContext = Opened(session, FakeJournalFacts.Issn) };

    public static Control Search(ILibrarySession? session)
    {
        JournalsViewModel page = Opened(session);
        StageViewModel panel = page.Stage.Panel!;
        LookUpFactsSearch search = ((LookUpFactsStage)panel.Adapter).Search ?? throw new InvalidOperationException("The catalog's journal has no name search.");
        search.FindCommand.Execute(null);
        if (!BoardWindow.WaitFor(() => search.HasMatches && !panel.IsSideRunning, StageMachineTests.Limit))
        {
            throw new InvalidOperationException("The catalog's search did not end: " + panel.StatusLine);
        }

        return new Desktop.Journals.JournalsView { DataContext = page };
    }

    public static Control Review(ILibrarySession? session)
    {
        JournalsViewModel page = Opened(session, FakeJournalFacts.Issn);
        StageViewModel panel = page.Stage.Panel!;
        panel.RunCommand.Execute(null);
        if (!BoardWindow.WaitFor(() => panel is { Step: StageStep.Review, HasRows: true }, StageMachineTests.Limit))
        {
            throw new InvalidOperationException("The catalog's lookup did not reach its review: " + panel.StatusLine);
        }

        return new Desktop.Journals.JournalsView { DataContext = page };
    }

    private static JournalsViewModel Opened(ILibrarySession? session, params string[] issns)
    {
        AuthorLibraryData library = session?.AuthorLibrary ?? throw new InvalidOperationException("Look Up Facts needs a journal library.");
        library.Journals.Add(new JournalRecord { Name = Journal, Issns = [.. issns] });
        JournalsViewModel page = JournalsSurfaces.Model(session, detail: false);
        page.FactsSource = () => new FakeJournalFacts();
        page.SelectedRow = page.Rows.Single(row => row.Text.EndsWith(Journal, StringComparison.Ordinal));
        page.LookUpFactsCommand.Execute(null);
        return page.Stage.Panel is not null ? page : throw new InvalidOperationException("The catalog's Look Up Facts panel did not open: " + page.WhyNoLookUpFacts);
    }
}
