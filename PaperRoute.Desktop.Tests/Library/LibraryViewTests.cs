using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Library;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Library;

// The Library page's Manuscripts table in the app's own window (#430), shown
// headless: the page opened from the shell's navigator on the example and on
// the 500 library (LargeLibraryFixture), each written to the test's own
// folder and read through the trial's session before any window is made;
// and on a library held in memory with no manuscripts. The filter waits on
// the page's own timer, as in the app, so the tests that type wait for it.
[TestClass]
public sealed class LibraryViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialLibraryView-" + Guid.NewGuid().ToString("N"));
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

    // The page on the example: its title, line, filter, view tabs, eight
    // headings and seven rows, each named for a screen reader; the fitted
    // columns as wide as their texts, Title at least 220, and the row no
    // wider than the table; in Light and in Dark.
    [TestMethod]
    public void TheExampleOpensOnItsTableWithEveryPart()
    {
        foreach ((ThemeVariant variant, string picture) in new[] { (ThemeVariant.Light, "library-example-light"), (ThemeVariant.Dark, "library-example-dark") })
        {
            using DiskLibrarySession session = OpenExample();
            Headless.Run(() =>
            {
                using BoardWindow window = BoardWindow.Show(session, variant);
                LibraryView view = ShowLibrary(window);
                var page = (LibraryViewModel)view.DataContext!;

                Assert.AreEqual("Library", Find<TextBlock>(view, "PageTitle").Text);
                Assert.AreEqual(1, AutomationProperties.GetHeadingLevel(Find<TextBlock>(view, "PageTitle")), "The title is a level-1 heading.");
                Assert.AreEqual(LibraryViewModel.DescriptionText, Find<TextBlock>(view, "PageDescription").Text);
                TextBox filter = Find<TextBox>(view, "LibraryFilter");
                Assert.AreEqual("Filter the Library", AutomationProperties.GetName(filter));
                Assert.AreEqual(LibraryViewModel.FilterPlaceholderText, filter.PlaceholderText);
                Assert.IsGreaterThanOrEqualTo(LibraryView.FilterLeastWidth, filter.Bounds.Width, "The filter box is at least 260 wide.");
                List<TextBlock> placeholder = [.. filter.GetVisualDescendants().OfType<TextBlock>().Where(block => block.Text == LibraryViewModel.FilterPlaceholderText && block.IsEffectivelyVisible)];
                Assert.HasCount(1, placeholder, "The empty filter shows its placeholder.");
                Assert.IsFalse(placeholder[0].TextLayout.TextLines.Any(line => line.HasCollapsed), "The placeholder is shown whole, as the box is sized to it (:1512).");
                Assert.IsLessThanOrEqualTo(placeholder[0].Bounds.Width + 0.5, placeholder[0].TextLayout.WidthIncludingTrailingWhitespace, "The placeholder fits in the box.");

                List<TabStripItem> tabs = [.. Find<TabStrip>(view, "ViewTabs").GetVisualDescendants().OfType<TabStripItem>()];
                CollectionAssert.AreEqual(new[] { "Manuscripts (7)", "Authors & Affiliations" }, tabs.Select(AutomationProperties.GetName).ToArray());
                Assert.IsTrue(tabs[0].IsSelected, "The Manuscripts view shows.");

                List<Button> headings = Headings(view);
                CollectionAssert.AreEqual(
                    new[] { "Title", "Stage", "Shelf", "Target journal", "Route", "Type", "Tags", "Days in stage" },
                    headings.Select(AutomationProperties.GetName).ToArray());
                CollectionAssert.AreEqual(
                    LibraryColumns.All.Select(column => "Column." + column).ToArray(),
                    headings.Select(AutomationProperties.GetAutomationId).ToArray());

                ListBox table = Find<ListBox>(view, "ManuscriptTable");
                Assert.AreEqual("All manuscripts. Press Enter to open the selected manuscript.", AutomationProperties.GetName(table));
                Assert.AreEqual(7, table.ItemCount);
                Assert.IsNull(table.SelectedItem, "No row is selected as a visit begins.");
                List<ListBoxItem> rows = Rows(table);
                Assert.HasCount(7, rows, "Every row of the example is on screen.");
                CollectionAssert.AreEqual(
                    session.Manuscripts.Select(manuscript => manuscript.Title).ToArray(),
                    rows.Select(AutomationProperties.GetName).ToArray(),
                    "Each row is named by its title, in the library's order.");
                Assert.IsFalse(string.IsNullOrEmpty(AutomationProperties.GetHelpText(rows[0])), "A row's other values are its help text.");
                Assert.IsFalse(Find<TextBlock>(view, "EmptyMessage").IsVisible);

                LibraryColumnWidths widths = view.ColumnWidths;
                Assert.IsGreaterThanOrEqualTo(LibraryColumns.TitleMinimumWidth, widths[0], "Title is at least 220 wide.");
                double total = Enumerable.Range(0, widths.Count).Sum(index => widths[index]);
                Assert.IsLessThanOrEqualTo(widths.Available, total, "The columns fill the table's width and no more.");
                Assert.IsGreaterThan(widths.Available - widths.Count, total, "The shared columns take what the fitted ones leave.");
                foreach (int fitted in new[] { 1, 2, 5, 7 })
                {
                    Assert.IsGreaterThan(0, widths[fitted], $"Column {fitted} is fitted.");
                }

                // Each fitted column shows its widest text whole.
                foreach (TextBlock cell in rows.SelectMany(row => row.GetVisualDescendants().OfType<TextBlock>()).Where(cell => cell.Classes.Contains("library-cell")))
                {
                    int index = ((Panel)cell.Parent!).Children.IndexOf(cell);
                    if (index is 1 or 2 or 5 or 7 && !string.IsNullOrEmpty(cell.Text))
                    {
                        Assert.IsFalse(cell.TextLayout.TextLines.Any(line => line.HasCollapsed), $"\"{cell.Text}\" is shown whole in its fitted column.");
                    }
                }

                Easing.WaitUntilSteady(window.Window);
                Pictures.Save(window.Window, picture, TestContext);
                return true;
            });
        }
    }

    // A library with no manuscripts: the empty line, and no row, in Light and Dark.
    [TestMethod]
    public void AnEmptyLibrarySaysSo()
    {
        foreach ((ThemeVariant variant, string picture) in new[] { (ThemeVariant.Light, "library-empty-light"), (ThemeVariant.Dark, "library-empty-dark") })
        {
            using var session = new MemorySession([], LargeLibraryFixture.Today);
            Headless.Run(() =>
            {
                using BoardWindow window = BoardWindow.Show(session, variant);
                LibraryView view = ShowLibrary(window);
                TextBlock empty = Find<TextBlock>(view, "EmptyMessage");
                Assert.IsTrue(empty.IsEffectivelyVisible, "The empty line shows.");
                Assert.AreEqual(LibraryViewModel.NoManuscriptsText, empty.Text);
                Assert.AreEqual(Avalonia.Media.TextAlignment.Center, empty.TextAlignment, "Centred across the table, as EmptyHint draws it (Controls\\EmptyHint.vb:31-34).");
                Assert.AreEqual(0,Find<ListBox>(view, "ManuscriptTable").ItemCount);
                Assert.AreEqual("Manuscripts (0)", AutomationProperties.GetName(Find<TabStrip>(view, "ViewTabs").GetVisualDescendants().OfType<TabStripItem>().First()));
                Easing.WaitUntilSteady(window.Window);
                Pictures.Save(window.Window, picture, TestContext);
                return true;
            });
        }
    }

    // The keyboard (ShowLibraryManuscripts, :1724-1735; StandardTab): Tab
    // goes from the filter to the view tabs, the headings (once) and the
    // table; the arrows move along the headings, and Space sorts; Tab into the
    // table selects its first row; Down moves the selection; Enter opens the
    // selected manuscript.
    [TestMethod]
    public void TheKeyboardSortsMovesAndOpens()
    {
        using DiskLibrarySession session = OpenExample();
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            LibraryView view = ShowLibrary(window);
            var page = (LibraryViewModel)view.DataContext!;
            ListBox table = Find<ListBox>(view, "ManuscriptTable");
            TextBox filter = Find<TextBox>(view, "LibraryFilter");

            filter.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Tab);
            Assert.IsInstanceOfType<TabStripItem>(window.Focused(), "Tab from the filter goes to the view tabs.");
            window.Press(Key.Tab);
            List<Button> headings = Headings(view);
            Assert.AreSame(headings[0], window.Focused(), "Then to the first heading.");
            window.Press(Key.Right);
            Assert.AreSame(headings[1], window.Focused(), "Right moves to the next heading.");
            window.Press(Key.Left);
            window.Press(Key.Right);
            window.Press(Key.Space);
            Assert.AreEqual(LibraryColumn.Stage, page.SortColumn?.Column, "Space on a heading sorts by its column.");
            Assert.AreEqual("Sorted ascending", AutomationProperties.GetItemStatus(headings[1]));
            LibraryViewModelTests.AssertOrdered(page.Rows, LibraryColumn.Stage, descending: false);

            window.Press(Key.Tab);
            Assert.IsInstanceOfType<ListBoxItem>(window.Focused(), "Tab leaves the headings for the table.");
            Assert.AreSame(page.Rows[0], page.SelectedRow, "Tab into the table selects the row it lands on.");
            window.Press(Key.Down);
            Assert.AreSame(page.Rows[1], page.SelectedRow, "Down selects the next row.");
            Guid chosen = page.Rows[1].Id;

            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(new PageRequest(PageKey.Manuscript, chosen), window.Shell.Navigator.Current, "Enter opens the selected manuscript.");
            Assert.IsInstanceOfType<ManuscriptEditorViewModel>(window.Shell.CurrentPage);
            return true;
        });
    }

    // Back from a manuscript opened with Enter, by history or by the rail: its
    // row is selected and shown and has the keyboard with its focus ring, so
    // the arrows go on from it (#602: the keyboard was on another row, and none
    // was selected). A later visit that no opening came before selects the
    // first row for a keyboard in the table.
    [TestMethod]
    [DataRow(0, true)]
    [DataRow(2, true)]
    [DataRow(2, false)]
    [DataRow(40, true)]
    public void ComingBackFromAManuscriptIsOnItsRow(int place, bool byHistory)
    {
        using var session = new MemorySession([.. Enumerable.Range(1, 60).Select(number => Papers.Paper($"Paper {number:00}"))], Papers.Today);
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            LibraryView view = ShowLibrary(window);
            var page = (LibraryViewModel)view.DataContext!;
            ListBox table = Find<ListBox>(view, "ManuscriptTable");
            table.ScrollIntoView(place);
            page.SelectedRow = page.Rows[place];
            Dispatcher.UIThread.RunJobs();
            ((ListBoxItem)table.ContainerFromIndex(place)!).Focus(NavigationMethod.Tab);
            Guid opened = page.Rows[place].Id;
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(new PageRequest(PageKey.Manuscript, opened), window.Shell.Navigator.Current, "Enter opened the manuscript.");

            Task<bool> back = byHistory ? window.Shell.Navigator.GoBackAsync() : window.Shell.Navigator.GoAsync(new PageRequest(PageKey.Library));
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(back.IsCompletedSuccessfully && back.Result, "The Library shows again.");
            AssertKeyboardOn(window, page, table, place);
            Assert.IsTrue(((ListBoxItem)window.Focused()!).Classes.Contains(":focus-visible"), "With its focus ring, as before the opening.");
            window.Press(Key.Down);
            Assert.AreSame(page.Rows[place + 1], page.SelectedRow, "Down goes on from the manuscript that was opened.");

            Assert.IsTrue(Done(window.Shell.Navigator.GoAsync(new PageRequest(PageKey.Board))));
            Assert.IsTrue(Done(window.Shell.Navigator.GoAsync(new PageRequest(PageKey.Library))));
            AssertKeyboardOn(window, page, table, 0);
            return true;
        });
    }

    private static bool Done(Task<bool> step)
    {
        Dispatcher.UIThread.RunJobs();
        return step.IsCompletedSuccessfully && step.Result;
    }

    private static void AssertKeyboardOn(BoardWindow window, LibraryViewModel page, ListBox table, int place)
    {
        Assert.AreSame(page.Rows[place], page.SelectedRow, $"Row {place} is selected.");
        var focused = window.Focused() as ListBoxItem;
        Assert.IsNotNull(focused, "The keyboard is on a row.");
        Assert.AreSame(page.SelectedRow, focused.DataContext, "The keyboard is on the selected row.");
        double top = focused.TranslatePoint(default, table)?.Y ?? double.NaN;
        Assert.IsTrue(top >= -0.5 && top + focused.Bounds.Height <= table.Bounds.Height + 0.5, $"The row is in sight ({top:0} of {table.Bounds.Height:0}).");
    }

    // Enter on a row that has the keyboard and is not selected, as a screen
    // reader can leave it, opens that row's manuscript (#602: it only selected
    // the row).
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EnterOpensTheRowThatHasTheKeyboard(bool anotherIsSelected)
    {
        using var session = new MemorySession([Papers.Paper("Alpha"), Papers.Paper("Beta"), Papers.Paper("Gamma")], Papers.Today);
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            LibraryView view = ShowLibrary(window);
            var page = (LibraryViewModel)view.DataContext!;
            ListBox table = Find<ListBox>(view, "ManuscriptTable");
            page.SelectedRow = anotherIsSelected ? page.Rows[0] : null;
            Dispatcher.UIThread.RunJobs();
            ((ListBoxItem)table.ContainerFromIndex(2)!).Focus();
            Assert.AreSame(anotherIsSelected ? page.Rows[0] : null, page.SelectedRow, "The focus alone selects nothing.");
            Guid expected = page.Rows[2].Id;
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(new PageRequest(PageKey.Manuscript, expected), window.Shell.Navigator.Current, "Enter opened the row that has the keyboard.");
            return true;
        });
    }

    // A double-click on a row opens its manuscript (:1724-1727).
    [TestMethod]
    public void ADoubleClickOpensTheRowsManuscript()
    {
        using DiskLibrarySession session = OpenExample();
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            LibraryView view = ShowLibrary(window);
            var page = (LibraryViewModel)view.DataContext!;
            ListBoxItem row = Rows(Find<ListBox>(view, "ManuscriptTable"))[3];
            Guid id = ((LibraryRowViewModel)row.DataContext!).Id;

            window.Click(row);
            Assert.AreEqual(PageKey.Library, window.Shell.Navigator.Current?.Page, "One click selects, and opens nothing.");
            Assert.AreEqual(id, page.SelectedRow?.Id);
            window.Click(row);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(new PageRequest(PageKey.Manuscript, id), window.Shell.Navigator.Current, "The double-click opened the row's manuscript.");
            return true;
        });
    }

    // A change of the library while the keyboard is in the table fills it
    // again (RefreshOpenPage, :1917-1929) and leaves the keyboard on the
    // selected manuscript's row, as the grid kept its focus and made that
    // row's cell current again (FillLibraryGrid, :1815-1817): Down then moves
    // on from it.
    [TestMethod]
    public void ARefillKeepsTheKeyboardOnTheSelectedRow()
    {
        using var session = new MemorySession([Papers.Paper("Alpha"), Papers.Paper("Beta"), Papers.Paper("Gamma")], Papers.Today);
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            LibraryView view = ShowLibrary(window);
            var page = (LibraryViewModel)view.DataContext!;
            ListBox table = Find<ListBox>(view, "ManuscriptTable");
            page.SelectedRow = page.Rows[1];
            Dispatcher.UIThread.RunJobs();
            ((ListBoxItem)table.ContainerFromIndex(1)!).Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();

            session.Library.Insert(0, Papers.Paper("Aardvark"));
            session.RaiseChanged();
            Dispatcher.UIThread.RunJobs();

            Assert.AreEqual(4, table.ItemCount, "The change filled the table.");
            Assert.AreEqual("Beta", page.SelectedRow?.Title, "The selected manuscript's row stays selected.");
            Assert.IsInstanceOfType<ListBoxItem>(window.Focused(), "The keyboard stays in the table.");
            Assert.AreSame(page.SelectedRow, ((ListBoxItem)window.Focused()!).DataContext, "On the selected row.");
            Assert.IsTrue(((ListBoxItem)window.Focused()!).Classes.Contains(":focus-visible"), "With its focus ring, as the keyboard brought it there.");
            window.Press(Key.Down);
            Assert.AreEqual("Gamma", page.SelectedRow?.Title, "Down moves on from the selected row.");
            return true;
        });
    }

    // Typing in the real filter box waits the page's own 200 ms, then lists
    // the rows that hold the text; a filter nothing holds says so.
    [TestMethod]
    public void TypingInTheFilterNarrowsTheTable()
    {
        using DiskLibrarySession session = OpenExample();
        string word = session.Manuscripts[2].Title;
        int holding = session.Manuscripts.Count(manuscript => manuscript.Title.Contains(word, StringComparison.CurrentCultureIgnoreCase));
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            LibraryView view = ShowLibrary(window);
            var page = (LibraryViewModel)view.DataContext!;
            ListBox table = Find<ListBox>(view, "ManuscriptTable");
            Find<TextBox>(view, "LibraryFilter").Focus(NavigationMethod.Tab);
            Keyboard.Type(window.Window, word);
            Assert.AreEqual(word, page.FilterText, "The typed text reached the page.");
            Assert.IsTrue(BoardWindow.WaitFor(() => table.ItemCount < 7, TimeSpan.FromSeconds(10)), "The filter's wait ended and the table narrowed.");
            Assert.IsGreaterThanOrEqualTo(holding, table.ItemCount, "Every row whose title holds the word is listed.");
            Assert.IsTrue(page.Rows.All(row => row.Texts.Any(text => text.Contains(word, StringComparison.CurrentCultureIgnoreCase))));

            Find<TextBox>(view, "LibraryFilter").Text = "zzqx";
            Assert.IsTrue(BoardWindow.WaitFor(() => table.ItemCount == 0, TimeSpan.FromSeconds(10)), "A filter nothing holds empties the table.");
            TextBlock empty = Find<TextBlock>(view, "EmptyMessage");
            Assert.IsTrue(empty.IsEffectivelyVisible);
            Assert.AreEqual("No manuscripts match \"zzqx\".", empty.Text);
            Easing.WaitUntilSteady(window.Window);
            Pictures.Save(window.Window, "library-no-match-light", TestContext);
            return true;
        });
    }

    // The 500 library: every heading clicked sorts its column up, then down;
    // the filter narrows; a row far down is named, selected and opened; and
    // the next visit begins at the top, unsorted and unfiltered.
    [TestMethod]
    public void TheFiveHundredLibrarySortsFiltersAndOpens()
    {
        LargeLibraryFixture.Create(_root, 500);
        using var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            Path.Combine(_root, "settings"),
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.HasCount(500, session.Manuscripts);

        Headless.Run(
            () =>
            {
                using BoardWindow window = BoardWindow.Show(session);
                LibraryView view = ShowLibrary(window);
                var page = (LibraryViewModel)view.DataContext!;
                ListBox table = Find<ListBox>(view, "ManuscriptTable");
                Assert.AreEqual(500, table.ItemCount);
                Assert.IsLessThan(100, Rows(table).Count, "Only the rows on screen are made.");
                Assert.AreEqual("Manuscripts (500)", AutomationProperties.GetName(Find<TabStrip>(view, "ViewTabs").GetVisualDescendants().OfType<TabStripItem>().First()));

                List<Button> headings = Headings(view);
                for (int index = 0; index < headings.Count; index++)
                {
                    LibraryColumn column = LibraryColumns.All[index];
                    window.Click(headings[index]);
                    Assert.AreEqual(LibrarySort.Ascending, page.Columns[index].Sort, $"{column}: a click sorts up.");
                    LibraryViewModelTests.AssertOrdered(page.Rows, column, descending: false);
                    window.Click(headings[index]);
                    Assert.AreEqual(LibrarySort.Descending, page.Columns[index].Sort, $"{column}: a second click sorts down.");
                    LibraryViewModelTests.AssertOrdered(page.Rows, column, descending: true);
                    Assert.AreEqual("Sorted descending", AutomationProperties.GetItemStatus(headings[index]));
                }

                page.FilterText = " synthetic 01";
                Assert.IsTrue(BoardWindow.WaitFor(() => table.ItemCount < 500, TimeSpan.FromSeconds(10)), "The filter narrowed the 500.");
                Assert.AreEqual(10, table.ItemCount, "Synthetic 010 to 019, trimmed, ignoring case.");
                Assert.IsTrue(page.Rows.All(row => row.Title.Contains("Synthetic 01", StringComparison.Ordinal)));
                LibraryViewModelTests.AssertOrdered(page.Rows, LibraryColumn.Days, descending: true);

                page.FilterText = string.Empty;
                Assert.IsTrue(BoardWindow.WaitFor(() => table.ItemCount == 500, TimeSpan.FromSeconds(10)));
                LibraryRowViewModel far = page.Rows[420];
                table.SelectedItem = far;
                table.ScrollIntoView(far);
                Dispatcher.UIThread.RunJobs();
                ListBoxItem farRow = (ListBoxItem)table.ContainerFromItem(far)!;
                Assert.AreEqual(far.AccessibleName, AutomationProperties.GetName(farRow), "A row made as the table scrolls is named by its title.");
                Assert.IsGreaterThan(0, ScrollOf(table), "The table scrolled down.");

                window.Shell.Navigator.GoAsync(new PageRequest(PageKey.Board));
                Dispatcher.UIThread.RunJobs();
                LibraryView again = ShowLibrary(window);
                Assert.AreSame(page, again.DataContext, "The Library page is kept.");
                Assert.AreEqual(0, ScrollOf(Find<ListBox>(again, "ManuscriptTable")), "The next visit begins at the table's top.");
                Assert.IsNull(page.SortColumn);
                Assert.IsNull(page.SelectedRow);
                Assert.AreEqual(string.Empty, page.FilterText);
                CollectionAssert.AreEqual(session.Manuscripts.Take(20).Select(manuscript => manuscript.Id).ToArray(), page.Rows.Take(20).Select(row => row.Id).ToArray(), "In the library's order.");

                page.SelectedRow = page.Rows[499];
                Find<ListBox>(again, "ManuscriptTable").ScrollIntoView(page.Rows[499]);
                Dispatcher.UIThread.RunJobs();
                ((ListBoxItem)Find<ListBox>(again, "ManuscriptTable").ContainerFromIndex(499)!).Focus(NavigationMethod.Directional);
                window.Press(Key.Enter);
                Dispatcher.UIThread.RunJobs();
                Assert.AreEqual(new PageRequest(PageKey.Manuscript, session.Manuscripts[499].Id), window.Shell.Navigator.Current, "Enter on the last row opens it.");
                return true;
            },
            TimeSpan.FromMinutes(3));
    }

    // The example, written to this test's folder and read through the
    // trial's session on the test thread, before any window is made.
    private DiskLibrarySession OpenExample()
    {
        string root = Path.Combine(_root, "example-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        LargeLibraryFixture.WriteExample(root);
        var session = new DiskLibrarySession(
            Path.Combine(root, "data"),
            Path.Combine(root, "library"),
            root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.HasCount(7, session.Manuscripts);
        return session;
    }

    // Ctrl+C with the keyboard on a row copies that row, by the table's own
    // key alone (#435, build 20, SMALLGAPS): in the filter box it copies the
    // text selected there, and on a heading it copies nothing. The clipboard
    // is the headless window's, never this computer's.
    [TestMethod]
    public void CopyOnARowCopiesItAndLeavesTheFilterBoxItsOwn()
    {
        using DiskLibrarySession session = OpenExample();
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            LibraryView view = ShowLibrary(window);
            var page = (LibraryViewModel)view.DataContext!;
            SetClipboard(window, "before");

            page.SelectedRow = page.Rows[2];
            Headings(view)[0].Focus(NavigationMethod.Tab);
            Keyboard.Chord(window.Window, "Ctrl+C");
            Assert.AreEqual("before", Clipboard(window), "On a heading the key copies nothing.");

            ListBox table = Find<ListBox>(view, "ManuscriptTable");
            Rows(table)[2].Focus(NavigationMethod.Tab);
            Keyboard.Chord(window.Window, "Ctrl+C");
            Assert.AreEqual(page.Rows[2].CopyText, Clipboard(window));
            window.Press(Key.Down);
            Keyboard.Chord(window.Window, "Ctrl+C");
            Assert.AreEqual(page.Rows[3].CopyText, Clipboard(window), "The row the arrows moved to.");
            Assert.AreEqual(LibraryColumns.All.Count - 1, Clipboard(window)!.Count(character => character == '\t'), "A tab between the columns.");

            TextBox filter = Find<TextBox>(view, "LibraryFilter");
            filter.Focus(NavigationMethod.Pointer);
            Keyboard.Type(window.Window, "memory");
            filter.SelectAll();
            Keyboard.Chord(window.Window, "Ctrl+C");
            Assert.AreEqual("memory", Clipboard(window), "The filter box copies its own text.");
            filter.ClearSelection();
            Keyboard.Chord(window.Window, "Ctrl+C");
            Assert.AreEqual("memory", Clipboard(window), "With nothing selected in it the box copies nothing, and the table does not step in.");
            return true;
        });
    }

    private static string? Clipboard(BoardWindow window)
    {
        Task<string?> text = window.Window.Clipboard!.TryGetTextAsync();
        Assert.IsTrue(BoardWindow.WaitFor(() => text.IsCompleted, TimeSpan.FromSeconds(10)), "The clipboard did not answer.");
        return text.Result;
    }

    private static void SetClipboard(BoardWindow window, string text)
    {
        Task set = window.Window.Clipboard!.SetTextAsync(text);
        Assert.IsTrue(BoardWindow.WaitFor(() => set.IsCompleted, TimeSpan.FromSeconds(10)), "The clipboard did not take the text.");
    }

    // The Library page, opened as the rail opens it.
    private static LibraryView ShowLibrary(BoardWindow window)
    {
        Task<bool> go = window.Shell.Navigator.GoAsync(new PageRequest(PageKey.Library));
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(go.IsCompletedSuccessfully && go.Result, "The navigator showed the Library page.");
        return window.Window.GetVisualDescendants().OfType<LibraryView>().Single(view => view.IsEffectivelyVisible);
    }

    private static T Find<T>(LibraryView view, string name)
        where T : Control =>
        view.FindControl<T>(name) ?? throw new AssertFailedException($"The Library page has no {typeof(T).Name} named {name}.");

    private static List<Button> Headings(LibraryView view) =>
        [.. Find<ItemsControl>(view, "Headings").GetVisualDescendants().OfType<Button>()];

    // The rows the table has made and shows, top to bottom.
    private static List<ListBoxItem> Rows(ListBox table) =>
        [.. table.GetVisualDescendants().OfType<ListBoxItem>().Where(row => row.IsEffectivelyVisible).OrderBy(row => table.IndexFromContainer(row))];

    private static double ScrollOf(ListBox table) =>
        table.GetVisualDescendants().OfType<ScrollViewer>().First().Offset.Y;
}
