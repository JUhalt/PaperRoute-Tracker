using System.Globalization;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Keys;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.Board.Papers;

namespace PaperRoute.Desktop.Tests.Library;

// The Library page's Manuscripts table without a window (#430): each test
// names the Windows Forms code it pins, in ManuscriptPipeline\Form1.Shell.vb
// unless it says otherwise. The page is made over the tests' navigator
// (TestPages: a library held in memory, fake pages, the hand-fired shared
// wait and queued posts), with a filter wait of its own fired by hand.
[TestClass]
public sealed class LibraryViewModelTests : StorageCheckedTests
{
    // Five records: two on the Pipeline with days in their stage, one on the
    // File Drawer, one Published, and one on the Pipeline whose stage date is
    // after today, so it has no days.
    private static Manuscript[] Five()
    {
        Manuscript alpha = Paper("Alpha study", PaperStage.Draft, ManuscriptLocation.Pipeline, "Journal of Memory", 12);
        alpha.Tags = ["teaching", "replication"];
        alpha.WorkType = WorkType.JournalArticle;
        Manuscript beta = Paper("beta review", PaperStage.UnderReview, ManuscriptLocation.Pipeline, "Cognition", 3);
        Manuscript gamma = Paper("Gamma notes", PaperStage.Idea, ManuscriptLocation.FileDrawer, string.Empty, 40);
        Manuscript delta = Paper("Delta paper", PaperStage.Published, ManuscriptLocation.Published, "Science", 100);
        Manuscript epsilon = Paper("Epsilon future", PaperStage.Draft, ManuscriptLocation.Pipeline, "Journal", -5);
        return [alpha, beta, gamma, delta, epsilon];
    }

    private sealed class Harness
    {
        public Harness(params Manuscript[] manuscripts)
        {
            Pages = new TestPages(manuscripts);
            Page = new LibraryViewModel(Pages.Navigator.Services, Wait);
            Page.VisitStarted += (_, _) => Visits++;
        }

        public TestPages Pages { get; }

        public MemorySession Session => Pages.Session;

        public ManualDebouncer Wait { get; } = new();

        public LibraryViewModel Page { get; }

        public int Visits { get; private set; }

        public List<string> Titles => [.. Page.Rows.Select(row => row.Title)];

        public void Show() => Page.Shown(new PageRequest(PageKey.Library));

        public void Filter(string text)
        {
            Page.FilterText = text;
            Assert.IsTrue(Wait.Fire(), "A change of the filter starts its wait.");
        }

        public LibraryColumnViewModel Column(LibraryColumn column) => Page.Columns.Single(heading => heading.Column == column);

        public void Sort(LibraryColumn column) => Page.SortCommand.Execute(Column(column));

        public LibraryRowViewModel Row(string title) => Page.Rows.Single(row => row.Title == title);
    }

    // The page's own texts (BuildLibraryPage, :1505-1523; ShowLibraryManuscripts, :1705, 1710-1717), word for word.
    [TestMethod]
    public void ThePageKeepsTodaysWords()
    {
        var harness = new Harness(Five());
        LibraryViewModel page = harness.Page;

        Assert.AreEqual("Library", page.Title, "The title is the catalog row's label.");
        Assert.AreEqual("Every manuscript on every shelf, and the reusable authors and affiliations they share.", page.Description);
        Assert.AreEqual("Filter by title, journal, stage, route, type, or tag", page.FilterPlaceholder);
        Assert.AreEqual("Filter the Library", page.FilterName);
        Assert.AreEqual("All manuscripts. Press Enter to open the selected manuscript.", page.TableName);
        CollectionAssert.AreEqual(
            new[] { "Title", "Stage", "Shelf", "Target journal", "Route", "Type", "Tags", "Days in stage" },
            page.Columns.Select(column => column.Header).ToArray());
        Assert.IsTrue(page.Columns.Single(column => column.Column == LibraryColumn.Days).IsNumber, "Days in stage is drawn at the right (:1718).");
        Assert.AreEqual(1, page.Columns.Count(column => column.IsNumber), "Only Days in stage is a number.");
        CollectionAssert.AreEqual(new[] { "Manuscripts", "Authors & Affiliations" }, page.Views.Select(view => view.TabName).ToArray());
        Assert.AreEqual(TimeSpan.FromMilliseconds(200), LibraryViewModel.FilterDelay, "libraryFilterDebounceTimer waits 200 ms (:67).");
    }

