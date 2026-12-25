using System.Globalization;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels.Insights;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.Board.Papers;

namespace PaperRoute.Desktop.Tests.Insights;

// The Insights page without a window (#433): each test names the Windows
// Forms code it pins, in ManuscriptPipeline\Form1.Insights.vb unless it says
// otherwise. The page is made over the tests' navigator (TestPages: a
// library held in memory, fake pages), under the fixed day Papers.Today.
// Every figure is the core's own (RouteAnalyticsService, RouteMapService),
// worked out here again from the same records and compared.
[TestClass]
public sealed class InsightsViewModelTests : StorageCheckedTests
{
    // 30.5 as the grid writes a Double.
    private static readonly string Half = 30.5.ToString(CultureInfo.CurrentCulture);

    private sealed class Harness
    {
        public Harness(IEnumerable<Manuscript> manuscripts, AuthorLibraryData? library = null)
        {
            Pages = new TestPages([.. manuscripts]);
            Pages.Session.AuthorLibrary = library;
            Page = new InsightsViewModel(Pages.Navigator.Services);
        }

        public TestPages Pages { get; }

        public MemorySession Session => Pages.Session;

        public InsightsViewModel Page { get; }

        public LibraryStatistics Expected =>
            RouteAnalyticsService.ForLibrary(Session.Manuscripts, Session.Today, Session.AuthorLibrary?.Journals ?? []);

        public Harness Show()
        {
            Page.Shown(PageRequest.ForPage(PageKey.Insights));
            return this;
        }

        public List<string> Tiles => [.. Page.Tiles.Select(tile => tile.Text)];

        public List<string> Column(InsightsTable table, int index) => [.. table.Rows.Select(row => row.Texts[index])];

        public void Sort(InsightsTable table, string key) => table.SortCommand.Execute(table.Columns.Single(column => column.Key == key));
    }

    private static Harness Example()
    {
        (List<Manuscript> manuscripts, AuthorLibraryData library) = ExampleLibraryService.Create(Today);
        return new Harness(manuscripts, library).Show();
    }

    // A paper sent to a journal on a day, with its decisions, each days after the submission.
    private static JournalSubmission Sent(string journal, int daysAgo, params (EditorialDecision Decision, int AfterDays)[] decisions)
    {
        var submission = new JournalSubmission { JournalName = journal, SubmittedDate = Today.AddDays(-daysAgo) };
        foreach ((EditorialDecision decision, int after) in decisions)
        {
            submission.Decisions.Add(new EditorialDecisionEvent { Decision = decision, DecisionDate = Today.AddDays(-daysAgo + after) });
        }

        return submission;
    }

    // Records with a missing and an inconsistent date, a journal spelt two
    // ways, and a paper never submitted.
    private static Manuscript[] Gaps()
    {
        Manuscript accepted = Paper("Accepted paper", PaperStage.Published, ManuscriptLocation.Published)
            .With(Sent("Journal A", 300, (EditorialDecision.MajorRevision, 40), (EditorialDecision.Accepted, 120)));
        accepted.Metadata.PublishedDate = Today.AddDays(-100);

        Manuscript variant = Paper("Variant paper", PaperStage.UnderReview)
            .With(Sent("J. A", 200, (EditorialDecision.RejectedAfterReview, 90)), Sent("Journal A", 60, (EditorialDecision.MinorRevision, 21)));

        // A decision dated before its submission: a slip, left out.
        Manuscript slipped = Paper("Slipped paper", PaperStage.Draft)
            .With(Sent("Journal B", 30, (EditorialDecision.DeskRejected, -5)));

        // A submission with no decision yet.
        Manuscript waiting = Paper("Waiting paper", PaperStage.UnderReview).With(Sent("Journal B", 12));

        Manuscript idea = Paper("Idea paper", PaperStage.Idea);
        return [accepted, variant, slipped, waiting, idea];
    }

