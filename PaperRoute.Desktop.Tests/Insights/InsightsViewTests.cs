using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Insights;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Insights;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Insights;

// The Insights page in the app's own window (#433), shown headless on the
// example, written to the test's own folder and read through the trial's
// session before any window is made: every part found and named for a
// screen reader, in Light and in Dark; Enter on a journal; a heading's sort;
// the Route Map drawn by the app's own controls, a route opened from it.
[TestClass]
public sealed class InsightsViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialInsightsView-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    // The page on the example: the title (a level-1 heading), its line, the
    // four figures, four views, Your Citations (CITATIONS, #433 build 18) last,
    // the Pipeline Report... button at the header's right (REPORT, #433 build
    // 18), Your Journals' headings and rows each named as the page names
    // them, and the note under it; in Light and in Dark.
    [TestMethod]
    public void TheExampleOpensWithEveryPartNamed()
    {
        foreach ((ThemeVariant variant, string picture) in new[] { (ThemeVariant.Light, "insights-example-light"), (ThemeVariant.Dark, "insights-example-dark") })
        {
            using DiskLibrarySession session = OpenExample();
            Headless.Run(() =>
            {
                using BoardWindow window = BoardWindow.Show(session, variant);
                InsightsView view = ShowInsights(window);
                var page = (InsightsViewModel)view.DataContext!;

                Assert.AreEqual("Insights", Find<TextBlock>(view, "PageTitle").Text);
                Assert.AreEqual(1, AutomationProperties.GetHeadingLevel(Find<TextBlock>(view, "PageTitle")));
                Assert.AreEqual(InsightsWords.Description, Find<TextBlock>(view, "PageDescription").Text);
                Assert.AreEqual("At a glance", AutomationProperties.GetName(Find<ItemsControl>(view, "Glance")));
                CollectionAssert.AreEqual(
                    page.Tiles.Select(tile => tile.Text).ToArray(),
                    Find<ItemsControl>(view, "Glance").GetVisualDescendants().OfType<Border>()
                        .Where(tile => tile.Classes.Contains("insights-tile")).Select(AutomationProperties.GetName).ToArray());
                StringAssert.StartsWith(page.Tiles[0].Text, "7 manuscripts");

                CollectionAssert.AreEqual(
                    page.Views.Select(tab => tab.TabText).ToArray(),
                    Find<ShelfTabStrip>(view, "ViewTabs").GetVisualDescendants().OfType<TabStripItem>().Select(AutomationProperties.GetName).ToArray());
                Assert.HasCount(4, page.Views);
                Assert.AreEqual("Your Citations", page.Views[^1].TabText);
                Button report = Find<Button>(view, "PipelineReport");
                Assert.AreEqual("Pipeline Report...", report.Content as string);
                Assert.AreEqual("Pipeline Report...", AutomationProperties.GetName(report));
                Assert.AreEqual("Saves a read-only summary of the pipeline to share with a supervisor or coauthor.", AutomationProperties.GetHelpText(report));
                Assert.IsTrue(report.IsEffectivelyVisible && report.IsEffectivelyEnabled, "Pipeline Report... is hidden or off on the example.");
                Assert.IsFalse(page.HasReport, "A visit began with a report open.");

                ListBox table = Find<ListBox>(view, "JournalTable");
                Assert.IsTrue(table.IsEffectivelyVisible);
                Assert.AreEqual(InsightsWords.JournalsTableName, AutomationProperties.GetName(table));
                CollectionAssert.AreEqual(
                    InsightsTables.JournalHeaders.ToArray(),
                    Find<ItemsControl>(view, "JournalHeadings").GetVisualDescendants().OfType<Button>().Select(AutomationProperties.GetName).ToArray());
                List<ListBoxItem> rows = [.. table.GetVisualDescendants().OfType<ListBoxItem>()];
                Assert.HasCount(page.Journals.Rows.Count, rows);
                CollectionAssert.AreEqual(page.Journals.Rows.Select(row => row.AccessibleName).ToArray(), rows.Select(AutomationProperties.GetName).ToArray());
                Assert.IsTrue(rows.All(row => AutomationProperties.GetHelpText(row) == InsightsWords.JournalHelp));
                AssertHeadingsAreWhole(view, "JournalHeadings");
                Assert.AreEqual(InsightsWords.Footnote, Find<TextBlock>(view, "Footnote").Text);
                Assert.IsFalse(Find<StackPanel>(view, "ScopeLine").IsVisible, "No journal is chosen.");
                Assert.IsFalse(Find<TextBlock>(view, "CalculatingLine").IsVisible);

                Easing.WaitUntilSteady(window.Window);
                Pictures.Save(window.Window, picture, TestContext);
                return true;
            });
        }
    }

    // Enter on a journal shows the manuscripts sent there on Your Routes,
    // with the line that says so; Show all lists every route again; Enter on
    // a route opens its manuscript (:496-503, 547-554).
    [TestMethod]
    public void EnterOnAJournalShowsItsRoutes()
    {
        using DiskLibrarySession session = OpenExample();
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            InsightsView view = ShowInsights(window);
            var page = (InsightsViewModel)view.DataContext!;
            InsightsRow journal = page.Journals.Rows[0];

            FocusRow(Find<ListBox>(view, "JournalTable"), journal);
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(page.IsRoutesView, "Enter showed Your Routes.");
            Assert.IsTrue(Find<StackPanel>(view, "ScopeLine").IsEffectivelyVisible);
            Assert.AreEqual(InsightsWords.ScopeStart + journal.Texts[0] + "  ·  ", Find<TextBlock>(view, "ScopeText").Text);
            Assert.IsTrue(Find<ListBox>(view, "RouteTable").IsKeyboardFocusWithin, "The keyboard went on to the journal's routes.");
            AssertHeadingsAreWhole(view, "RouteHeadings");
            int scoped = page.Routes.Rows.Count;

            window.Click(Find<Button>(view, "ShowAll"));
            Dispatcher.UIThread.RunJobs();
            Assert.IsFalse(Find<StackPanel>(view, "ScopeLine").IsVisible);
            Assert.IsGreaterThanOrEqualTo(scoped, page.Routes.Rows.Count);
            Assert.IsTrue(Find<ListBox>(view, "RouteTable").IsKeyboardFocusWithin, "Show all left the keyboard on the routes.");

            var route = (InsightsRouteRow)page.Routes.Rows[0];
            FocusRow(Find<ListBox>(view, "RouteTable"), route);
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(PageRequest.ManuscriptAt(route.ManuscriptId), window.Shell.Navigator.Current);
            return true;
        });
    }

    // A heading sorts its table, and says so to a screen reader (:472-474).
    [TestMethod]
    public void AHeadingSortsItsTable()
    {
        using DiskLibrarySession session = OpenExample();
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            InsightsView view = ShowInsights(window);
            var page = (InsightsViewModel)view.DataContext!;
            Button journalHeading = Find<ItemsControl>(view, "JournalHeadings").GetVisualDescendants().OfType<Button>().First();

            window.Click(journalHeading);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual("Sorted ascending", AutomationProperties.GetItemStatus(journalHeading));
            CollectionAssert.AreEqual(
                page.Journals.Rows.Select(row => row.Texts[0]).Order(StringComparer.CurrentCulture).ToArray(),
                Find<ListBox>(view, "JournalTable").GetVisualDescendants().OfType<ListBoxItem>()
                    .Select(item => ((InsightsRow)item.DataContext!).Texts[0]).ToArray());

            window.Click(journalHeading);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual("Sorted descending", AutomationProperties.GetItemStatus(journalHeading));
            return true;
        });
    }

    // The Route Map: its summary, switch, shares and note; a list named for
    // its routes whose items a screen reader reads as each route's title,
    // brief and summary, each with a bar the app draws; a click opens the
    // route on its manuscript's Route section; in Light and in Dark.
    [TestMethod]
    public void TheRouteMapIsDrawnAndOpensARoute()
    {
        foreach ((ThemeVariant variant, string picture) in new[] { (ThemeVariant.Light, "insights-map-light"), (ThemeVariant.Dark, "insights-map-dark") })
        {
            using DiskLibrarySession session = OpenExample();
            Headless.Run(() =>
            {
                using BoardWindow window = BoardWindow.Show(session, variant);
                InsightsView view = ShowInsights(window);
                var page = (InsightsViewModel)view.DataContext!;
                window.Click(Find<ShelfTabStrip>(view, "ViewTabs").GetVisualDescendants().OfType<TabStripItem>().ElementAt(InsightsViewModel.MapIndex));
                Dispatcher.UIThread.RunJobs();
                Assert.IsTrue(page.IsMapView);
                Assert.IsTrue(Find<ScrollViewer>(view, "MapView").IsEffectivelyVisible);
                Assert.IsFalse(Find<StackPanel>(view, "ScopeLine").IsVisible);

                Assert.AreEqual(page.MapSummary, Find<TextBlock>(view, "MapSummary").Text);
                Assert.AreEqual(InsightsWords.IncludeUnfinished, AutomationProperties.GetName(Find<Button>(view, "MapToggle")));
                CollectionAssert.AreEqual(
                    page.MapLegend.Select(item => item.Text).ToArray(),
                    Find<ItemsControl>(view, "MapLegend").GetVisualDescendants().OfType<StackPanel>()
                        .Where(item => item.Classes.Contains("insights-legend-item")).Select(AutomationProperties.GetName).ToArray());
                ListBox chart = Find<ListBox>(view, "MapChart");
                Assert.AreEqual(InsightsWords.ChartName(page.MapRows.Count), AutomationProperties.GetName(chart));
                List<ListBoxItem> routes = [.. chart.GetVisualDescendants().OfType<ListBoxItem>()];
                Assert.HasCount(page.MapRows.Count, routes);
                CollectionAssert.AreEqual(page.MapRows.Select(row => row.AccessibleName).ToArray(), routes.Select(AutomationProperties.GetName).ToArray());
                Assert.HasCount(page.MapRows.Count, chart.GetVisualDescendants().OfType<InsightsRouteBar>().ToList());
                Assert.IsTrue(chart.GetVisualDescendants().OfType<InsightsRouteBar>().All(bar => bar.Bounds.Width > 100 && bar.ScaleDays == page.MapScaleDays));
                Assert.AreEqual(page.MapFootnote, Find<TextBlock>(view, "MapFootnote").Text);

                window.Click(Find<Button>(view, "MapToggle"));
                Dispatcher.UIThread.RunJobs();
                Assert.AreEqual(InsightsWords.PublishedOnly, AutomationProperties.GetName(Find<Button>(view, "MapToggle")));
                Assert.HasCount(page.MapRows.Count, chart.GetVisualDescendants().OfType<ListBoxItem>().ToList());

                Easing.WaitUntilSteady(window.Window);
                Pictures.Save(window.Window, picture, TestContext);

                InsightsMapRow last = page.MapRows[^1];
                ListBoxItem item = (ListBoxItem)chart.ContainerFromItem(last)!;
                window.Click(item);
                Dispatcher.UIThread.RunJobs();
                Assert.AreEqual(PageRequest.ManuscriptAt(last.ManuscriptId, ManuscriptSectionKeys.Route), window.Shell.Navigator.Current);
                return true;
            });
        }
    }

    // Enter on the selected route opens it too (RouteMapChart.OnKeyDown).
    [TestMethod]
    public void EnterOnTheRouteMapOpensTheSelectedRoute()
    {
        using DiskLibrarySession session = OpenExample();
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            InsightsView view = ShowInsights(window);
            var page = (InsightsViewModel)view.DataContext!;
            page.SelectedViewIndex = InsightsViewModel.MapIndex;
            Dispatcher.UIThread.RunJobs();
            InsightsMapRow first = page.MapRows[0];
            FocusRow(Find<ListBox>(view, "MapChart"), first);
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(PageRequest.ManuscriptAt(first.ManuscriptId, ManuscriptSectionKeys.Route), window.Shell.Navigator.Current);
            return true;
        });
    }

    // The example, written to this test's folder and read through the
    // trial's session on the test thread, before any window is made.
    private DiskLibrarySession OpenExample()
    {
        string root = Path.Combine(_root, "example-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        LargeLibraryFixture.WriteExample(root);
        var session = new DiskLibrarySession(Path.Combine(root, "data"), Path.Combine(root, "library"), root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.HasCount(7, session.Manuscripts);
        return session;
    }

    // The Insights page, opened as the rail opens it.
    private static InsightsView ShowInsights(BoardWindow window)
    {
        Task<bool> go = window.Shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Insights));
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(go.IsCompletedSuccessfully && go.Result, "The navigator showed the Insights page.");
        return window.Window.GetVisualDescendants().OfType<InsightsView>().Single(view => view.IsEffectivelyVisible);
    }

    // The keyboard on a row of a list, the row selected.
    private static void FocusRow(ListBox list, object row)
    {
        list.SelectedItem = row;
        list.ScrollIntoView(row);
        Dispatcher.UIThread.RunJobs();
        Control container = list.ContainerFromItem(row) ?? throw new AssertFailedException("The row has no container.");
        Assert.IsTrue(container.Focus(NavigationMethod.Tab), "The keyboard went to the row.");
        Dispatcher.UIThread.RunJobs();
    }

    // Each heading of a table shows whole in its column: no word broken, and
    // two lines at most (the grid's headings grew to their words).
    private static void AssertHeadingsAreWhole(InsightsView view, string name)
    {
        List<TextBlock> headings = [.. Find<ItemsControl>(view, name).GetVisualDescendants().OfType<TextBlock>().Where(text => text.Classes.Contains("insights-heading-text"))];
        Assert.IsNotEmpty(headings, name + " has headings.");
        foreach (TextBlock heading in headings)
        {
            string text = heading.Text ?? string.Empty;
            double column = heading.Bounds.Width;
            double line = Measured(heading, "Ag", double.PositiveInfinity).Height;
            foreach (string word in text.Split(' '))
            {
                Assert.IsTrue(Measured(heading, word, double.PositiveInfinity).Width <= column + 0.5, $"\"{word}\" of the heading \"{text}\" fits its column of {column}.");
            }

            Assert.IsTrue(Measured(heading, text, column).Height <= (2 * line) + 0.5, $"The heading \"{text}\" takes two lines at most in its column of {column}.");
        }
    }

    // A text's size in a heading's font, wrapped at a width.
    private static Size Measured(TextBlock like, string text, double width)
    {
        var probe = new TextBlock
        {
            Text = text,
            FontFamily = like.FontFamily,
            FontWeight = like.FontWeight,
            FontSize = like.FontSize,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        };
        probe.Measure(new Size(width, double.PositiveInfinity));
        return probe.DesiredSize;
    }

    private static T Find<T>(InsightsView view, string name)
        where T : Control =>
        view.FindControl<T>(name) ?? throw new AssertFailedException($"The Insights page has no {typeof(T).Name} named {name}.");
}