    // LibraryRowValues (:1830-1852) and FillLibraryGrid (:1770-1827): every
    // manuscript, in the library's order, each row's texts as today's.
    [TestMethod]
    public void AVisitListsEveryManuscriptInTheLibrarysOrderWithTodaysTexts()
    {
        Manuscript[] five = Five();
        var harness = new Harness(five);
        harness.Show();

        CollectionAssert.AreEqual(five.Select(manuscript => manuscript.Title).ToArray(), harness.Titles, "The library's own order.");
        LibraryRowViewModel alpha = harness.Row("Alpha study");
        Assert.AreEqual("Draft", alpha.Stage);
        Assert.AreEqual("Pipeline", alpha.Shelf);
        Assert.AreEqual("Journal of Memory", alpha.Journal);
        Assert.AreEqual(RouteSummaryService.Describe(five[0]).Text, alpha.Route, "The route is the core's one line.");
        Assert.AreEqual(WorkTypeService.DisplayName(WorkType.JournalArticle), alpha.Type);
        Assert.AreEqual("teaching, replication", alpha.Tags, "Tags joined by a comma and a space.");
        Assert.AreEqual(12, alpha.Days);
        Assert.AreEqual(five[0].Id, alpha.Id);

        Assert.AreEqual("Under Review", harness.Row("beta review").Stage);
        Assert.AreEqual(3, harness.Row("beta review").Days);
        Assert.AreEqual(string.Empty, harness.Row("beta review").Type, "An unspecified type is blank.");
        Assert.AreEqual("File Drawer", harness.Row("Gamma notes").Shelf);
        Assert.IsNull(harness.Row("Gamma notes").Days, "Days are counted on the Pipeline only.");
        Assert.AreEqual(string.Empty, harness.Row("Gamma notes").DaysText);
        Assert.AreEqual("Published", harness.Row("Delta paper").Shelf);
        Assert.IsNull(harness.Row("Delta paper").Days, "A Published manuscript has no days in its stage.");
        Assert.IsNull(harness.Row("Epsilon future").Days, "A stage entered after today has no days.");
        Assert.AreEqual("Manuscripts (5)", harness.Page.ManuscriptsTab.TabText);
        Assert.IsFalse(harness.Page.HasEmptyMessage);
        Assert.IsNull(harness.Page.SelectedRow, "No row is selected as a visit begins.");
        Assert.IsNull(harness.Page.SortColumn, "No column is sorted as a visit begins.");
        Assert.AreEqual(1, harness.Visits);
    }

    // FormatShelf (:1892-1903) and the days rule (:1835-1839) at their edges.
    [TestMethod]
    public void ShelfNamesAndDaysFollowTodaysRules()
    {
        Manuscript nowhere = Paper("nowhere", PaperStage.Draft, (ManuscriptLocation)7);
        Manuscript today = Paper("entered today", PaperStage.Draft, ManuscriptLocation.Pipeline, stageDaysAgo: 0);
        Manuscript never = Paper("never entered");
        never.StageEnteredDate = DateTime.MinValue;
        Manuscript untitled = Paper(string.Empty);
        var harness = new Harness(nowhere, today, never, untitled);
        harness.Show();

        Assert.AreEqual("Pipeline", harness.Row("nowhere").Shelf, "Any other location is called the Pipeline, as FormatShelf's Case Else.");
        Assert.AreEqual(0, harness.Row("entered today").Days);
        Assert.IsNull(harness.Row("never entered").Days, "A stage date of DateTime.MinValue gives no days.");
        Assert.AreEqual(ReminderService.SafeManuscriptTitle(untitled), harness.Row(string.Empty).AccessibleName, "A row with no title is named by the core's word for it.");
        Assert.AreEqual("entered today", harness.Row("entered today").AccessibleName);
        StringAssert.Contains(harness.Row("entered today").HelpText, "Stage: Draft.", "The row's other values follow their headings.");
        StringAssert.Contains(harness.Row("entered today").HelpText, "Days in stage: 0.");
    }