    // The four figures across the top are the core's on the example, worded
    // as FillInsightTiles words them (:381-402): counts, then each median
    // with the records it rests on.
    [TestMethod]
    public void TheExampleFiguresAreTheCoresOwn()
    {
        Harness harness = Example();
        LibraryStatistics expected = harness.Expected;
        IReadOnlyList<Manuscript> manuscripts = harness.Session.Manuscripts;
        int published = manuscripts.Count(item => item.Location == ManuscriptLocation.Published);
        int submissions = expected.Submissions.Count();
        Assert.IsTrue(expected.MedianDaysToFirstDecision.HasValue && expected.MedianDaysToAcceptance.HasValue, "The example has both medians.");

        CollectionAssert.AreEqual(
            new[]
            {
                Count(manuscripts.Count) + " manuscripts  ·  " + Count(published) + " published",
                Count(submissions) + " submissions  ·  " + Count(expected.CountOutcome(SubmissionOutcome.Accepted)) + " accepted",
                Days(expected.MedianDaysToFirstDecision.Value!.Value) + " median to a first decision (of " + Count(expected.MedianDaysToFirstDecision.SampleSize) + ")",
                Days(expected.MedianDaysToAcceptance.Value!.Value) + " median from first submission to acceptance (of " + Count(expected.MedianDaysToAcceptance.SampleSize) + ")",
            },
            harness.Tiles);
        CollectionAssert.AreEqual(new[] { false, false, true, true }, harness.Page.Tiles.Select(tile => tile.IsMedian).ToArray(), "The medians are drawn in the accent.");
        Assert.IsTrue(harness.Page.HasFigures);
        Assert.IsFalse(harness.Page.IsCalculating);
        Assert.AreEqual(0, harness.Session.SavesAsked, "Insights changes no record.");
    }

    // Your Journals on the example: every journal in the core's order, each
    // row's nine values as CreateJournalsGrid fills them (:476-489), and the
    // tabs' counts (:347-348).
    [TestMethod]
    public void TheExampleJournalsAreTheCoresOwn()
    {
        Harness harness = Example();
        LibraryStatistics expected = harness.Expected;
        Assert.IsTrue(harness.Page.IsJournalsView, "A visit begins on Your Journals.");
        Assert.HasCount(expected.Journals.Count, harness.Page.Journals.Rows);
        for (int index = 0; index < expected.Journals.Count; index++)
        {
            JournalHistory history = expected.Journals[index];
            var row = (InsightsJournalRow)harness.Page.Journals.Rows[index];
            CollectionAssert.AreEqual(
                new[]
                {
                    history.JournalName,
                    Count(history.Count),
                    Count(history.CountOutcome(SubmissionOutcome.Accepted)),
                    Count(history.WithRevisions),
                    Count(history.CountOutcome(SubmissionOutcome.RejectedAfterReview) + history.CountOutcome(SubmissionOutcome.Rejected)),
                    Count(history.CountOutcome(SubmissionOutcome.DeskRejected)),
                    Cell(history.MedianDaysToFirstDecision),
                    Cell(history.MedianReviewDays),
                    history.LastSubmitted.ToString("d", CultureInfo.CurrentCulture),
                },
                row.Texts.ToArray(),
                history.JournalName);
        }

        CollectionAssert.AreEqual(
            new[] { "Your Journals (" + Count(expected.Journals.Count) + ")", "Your Routes (" + Count(expected.Manuscripts.Count(item => item.Submissions.Count > 0)) + ")", "Route Map", "Your Citations" },
            harness.Page.Views.Select(view => view.TabText).ToArray());
        CollectionAssert.AreEqual(InsightsTables.JournalHeaders.ToArray(), harness.Page.Journals.Columns.Select(column => column.Header).ToArray());
        Assert.AreSame(harness.Page.Journals.Rows[0], harness.Page.Journals.SelectedRow, "The first row is current, as a new grid makes it.");
    }

    // Your Routes on the example: every manuscript with a submission, in the
    // library's order, with today's eight values (:532-545).
    [TestMethod]
    public void TheExampleRoutesAreTheCoresOwn()
    {
        Harness harness = Example();
        harness.Page.SelectedViewIndex = InsightsViewModel.RoutesIndex;
        List<ManuscriptStatistics> expected = [.. harness.Expected.Manuscripts.Where(item => item.Submissions.Count > 0)];
        Assert.HasCount(expected.Count, harness.Page.Routes.Rows);
        for (int index = 0; index < expected.Count; index++)
        {
            ManuscriptStatistics route = expected[index];
            var row = (InsightsRouteRow)harness.Page.Routes.Rows[index];
            Assert.AreEqual(route.Manuscript.Id, row.ManuscriptId);
            CollectionAssert.AreEqual(
                new[]
                {
                    route.Manuscript.Title,
                    PaperRoute.ViewModels.Board.BoardRules.FormatStage(route.Manuscript.CurrentStage),
                    RouteSummaryService.Describe(route.Manuscript).Text,
                    Count(route.JournalCount),
                    Count(route.RevisionRounds),
                    route.DaysToAcceptance.HasValue ? Count(route.DaysToAcceptance.Value) : string.Empty,
                    route.DaysToPublication.HasValue ? Count(route.DaysToPublication.Value) : string.Empty,
                    route.FirstSubmitted!.Value.ToString("d", CultureInfo.CurrentCulture),
                },
                row.Texts.ToArray(),
                route.Manuscript.Title);
        }

        CollectionAssert.AreEqual(InsightsTables.RouteHeaders.ToArray(), harness.Page.Routes.Columns.Select(column => column.Header).ToArray());
        Assert.IsFalse(harness.Page.HasScope, "No journal is chosen.");
    }

    // The Route Map on the example: the published routes, shortest first, on
    // one scale (RouteMapService.Library; RouteMapChart.ScaleDays), with the
    // summary, the shares and the note today's card shows (:600-689).
    [TestMethod]
    public void TheExampleMapIsTheCoresOwn()
    {
        Harness harness = Example();
        harness.Page.SelectedViewIndex = InsightsViewModel.MapIndex;
        RouteMapLibrary expected = RouteMapService.Library(harness.Session.Manuscripts, Today, includeUnfinished: false);
        Assert.IsNotEmpty(expected.Routes, "The example has a published route.");
        CollectionAssert.AreEqual(expected.Routes.Select(entry => entry.Manuscript.Id).ToArray(), harness.Page.MapRows.Select(row => row.ManuscriptId).ToArray());
        Assert.AreEqual(
            Count(expected.Routes.Count) + (expected.Routes.Count == 1 ? " published route" : " published routes") + " lined up at day 0. Median " +
                InsightsWords.DaysText(expected.MedianDaysToPublication) + " from first submission to publication.",
            harness.Page.MapSummary);
        Assert.AreEqual(InsightsWords.IncludeUnfinished, harness.Page.MapToggleText);
        CollectionAssert.AreEqual(
            new[] { RouteSegmentKind.Journal, RouteSegmentKind.Author, RouteSegmentKind.Production, RouteSegmentKind.NotRecorded }
                .Where(kind => expected.Share(kind) > 0)
                .Select(kind => InsightsWords.KindWords(kind) + "  ·  " + expected.Share(kind).ToString("0%", CultureInfo.CurrentCulture)).ToArray(),
            harness.Page.MapLegend.Select(item => item.Text).ToArray());
        StringAssert.StartsWith(harness.Page.MapFootnote, "Percentages are shares of all ");
        StringAssert.EndsWith(harness.Page.MapFootnote, InsightsWords.OpenHint);

        int longest = expected.Routes.Max(entry => entry.Map.TotalDays);
        Assert.IsGreaterThanOrEqualTo(longest, harness.Page.MapScaleDays, "Every route fits the scale.");
        Assert.AreEqual(0, harness.Page.MapScaleDays % InsightsViewModel.StepFor(longest), "The scale is whole steps.");
        InsightsMapRow first = harness.Page.MapRows[0];
        Assert.AreEqual(ReminderService.SafeManuscriptTitle(expected.Routes[0].Manuscript) + ". " + RouteMapService.Brief(expected.Routes[0].Map) + ". " +
            PaperRoute.ViewModels.RouteMap.RouteMapModel.SummaryOf(expected.Routes[0].Map), first.AccessibleName);
        Assert.AreEqual(InsightsWords.ChartName(expected.Routes.Count), harness.Page.MapChartName);
        Assert.AreSame(first, harness.Page.SelectedMapRow, "The first route is selected, as the chart's is.");
    }

    // The rules under "How the numbers work" (USER_GUIDE.md:794-801): a
    // decision before its submission leaves that value out, a submission with
    // no decision has none, nothing is estimated, and "J. A" stays a line of
    // its own beside "Journal A".
    [TestMethod]
    public void MissingAndInconsistentDatesAreLeftOut()
    {
        Harness harness = new Harness(Gaps()).Show();
        LibraryStatistics expected = harness.Expected;

        // First decisions: 40, 90, 21 (the slip and the open one left out).
        Assert.AreEqual(3, expected.MedianDaysToFirstDecision.SampleSize);
        CollectionAssert.AreEqual(
            new[]
            {
                "5 manuscripts  ·  1 published",
                "5 submissions  ·  1 accepted",
                "40 days median to a first decision (of 3)",
                "120 days median from first submission to acceptance (of 1)",
            },
            harness.Tiles);
    }