    // The filter (:1514-1518, 1755-1767, 1783-1796): each change waits 200 ms
    // after the last; then a row is listed when a text it shows holds the
    // trimmed filter, ignoring case. Days in stage is not searched.
    [TestMethod]
    public void TheFilterWaitsThenListsRowsWhoseTextsHoldIt()
    {
        var harness = new Harness(Five());
        harness.Show();
        int fills = harness.Page.FillCount;

        harness.Page.FilterText = "  COGNITION ";
        Assert.IsTrue(harness.Wait.IsPending, "A change starts the wait.");
        Assert.AreEqual(LibraryViewModel.FilterDelay, harness.Wait.Delay);
        Assert.AreEqual(fills, harness.Page.FillCount, "Nothing is filled before the wait ends.");
        Assert.HasCount(5, harness.Page.Rows);
        harness.Wait.Fire();
        CollectionAssert.AreEqual(new[] { "beta review" }, harness.Titles, "The target journal, trimmed, ignoring case.");

        harness.Filter("pipeline");
        CollectionAssert.AreEqual(new[] { "Alpha study", "beta review", "Epsilon future" }, harness.Titles, "The shelf's name is searched.");

        harness.Filter("under rev");
        CollectionAssert.AreEqual(new[] { "beta review" }, harness.Titles, "The stage's name is searched.");

        harness.Filter("replication");
        CollectionAssert.AreEqual(new[] { "Alpha study" }, harness.Titles, "The tags are searched.");

        harness.Filter("journal article");
        CollectionAssert.AreEqual(new[] { "Alpha study" }, harness.Titles, "The type's name is searched.");

        harness.Filter(string.Empty);
        LibraryRowViewModel alpha = harness.Row("Alpha study");
        Assert.AreEqual(12, alpha.Days);
        Assert.IsFalse(alpha.Texts.Any(text => text.Contains("12", StringComparison.Ordinal)), "No text of Alpha's row holds 12.");
        harness.Filter("12");
        CollectionAssert.DoesNotContain(harness.Titles, "Alpha study", "Alpha's 12 days in its stage are not searched.");

        harness.Filter("   ");
        Assert.HasCount(5, harness.Page.Rows, "A filter of spaces lists every row.");
        Assert.AreEqual("Manuscripts (5)", harness.Page.ManuscriptsTab.TabText, "The tab counts every manuscript, whatever the filter.");
    }

    // EmptyHint over the grid (:1746-1750): the two empty lines.
    [TestMethod]
    public void AnEmptyTableSaysWhy()
    {
        var harness = new Harness(Five());
        harness.Show();
        harness.Filter("  zzqx no paper  ");
        Assert.IsEmpty(harness.Page.Rows);
        Assert.AreEqual("No manuscripts match \"zzqx no paper\".", harness.Page.EmptyMessage, "The filter is named trimmed.");
        Assert.IsTrue(harness.Page.HasEmptyMessage);

        var empty = new Harness();
        empty.Show();
        Assert.IsEmpty(empty.Page.Rows);
        Assert.AreEqual("No manuscripts yet. Add one from the Board, or bring in existing work from Import & Export.", empty.Page.EmptyMessage);
        Assert.AreEqual("Manuscripts (0)", empty.Page.ManuscriptsTab.TabText);
        empty.Filter("anything");
        Assert.AreEqual(LibraryViewModel.NoManuscriptsText, empty.Page.EmptyMessage, "An empty library says so whatever the filter (:1748).");
    }