    // The same records' tables: the slip's journal has no median, the
    // variant spelling a line of its own, a route with no acceptance no value.
    [TestMethod]
    public void TheTablesLeaveOutWhatIsNotRecorded()
    {
        Harness harness = new Harness(Gaps()).Show();
        CollectionAssert.AreEqual(new[] { "Journal A", "Journal B", "J. A" }, harness.Column(harness.Page.Journals, 0));
        CollectionAssert.AreEqual(new[] { "2", "2", "1" }, harness.Column(harness.Page.Journals, 1));
        CollectionAssert.AreEqual(new[] { Half, string.Empty, "90" }, harness.Column(harness.Page.Journals, 6), "Median days to first decision.");
        CollectionAssert.AreEqual(new[] { Half, string.Empty, "90" }, harness.Column(harness.Page.Journals, 7), "Median days in review.");
        StringAssert.Contains(harness.Page.Journals.Rows[1].AccessibleName, "Median days to first decision not recorded");

        harness.Page.SelectedViewIndex = InsightsViewModel.RoutesIndex;
        CollectionAssert.AreEqual(new[] { "Accepted paper", "Variant paper", "Slipped paper", "Waiting paper" }, harness.Column(harness.Page.Routes, 0), "The idea was never submitted.");
        CollectionAssert.AreEqual(new[] { "120", string.Empty, string.Empty, string.Empty }, harness.Column(harness.Page.Routes, 5), "Days to acceptance.");
        CollectionAssert.AreEqual(new[] { "200", string.Empty, string.Empty, string.Empty }, harness.Column(harness.Page.Routes, 6), "Days to publication.");
        CollectionAssert.AreEqual(new[] { "1", "2", "1", "1" }, harness.Column(harness.Page.Routes, 3), "Journals.");
        CollectionAssert.AreEqual(new[] { "1", "1", "0", "0" }, harness.Column(harness.Page.Routes, 4), "Revision rounds.");
    }

    // The grid's automatic sort (:472-474): a heading sorts up, again down;
    // an empty cell before every value going up and after them going down,
    // as the grid's own comparer places it; ties keep the order shown;
    // another fill drops the sort.
    [TestMethod]
    public void AHeadingSortsAsTheGridDid()
    {
        Harness harness = new Harness(Gaps()).Show();
        InsightsTable journals = harness.Page.Journals;
        harness.Sort(journals, "Journal");
        CollectionAssert.AreEqual(new[] { "J. A", "Journal A", "Journal B" }, harness.Column(journals, 0));
        Assert.AreEqual(LibrarySort.Ascending, journals.SortColumn!.Sort);
        Assert.AreEqual("Sorted ascending", journals.SortColumn.SortStatus);

        harness.Sort(journals, "Journal");
        CollectionAssert.AreEqual(new[] { "Journal B", "Journal A", "J. A" }, harness.Column(journals, 0));

        harness.Sort(journals, "FirstDecision");
        CollectionAssert.AreEqual(new[] { string.Empty, Half, "90" }, harness.Column(journals, 6), "Up: the empty cell first.");
        harness.Sort(journals, "FirstDecision");
        CollectionAssert.AreEqual(new[] { "90", Half, string.Empty }, harness.Column(journals, 6), "Down: the empty cell last.");
        Assert.AreEqual(1, journals.Columns.Count(column => column.Sort != LibrarySort.None), "One column sorts the table.");

        // Ties keep the order shown: Journal B and Journal A both have 2.
        harness.Sort(journals, "Journal");
        harness.Sort(journals, "Journal");
        CollectionAssert.AreEqual(new[] { "Journal B", "Journal A", "J. A" }, harness.Column(journals, 0));
        harness.Sort(journals, "Submissions");
        CollectionAssert.AreEqual(new[] { "J. A", "Journal B", "Journal A" }, harness.Column(journals, 0));

        InsightsRow selected = journals.Rows[2];
        journals.SelectedRow = selected;
        harness.Sort(journals, "Submissions");
        Assert.AreSame(selected, journals.SelectedRow, "The selected row stays selected.");

        harness.Page.SelectedViewIndex = InsightsViewModel.RoutesIndex;
        InsightsTable routes = harness.Page.Routes;
        harness.Sort(routes, "First");
        CollectionAssert.AreEqual(new[] { "Accepted paper", "Variant paper", "Slipped paper", "Waiting paper" }, harness.Column(routes, 0), "Oldest first submission first.");
        harness.Sort(routes, "Stage");
        CollectionAssert.AreEqual(new[] { "Draft", "Published", "Under Review", "Under Review" }, harness.Column(routes, 1));

        harness.Page.SelectedViewIndex = InsightsViewModel.JournalsIndex;
        Assert.IsNull(journals.SortColumn, "Showing the table again makes it anew, unsorted.");
        CollectionAssert.AreEqual(new[] { "Journal A", "Journal B", "J. A" }, harness.Column(journals, 0));
    }