    // The grid's automatic sort (:1720-1722) on every column: up first, then
    // down, then up; texts in the current culture, days as numbers with the
    // blank cells first going up; one column sorted at a time.
    [TestMethod]
    public void EveryColumnSortsUpThenDown()
    {
        var harness = new Harness(Five());
        harness.Show();
        foreach (LibraryColumn column in LibraryColumns.All)
        {
            harness.Sort(column);
            Assert.AreEqual(LibrarySort.Ascending, harness.Column(column).Sort, $"{column}: the first sort is ascending.");
            Assert.AreSame(harness.Column(column), harness.Page.SortColumn);
            Assert.AreEqual(1, harness.Page.Columns.Count(heading => heading.Sort != LibrarySort.None), "One column is sorted at a time.");
            AssertOrdered(harness.Page.Rows, column, descending: false);
            Assert.AreEqual("Sorted ascending", harness.Column(column).SortStatus);

            harness.Sort(column);
            Assert.AreEqual(LibrarySort.Descending, harness.Column(column).Sort, $"{column}: the second sort is descending.");
            AssertOrdered(harness.Page.Rows, column, descending: true);
            Assert.AreEqual("Sorted descending", harness.Column(column).SortStatus);

            harness.Sort(column);
            Assert.AreEqual(LibrarySort.Ascending, harness.Column(column).Sort, $"{column}: a third sort is ascending again.");
        }
    }

    // Rows a sort finds equal keep the order they were shown in, as the grid's
    // comparison breaks ties by row: Stage after Title Z-A keeps Z-A among
    // the drafts; Days puts the blank cells first going up, in the order
    // shown, and last going down.
    [TestMethod]
    public void TiesKeepTheOrderShown()
    {
        var harness = new Harness(Five());
        harness.Show();
        harness.Sort(LibraryColumn.Title);
        harness.Sort(LibraryColumn.Title);
        CollectionAssert.AreEqual(new[] { "Gamma notes", "Epsilon future", "Delta paper", "beta review", "Alpha study" }, harness.Titles, "Title Z-A, in the current culture.");
        harness.Sort(LibraryColumn.Stage);
        CollectionAssert.AreEqual(new[] { "Epsilon future", "Alpha study", "Gamma notes", "Delta paper", "beta review" }, harness.Titles, "Stage by its name; the two drafts as Title Z-A left them.");

        harness = new Harness(Five());
        harness.Show();
        harness.Sort(LibraryColumn.Days);
        CollectionAssert.AreEqual(new[] { "Gamma notes", "Delta paper", "Epsilon future", "beta review", "Alpha study" }, harness.Titles, "Blank days first going up.");
        harness.Sort(LibraryColumn.Days);
        CollectionAssert.AreEqual(new[] { "Alpha study", "beta review", "Gamma notes", "Delta paper", "Epsilon future" }, harness.Titles, "Blank days last going down, in the order shown.");
    }

    // FillLibraryGrid keeps the sort, the filter and the selected manuscript's
    // row (:1776-1821), and RefreshOpenPage fills an open page after a
    // change (:1917-1929): here a manuscript added while the page shows.
    [TestMethod]
    public void AChangeOfTheLibraryKeepsTheFilterTheSortAndTheSelection()
    {
        var harness = new Harness(Five());
        harness.Show();
        harness.Filter("a");
        harness.Sort(LibraryColumn.Title);
        harness.Page.SelectedRow = harness.Row("Delta paper");
        int fills = harness.Page.FillCount;

        harness.Session.Library.Add(Paper("Aardvark draft"));
        harness.Session.Library.Single(manuscript => manuscript.Title == "Delta paper").TargetJournal = "Nature";
        harness.Session.RaiseChanged();

        Assert.AreEqual(fills + 1, harness.Page.FillCount, "The change fills the table once.");
        Assert.AreEqual("a", harness.Page.FilterText);
        Assert.AreEqual(LibrarySort.Ascending, harness.Column(LibraryColumn.Title).Sort);
        Assert.AreEqual("Aardvark draft", harness.Titles[0], "The new manuscript takes its place in the sort.");
        AssertOrdered(harness.Page.Rows, LibraryColumn.Title, descending: false);
        Assert.IsNotNull(harness.Page.SelectedRow);
        Assert.AreEqual("Delta paper", harness.Page.SelectedRow.Title, "The selected manuscript's row stays selected.");
        Assert.AreEqual("Nature", harness.Page.SelectedRow.Journal, "A row shows its record as it is now.");
        Assert.AreEqual("Manuscripts (6)", harness.Page.ManuscriptsTab.TabText);

        // A sort keeps the selected row too.
        harness.Sort(LibraryColumn.Journal);
        Assert.AreEqual("Delta paper", harness.Page.SelectedRow?.Title);

        // A selected manuscript the filter no longer lists leaves no selection.
        harness.Filter("beta");
        Assert.IsNull(harness.Page.SelectedRow);
    }

    // OpenLibraryRow (:1906-1914): a row opens its manuscript's page, through
    // the navigator; Enter opens the selected row, and does nothing with none.
    [TestMethod]
    public async Task ARowOpensItsManuscriptsPage()
    {
        Manuscript[] five = Five();
        var harness = new Harness(five);
        harness.Show();

        Assert.IsFalse(harness.Page.OpenSelectedCommand.CanExecute(null), "Enter opens nothing while no row is selected.");
        await harness.Page.OpenCommand.ExecuteAsync(harness.Row("Gamma notes"));
        Assert.AreEqual(new PageRequest(PageKey.Manuscript, five[2].Id), harness.Pages.Navigator.Current, "The manuscript page, at Gamma's id.");

        harness.Page.SelectedRow = harness.Row("Delta paper");
        Assert.IsTrue(harness.Page.OpenSelectedCommand.CanExecute(null));
        await harness.Page.OpenSelectedCommand.ExecuteAsync(null);
        Assert.AreEqual(new PageRequest(PageKey.Manuscript, five[3].Id), harness.Pages.Navigator.Current, "Enter opens the selected row's manuscript.");
        CollectionAssert.AreEqual(
            new[] { five[2].Id, five[3].Id },
            harness.Pages.MadeFor(PageKey.Manuscript).SelectMany(page => page.ShownWith).Select(request => request.ManuscriptId).ToArray(),
            "The manuscript page was shown each manuscript asked for.");

        await harness.Page.OpenCommand.ExecuteAsync(null);
        Assert.AreEqual(five[3].Id, harness.Pages.Navigator.Current?.ManuscriptId, "No row opens nothing.");
    }

    // BeginLibraryVisit (:1404-1471): each visit, the page is new again; the
    // leave stops the wait (LeaveCurrentPage, :841) and the listening.
    [TestMethod]
    public void EachVisitBeginsAsANewPage()
    {
        var harness = new Harness(Five());
        int others = harness.Session.ChangedHandlers;
        harness.Show();
        Assert.AreEqual(others + 1, harness.Session.ChangedHandlers, "A shown page listens to the library.");
        harness.Filter("a");
        harness.Sort(LibraryColumn.Days);
        harness.Page.SelectedRow = harness.Page.Rows[0];
        harness.Page.FilterText = "al";
        Assert.IsTrue(harness.Wait.IsPending);

        harness.Page.Hidden();
        Assert.IsFalse(harness.Wait.IsPending, "Leaving stops the filter's wait.");
        Assert.AreEqual(others, harness.Session.ChangedHandlers, "A hidden page does not listen to the library.");
        int fills = harness.Page.FillCount;
        harness.Session.RaiseChanged();
        Assert.AreEqual(fills, harness.Page.FillCount, "A hidden page fills nothing.");

        harness.Page.SelectedViewIndex = LibraryViewModel.AuthorsView;
        harness.Show();
        Assert.AreEqual(string.Empty, harness.Page.FilterText, "The filter is empty.");
        Assert.IsFalse(harness.Wait.IsPending, "Emptying the filter starts no wait.");
        Assert.IsNull(harness.Page.SortColumn, "No column is sorted.");
        Assert.IsNull(harness.Page.SelectedRow, "No row is selected.");
        Assert.AreEqual(LibraryViewModel.ManuscriptsView, harness.Page.SelectedViewIndex, "The Manuscripts view.");
        Assert.IsTrue(harness.Page.IsManuscriptsView);
        CollectionAssert.AreEqual(Five().Select(manuscript => manuscript.Title).ToArray(), harness.Titles, "The library's order.");
        Assert.AreEqual(2, harness.Visits, "The view is told each visit began, to scroll to the top.");
        Assert.AreEqual(others + 1, harness.Session.ChangedHandlers, "The page listens once while shown.");
        Assert.IsTrue(((IPage)harness.Page).CanLeaveAsync().Result, "The page never refuses a leave.");
    }