    // A library with no manuscripts shows today's empty figures and lines.
    [TestMethod]
    public void AnEmptyLibraryShowsTodaysEmptyState()
    {
        Harness harness = new Harness([]).Show();
        CollectionAssert.AreEqual(
            new[]
            {
                "0 manuscripts  ·  0 published",
                "0 submissions  ·  0 accepted",
                "— median to a first decision (not recorded yet)",
                "— median from first submission to acceptance (not recorded yet)",
            },
            harness.Tiles);
        Assert.IsEmpty(harness.Page.Journals.Rows);
        Assert.AreEqual(InsightsWords.JournalsEmpty, harness.Page.Journals.EmptyMessage);
        CollectionAssert.AreEqual(new[] { "Your Journals (0)", "Your Routes (0)", "Route Map", "Your Citations" }, harness.Page.Views.Select(view => view.TabText).ToArray());

        harness.Page.SelectedViewIndex = InsightsViewModel.RoutesIndex;
        Assert.AreEqual(InsightsWords.RoutesEmpty, harness.Page.Routes.EmptyMessage);

        harness.Page.SelectedViewIndex = InsightsViewModel.MapIndex;
        Assert.AreEqual(InsightsWords.NoPublishedRoutes, harness.Page.MapSummary);
        Assert.IsFalse(harness.Page.HasMapRoutes);
        Assert.IsEmpty(harness.Page.MapLegend);
        Assert.AreEqual("Percentages are shares of all 0 days drawn. " + InsightsWords.OpenHint, harness.Page.MapFootnote);
    }

    // Enter on a journal shows its manuscripts on Your Routes, with the line
    // that says so; Show all lists every route again (:491-495, 205-209,
    // 529-534); the Route Map keeps to the journal too (:570).
    [TestMethod]
    public void AChosenJournalScopesRoutesAndTheMap()
    {
        Harness harness = new Harness(Gaps()).Show();
        InsightsRow journalA = harness.Page.Journals.Rows.Single(row => row.Texts[0] == "Journal A");
        harness.Page.Journals.SelectedRow = journalA;
        harness.Page.ChooseSelectedJournalCommand.Execute(null);

        Assert.IsTrue(harness.Page.IsRoutesView);
        Assert.IsTrue(harness.Page.HasScope);
        Assert.AreEqual("Showing manuscripts sent to Journal A  ·  ", harness.Page.ScopeText);
        Assert.AreEqual("Show all", harness.Page.ShowAllText);
        CollectionAssert.AreEqual(new[] { "Accepted paper", "Variant paper" }, harness.Column(harness.Page.Routes, 0));

        harness.Page.SelectedViewIndex = InsightsViewModel.MapIndex;
        Assert.IsTrue(harness.Page.HasScope, "The map keeps to the journal.");
        harness.Page.ToggleMapCommand.Execute(null);
        CollectionAssert.AreEquivalent(new[] { "Accepted paper", "Variant paper" }, harness.Page.MapRows.Select(row => row.Title).ToArray());

        harness.Page.ShowAllCommand.Execute(null);
        Assert.IsFalse(harness.Page.HasScope);
        Assert.HasCount(RouteMapService.Library(harness.Session.Manuscripts, Today, includeUnfinished: true).Routes.Count, harness.Page.MapRows, "Every route is drawn.");

        harness.Page.SelectedViewIndex = InsightsViewModel.JournalsIndex;
        harness.Page.ChooseJournalCommand.Execute(harness.Page.Journals.Rows[0]);
        Assert.IsTrue(harness.Page.HasScope);
        harness.Page.SelectedViewIndex = InsightsViewModel.JournalsIndex;
        Assert.IsFalse(harness.Page.HasScope, "Your Journals never shows the line.");

        harness.Page.Hidden();
        harness.Show();
        Assert.IsTrue(harness.Page.IsJournalsView, "A visit begins on Your Journals.");
        Assert.IsNull(harness.Page.ChosenJournal, "A visit begins with no journal chosen.");
        Assert.IsTrue(harness.Page.IsMapAll, "The map's switch is kept from visit to visit.");
    }