    // The Manuscripts view shown again after Authors & Affiliations is a new
    // grid (ClearLibraryContent and ShowLibraryManuscripts, :1588-1622,
    // 1701-1752): not sorted, no row selected, the filter kept.
    [TestMethod]
    public void TheManuscriptsViewShownAgainIsANewTable()
    {
        var harness = new Harness(Five());
        harness.Show();
        harness.Filter("journal");
        harness.Sort(LibraryColumn.Title);
        harness.Page.SelectedRow = harness.Page.Rows[0];

        harness.Page.SelectedViewIndex = LibraryViewModel.AuthorsView;
        Assert.IsTrue(harness.Page.IsAuthorsView);
        Assert.IsFalse(harness.Page.IsManuscriptsView);
        Assert.IsTrue(harness.Page.AreViewsEnabled, "The view tabs wait only while Authors & Affiliations holds edits.");

        harness.Page.SelectedViewIndex = LibraryViewModel.ManuscriptsView;
        Assert.IsNull(harness.Page.SortColumn);
        Assert.IsNull(harness.Page.SelectedRow);
        Assert.AreEqual("journal", harness.Page.FilterText, "The filter box is the page's, kept.");
        CollectionAssert.AreEqual(new[] { "Alpha study", "Epsilon future" }, harness.Titles, "Filled with the filter, in the library's order.");
    }

    // Ctrl+C (#435, build 20, SMALLGAPS): the selected row as today's grid
    // copied it by itself (DataGridView with one full row selected and no row
    // headers): its eight cells in column order, a tab between them, no
    // headings, blank cells empty, a tab inside a cell a space. The shape was
    // read from DataGridView.GetClipboardContent on a grid never shown.
    // Nothing is copied with no row selected or while library work runs; a
    // clipboard another program holds is said, a copy that went well is not.
    [TestMethod]
    public async Task CopyPutsTheSelectedRowOnTheClipboardAsTodaysGridDid()
    {
        Manuscript[] five = Five();
        five[2].Title = "Gamma\tnotes";
        var harness = new Harness(five);
        List<string> copied = [];
        bool taken = true;
        harness.Page.CopyText = text =>
        {
            copied.Add(text);
            return Task.FromResult(taken);
        };
        harness.Show();
        var notices = (NoticeLog)harness.Pages.Navigator.Services.Interactions;

        Assert.IsFalse(harness.Page.CopySelectedCommand.CanExecute(null), "No row is selected.");
        harness.Page.SelectedRow = harness.Row("Alpha study");
        await harness.Page.CopySelectedCommand.ExecuteAsync(null);
        harness.Page.SelectedRow = harness.Row("Gamma\tnotes");
        await harness.Page.CopySelectedCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(
            new[]
            {
                string.Join('\t', "Alpha study", "Draft", "Pipeline", "Journal of Memory", RouteSummaryService.Describe(five[0]).Text, WorkTypeService.DisplayName(WorkType.JournalArticle), "teaching, replication", "12"),
                string.Join('\t', "Gamma notes", "Idea", "File Drawer", string.Empty, RouteSummaryService.Describe(five[2]).Text, string.Empty, string.Empty, string.Empty),
            },
            copied);
        Assert.IsEmpty(notices.Notices, "A copy that went well says nothing, as today.");

        harness.Session.IsWorking = true;
        Assert.IsFalse(harness.Page.CopySelectedCommand.CanExecute(null), "Library work runs.");
        harness.Session.IsWorking = false;
        taken = false;
        await harness.Page.CopySelectedCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { "The clipboard is busy; try again." }, notices.Notices);
    }

    // Nothing reads the library while library work runs (shell design 2.6
    // rule 4; :1755-1767): a visit then shows no rows and no empty line, a
    // filter's wait ends without a fill, and the LibraryChanged that follows
    // the work fills the table.
    [TestMethod]
    public void LibraryWorkHoldsEveryFillUntilItEnds()
    {
        var harness = new Harness(Five());
        harness.Session.IsWorking = true;
        Assert.IsTrue(harness.Pages.Navigator.Services.Busy.IsLibraryBusy, "The busy flag reads the session.");
        harness.Show();
        Assert.IsEmpty(harness.Page.Rows, "A visit during library work shows no rows.");
        Assert.IsFalse(harness.Page.HasEmptyMessage, "Nor calls the library empty.");
        Assert.IsTrue(harness.Page.IsFillWaiting);
        Assert.AreEqual(0, harness.Page.FillCount);

        harness.Session.IsWorking = false;
        harness.Session.RaiseChanged();
        Assert.HasCount(5, harness.Page.Rows, "The change after the work fills the table.");
        Assert.IsFalse(harness.Page.IsFillWaiting);

        harness.Session.IsWorking = true;
        harness.Filter("alpha");
        Assert.HasCount(5, harness.Page.Rows, "The filter's wait ends without a fill while the work runs.");
        Assert.IsTrue(harness.Page.IsFillWaiting);
        harness.Session.IsWorking = false;
        harness.Session.RaiseChanged();
        CollectionAssert.AreEqual(new[] { "Alpha study" }, harness.Titles, "Then the table is filled with the filter.");
    }

    // The page's own wait (#430's comment): a TimeProvider timer, its tick
    // posted to the interface thread; a later restart or a stop overtakes it.
    [TestMethod]
    public void ThePagesOwnWaitRunsTheLastActionOnceOnTheInterfaceThread()
    {
        var clock = new ManualClock();
        var posts = new QueuedUiDispatcher();
        using var wait = new PostedDebouncer(clock, posts);
        var ran = new List<string>();

        wait.Restart(TimeSpan.FromMilliseconds(200), () => ran.Add("first"));
        clock.Advance(TimeSpan.FromMilliseconds(150));
        wait.Restart(TimeSpan.FromMilliseconds(200), () => ran.Add("second"));
        clock.Advance(TimeSpan.FromMilliseconds(150));
        Assert.AreEqual(0, posts.Count, "A restarted wait has not ended.");
        clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(1, posts.Count, "The wait's end is posted to the interface thread.");
        Assert.IsEmpty(ran, "Nothing runs on the timer's thread.");
        posts.RunAll();
        CollectionAssert.AreEqual(new[] { "second" }, ran, "Only the last action runs, once.");

        wait.Restart(TimeSpan.FromMilliseconds(200), () => ran.Add("stopped"));
        clock.Advance(TimeSpan.FromMilliseconds(200));
        wait.Stop();
        posts.RunAll();
        CollectionAssert.AreEqual(new[] { "second" }, ran, "A tick a stop overtook runs nothing.");

        wait.Restart(TimeSpan.FromMilliseconds(200), () => ran.Add("overtaken"));
        clock.Advance(TimeSpan.FromMilliseconds(200));
        wait.Restart(TimeSpan.FromMilliseconds(200), () => ran.Add("third"));
        posts.RunAll();
        Assert.HasCount(1, ran, "A tick a restart overtook runs nothing.");
        clock.Advance(TimeSpan.FromMilliseconds(200));
        posts.RunAll();
        CollectionAssert.AreEqual(new[] { "second", "third" }, ran);
    }

    // The rows in the column's order as the grid's comparison gives it.
    internal static void AssertOrdered(IReadOnlyList<LibraryRowViewModel> rows, LibraryColumn column, bool descending)
    {
        for (int index = 1; index < rows.Count; index++)
        {
            int order = Compare(rows[index - 1], rows[index], column);
            Assert.IsTrue(
                descending ? order >= 0 : order <= 0,
                $"{column} {(descending ? "descending" : "ascending")}: \"{rows[index - 1].Text(column)}\" then \"{rows[index].Text(column)}\" at row {index}.");
        }
    }

    // Comparer.Default over the cells' values: texts in the current culture,
    // numbers as numbers, an empty cell before any value.
    private static int Compare(LibraryRowViewModel x, LibraryRowViewModel y, LibraryColumn column) =>
        column == LibraryColumn.Days
            ? Nullable.Compare(x.Days, y.Days)
            : string.Compare(x.Text(column), y.Text(column), CultureInfo.CurrentCulture, CompareOptions.None);
}