    // The switch draws manuscripts not yet published too: to today with a +,
    // or to their last decision, and the summary and note say so (:603-607, 683-685).
    [TestMethod]
    public void TheMapSwitchIncludesWorkNotYetPublished()
    {
        Harness harness = new Harness(Gaps()).Show();
        harness.Page.SelectedViewIndex = InsightsViewModel.MapIndex;
        CollectionAssert.AreEqual(new[] { "Accepted paper" }, harness.Page.MapRows.Select(row => row.Title).ToArray());
        Assert.AreEqual("1 published route lined up at day 0. Median 200 days from first submission to publication.", harness.Page.MapSummary);
        Assert.AreEqual("200", harness.Page.MapRows[0].TotalText);

        harness.Page.ToggleMapCommand.Execute(null);
        Assert.AreEqual(InsightsWords.PublishedOnly, harness.Page.MapToggleText);
        RouteMapLibrary expected = RouteMapService.Library(harness.Session.Manuscripts, Today, includeUnfinished: true);
        CollectionAssert.AreEqual(expected.Routes.Select(entry => entry.Manuscript.Title).ToArray(), harness.Page.MapRows.Select(row => row.Title).ToArray(), "Shortest first.");
        Assert.AreEqual(
            Count(expected.Routes.Count) + " routes lined up at day 0; " + Count(expected.Routes.Count - 1) +
                " not yet published, drawn to today or to the last decision. Published: median 200 days from first submission to publication.",
            harness.Page.MapSummary);
        StringAssert.EndsWith(harness.Page.MapFootnote, InsightsWords.OpenHint + InsightsWords.OngoingHint);
        Assert.IsTrue(harness.Page.MapRows.Any(row => row.TotalText.EndsWith('+')), "A route under way ends in +.");
    }

    // A route opens its manuscript (OpenInsightRoute, :716-719); a route of
    // the Route Map opens on its Route section, which the Route window became.
    [TestMethod]
    public void RoutesOpenTheirManuscript()
    {
        Harness harness = new Harness(Gaps()).Show();
        harness.Page.SelectedViewIndex = InsightsViewModel.RoutesIndex;
        var row = (InsightsRouteRow)harness.Page.Routes.Rows[1];
        harness.Page.Routes.SelectedRow = row;
        harness.Page.OpenSelectedManuscriptCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.AreEqual(PageRequest.ManuscriptAt(row.ManuscriptId), harness.Pages.Navigator.Current);

        harness.Pages.Navigator.GoAsync(PageRequest.ForPage(PageKey.Insights)).GetAwaiter().GetResult();
        harness.Page.SelectedViewIndex = InsightsViewModel.MapIndex;
        InsightsMapRow route = harness.Page.MapRows[0];
        harness.Page.OpenRouteCommand.ExecuteAsync(route).GetAwaiter().GetResult();
        Assert.AreEqual(PageRequest.ManuscriptAt(route.ManuscriptId, ManuscriptSectionKeys.Route), harness.Pages.Navigator.Current);
    }

    // Ctrl+C (#433, build 18, INSIGHTSCOPY): a table's selected row as
    // today's grid copied it by itself, its cells in column order with a tab
    // between them, no headings, a value left out empty and a tab inside a
    // cell a space. The shape was read from DataGridView.GetClipboardContent
    // on grids of these columns never shown. Nothing is copied with no row
    // selected or while library work runs; a clipboard another program holds
    // is said, a copy that went well is not.
    [TestMethod]
    public async Task CopyPutsTheSelectedRowOnTheClipboardAsTodaysGridDid()
    {
        Manuscript[] papers = Gaps();
        papers[2].Title = "Slipped\tpaper";
        Harness harness = new Harness(papers).Show();
        List<string> copied = [];
        bool taken = true;
        harness.Page.CopyText = text =>
        {
            copied.Add(text);
            return Task.FromResult(taken);
        };
        InsightsTable journals = harness.Page.Journals;
        InsightsTable routes = harness.Page.Routes;
        var copy = harness.Page.CopyRowCommand;
        var notices = (NoticeLog)harness.Pages.Navigator.Services.Interactions;
        string Day(int daysAgo) => Today.AddDays(-daysAgo).ToString("d", CultureInfo.CurrentCulture);

        await copy.ExecuteAsync(journals);
        journals.SelectedRow = journals.Rows[1];
        await copy.ExecuteAsync(journals);
        Assert.IsFalse(copy.CanExecute(routes), "Your Routes has no row yet.");
        harness.Page.SelectedViewIndex = InsightsViewModel.RoutesIndex;
        await copy.ExecuteAsync(routes);
        routes.SelectedRow = routes.Rows[2];
        await copy.ExecuteAsync(routes);
        CollectionAssert.AreEqual(
            new[]
            {
                string.Join('\t', "Journal A", "2", "1", "2", "0", "0", Half, Half, Day(60)),
                string.Join('\t', "Journal B", "2", "0", "0", "0", "1", string.Empty, string.Empty, Day(12)),
                string.Join('\t', "Accepted paper", "Published", RouteSummaryService.Describe(papers[0]).Text, "1", "1", "120", "200", Day(300)),
                string.Join('\t', "Slipped paper", "Draft", RouteSummaryService.Describe(papers[2]).Text, "1", "0", string.Empty, string.Empty, Day(30)),
            },
            copied);
        Assert.IsEmpty(notices.Notices, "A copy that went well says nothing, as today.");

        harness.Session.IsWorking = true;
        Assert.IsFalse(copy.CanExecute(routes), "Library work runs.");
        harness.Session.IsWorking = false;
        taken = false;
        await copy.ExecuteAsync(routes);
        CollectionAssert.AreEqual(new[] { "The clipboard is busy; try again." }, notices.Notices);
        routes.SelectedRow = null;
        Assert.IsFalse(copy.CanExecute(routes), "No row is selected.");
    }

    // While library work runs nothing is read and the page says it waits;
    // once the work ends the figures are worked out (#132's line, :216).
    [TestMethod]
    public void WhileLibraryWorkRunsThePageWaits()
    {
        var harness = new Harness(Gaps());
        harness.Session.SetWorking(true);
        harness.Show();
        Assert.IsTrue(harness.Page.IsCalculating);
        Assert.AreEqual(InsightsWords.Calculating, harness.Page.CalculatingText);
        Assert.IsFalse(harness.Page.HasFigures, "Nothing of a last visit shows.");
        Assert.IsEmpty(harness.Page.Tiles);

        harness.Session.SetWorking(false);
        Assert.IsFalse(harness.Page.IsCalculating);
        Assert.IsTrue(harness.Page.HasFigures);
        Assert.HasCount(4, harness.Page.Tiles);
    }

    // The figures are worked out from the records as they are: a change to
    // the library shows at once, and a page left listens no more.
    [TestMethod]
    public void TheFiguresFollowTheRecords()
    {
        var harness = new Harness(Gaps());
        int others = harness.Session.ChangedHandlers;
        harness.Show();
        Assert.AreEqual(others + 1, harness.Session.ChangedHandlers, "The page listens while it shows.");
        harness.Session.Library.Add(Paper("Another paper").With(Sent("Journal C", 40, (EditorialDecision.Accepted, 10))));
        harness.Session.RaiseChanged();
        Assert.AreEqual("6 manuscripts  ·  1 published", harness.Tiles[0]);
        CollectionAssert.Contains(harness.Column(harness.Page.Journals, 0), "Journal C");

        harness.Page.Hidden();
        Assert.AreEqual(others, harness.Session.ChangedHandlers, "A page left does not listen.");
        harness.Show();
        Assert.AreEqual(others + 1, harness.Session.ChangedHandlers, "One subscription per visit.");
    }

    private static string Count(int value) => value.ToString(CultureInfo.CurrentCulture);

    private static string Days(double value) =>
        value.ToString(value == Math.Floor(value) ? "0" : "0.0", CultureInfo.CurrentCulture) + (value == 1 ? " day" : " days");

    private static string Cell(Median median) => median.HasValue ? median.Value!.Value.ToString(CultureInfo.CurrentCulture) : string.Empty;
}
