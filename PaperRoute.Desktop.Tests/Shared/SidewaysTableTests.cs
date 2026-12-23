using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Insights;
using PaperRoute.Desktop.Library;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Insights;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shared;

// The tables that scroll sideways where their columns do not fit
// (SidewaysTable): the Library's manuscripts (#430) and Insights' Your
// Journals and Your Routes (#433), each in the app's own window on the 500
// library, at the window's least size, 960 by 680, and at one wide enough.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class SidewaysTableTests : StorageCheckedTests
{
    private const double Narrow = 960;
    private const double Wide = 1500;
    private const double Tall = 680;

    private static readonly string[] s_tables = ["ManuscriptTable", "JournalTable", "RouteTable"];

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-SidewaysTable-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        LargeLibraryFixture.Create(_root, 500);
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

    // Where the columns fit there is no sideways bar and nothing to scroll
    // to, the last heading and cell are whole, and no room is kept for a bar;
    // Left and Right on a row are not taken.
    [TestMethod]
    public void AWideWindowShowsEveryColumnAndNoBar()
    {
        Each(Wide, table =>
        {
            Assert.IsFalse(SidewaysBar(table).IsVisible, table.Name + ": a bar shows.");
            Assert.AreEqual(ScrollBarVisibility.Disabled, table.Rows.HorizontalScrollBarVisibility, table.Name);
            Assert.AreEqual(ScrollBarVisibility.Disabled, table.HeadingRow.HorizontalScrollBarVisibility, table.Name);
            Assert.AreEqual(new Thickness(0), table.List.Padding, table.Name + ": room is kept for a bar.");
            Assert.AreEqual(table.Rows.Viewport.Width, table.Rows.Extent.Width, 0.5, table.Name + ": the rows are wider than the table.");
            AssertColumnsMeet(table, "at rest");
            Button last = table.Headings[^1];
            Assert.IsTrue(Left(last, table.List) + last.Bounds.Width <= table.List.Bounds.Width + 0.5, table.Name + ": the last heading is cut.");
        });
    }

    // At the least window the bar shows. At the left, half way and at the
    // right end, with the rows at their top and far down: every heading is
    // over its column and in the same place above the rows, and the bar up
    // and down is at the table's right edge. The right end shows the last
    // column, and the last row ends above the bar. Only rows in sight are made.
    [TestMethod]
    public void ANarrowWindowReachesEveryColumnWithTheHeadingsAboveTheirRows()
    {
        Each(Narrow, table =>
        {
            ScrollViewer rows = table.Rows;
            Assert.IsTrue(SidewaysBar(table).IsVisible, table.Name + ": no bar shows.");
            double most = rows.Extent.Width - rows.Viewport.Width;
            Assert.IsGreaterThan(1, most, table.Name + ": there is nothing to scroll to.");
            double headingTop = Top(table.Headings[0], table.List);
            foreach (double down in new[] { 0, Math.Min(4000, rows.Extent.Height - rows.Viewport.Height) })
            {
                foreach (double across in new[] { 0, Math.Floor(most / 2), most })
                {
                    rows.Offset = new Vector(across, down);
                    Settle();
                    string at = $"{across} across, {down} down";
                    Assert.AreEqual(across, rows.Offset.X, 0.5, table.Name + ", " + at);
                    AssertColumnsMeet(table, at);
                    Assert.AreEqual(headingTop, Top(table.Headings[0], table.List), 0.01, table.Name + ": the headings moved up or down, " + at);
                    if (rows.Extent.Height > rows.Viewport.Height + 1)
                    {
                        ScrollBar upDown = Bar(table, Orientation.Vertical);
                        Assert.IsTrue(upDown.IsVisible, table.Name + ": no bar up and down, " + at);
                        Assert.AreEqual(table.List.Bounds.Width, Left(upDown, table.List) + upDown.Bounds.Width, 1.5, table.Name + ": the bar up and down left the right edge, " + at);
                    }

                    Assert.IsLessThan(100, Made(table).Count, table.Name + ": rows out of sight were made, " + at);
                }
            }

            Button last = table.Headings[^1];
            Assert.IsTrue(Left(last, table.List) >= -0.5 && Left(last, table.List) + last.Bounds.Width <= rows.Viewport.Width + 0.5, table.Name + ": the last column is not in sight at the right end.");
            rows.Offset = new Vector(most, rows.Extent.Height);
            Settle();
            ListBoxItem bottom = Made(table)[^1];
            Assert.AreEqual(table.List.ItemCount - 1, table.List.IndexFromContainer(bottom), table.Name);
            Assert.IsTrue(Top(bottom, table.List) + bottom.Bounds.Height <= Top(SidewaysBar(table), table.List) + 0.5
                          || rows.Extent.Height <= rows.Viewport.Height, table.Name + ": the last row is under the bar.");
        });
    }

    // The pointer: Shift and the wheel, and a trackpad's sideways move, over
    // the rows; and the sideways move over the headings. The two move as one.
    [TestMethod]
    public void TheWheelMovesTheTableSideways()
    {
        Each(Narrow, table =>
        {
            Point overRow = Middle(Made(table)[1], table);
            Point overHeading = Middle(table.HeadingRow, table);
            foreach ((string name, Point at, Vector by, RawInputModifiers held) in new[]
            {
                ("Shift and the wheel", overRow, new Vector(0, -1), RawInputModifiers.Shift),
                ("a sideways move over the rows", overRow, new Vector(-1, 0), RawInputModifiers.None),
                ("a sideways move over the headings", overHeading, new Vector(-1, 0), RawInputModifiers.None),
            })
            {
                table.Rows.Offset = default;
                Settle();
                table.Window.Window.MouseWheel(at, by, held);
                Settle();
                Assert.IsGreaterThan(0, table.Rows.Offset.X, table.Name + ": " + name + " did not move the table.");
                Assert.AreEqual(0, table.Rows.Offset.Y, table.Name + ": " + name + " moved the rows down.");
                AssertColumnsMeet(table, name);
            }

            // The wheel alone still moves the rows down, and not across.
            table.Rows.Offset = default;
            Settle();
            if (table.Rows.Extent.Height > table.Rows.Viewport.Height + 1)
            {
                table.Window.Window.MouseWheel(overRow, new Vector(0, -1));
                Settle();
                Assert.IsGreaterThan(0, table.Rows.Offset.Y, table.Name);
                Assert.AreEqual(0, table.Rows.Offset.X, table.Name);
            }
        });
    }

    // The keyboard: Right along the headings to the last, and Shift+Tab back
    // to a heading scrolled out of sight, each bring the heading into sight
    // with its column under it.
    [TestMethod]
    public void AHeadingOutOfSightComesIntoSightWithTheKeyboard()
    {
        Each(Narrow, table =>
        {
            table.Headings[0].Focus(NavigationMethod.Tab);
            for (int index = 1; index < table.Headings.Count; index++)
            {
                table.Window.Press(Key.Right);
                Settle();
                Assert.AreSame(table.Headings[index], table.Window.Focused(), table.Name);
                AssertInSight(table, table.Headings[index]);
                AssertColumnsMeet(table, "on heading " + index);
            }

            // Tab from the last heading goes to the rows, which stay where they are across.
            double across = table.Rows.Offset.X;
            Assert.IsGreaterThan(0, across, table.Name);
            table.Window.Press(Key.Tab);
            Settle();
            Assert.IsTrue(table.List.IsKeyboardFocusWithin, table.Name + ": Tab did not go to the rows.");
            Assert.AreEqual(across, table.Rows.Offset.X, 0.5, table.Name + ": Tab into the rows moved the table sideways.");

            // The headings are one Tab stop: the first, or the last one used.
            table.Rows.Offset = default;
            Settle();
            table.Window.Press(Key.Tab, RawInputModifiers.Shift);
            Settle();
            Button heading = (Button)table.Window.Focused()!;
            Assert.IsTrue(table.Headings.Contains(heading), table.Name + ": Shift+Tab did not go to a heading.");
            AssertInSight(table, heading);
            AssertColumnsMeet(table, "after Shift+Tab");
        });
    }

    // Down, End, a click and a row chosen from elsewhere keep the table where
    // it is across, at the left, half way and at the right end; Right and
    // Left on a row move it by a column, to the right end and back.
    [TestMethod]
    public void MovingAlongTheRowsNeverMovesTheTableSideways()
    {
        Each(Narrow, table =>
        {
            ScrollViewer rows = table.Rows;
            double most = rows.Extent.Width - rows.Viewport.Width;
            int fromTheEnd = 2;
            foreach (double across in new[] { 0, Math.Floor(most / 2), most })
            {
                rows.Offset = new Vector(across, 0);
                Settle();
                table.List.SelectedIndex = 0;
                Made(table)[0].Focus(NavigationMethod.Directional);
                Settle();
                Assert.AreEqual(across, rows.Offset.X, 0.5, table.Name + ": the keyboard on the first row.");
                foreach (Key key in new[] { Key.Down, Key.Down, Key.PageDown, Key.End, Key.Up, Key.Home })
                {
                    table.Window.Press(key);
                    Settle();
                    Assert.AreEqual(across, rows.Offset.X, 0.5, $"{table.Name}: {key} at {across}.");
                }

                table.List.SelectedIndex = table.List.ItemCount - 1;
                table.List.ScrollIntoView(table.List.ItemCount - 1);
                Settle();
                Assert.AreEqual(across, rows.Offset.X, 0.5, table.Name + ": the last row chosen.");
                // Another row each time: on a fast machine a second click on
                // the same one is a double-click, which opens the record.
                Point row = Middle(Made(table)[^fromTheEnd++], table);
                table.Window.Window.MouseDown(row, MouseButton.Left);
                table.Window.Window.MouseUp(row, MouseButton.Left);
                Settle();
                Assert.AreEqual(across, rows.Offset.X, 0.5, table.Name + ": a click on a row.");
                AssertColumnsMeet(table, "after the moves");
            }

            rows.Offset = default;
            Settle();
            table.List.SelectedIndex = 0;
            Made(table)[0].Focus(NavigationMethod.Directional);
            table.Window.Press(Key.Right);
            Settle();
            Assert.AreEqual(Math.Min(table.Headings[0].Bounds.Width, most), rows.Offset.X, 1.5, table.Name + ": Right did not bring the second column to the left.");
            Assert.AreEqual(0, table.List.SelectedIndex, table.Name + ": Right chose another row.");
            foreach (Button _ in table.Headings)
            {
                table.Window.Press(Key.Right);
            }

            Settle();
            Assert.AreEqual(most, rows.Offset.X, 0.5, table.Name + ": Right does not reach the last column.");
            foreach (Button _ in table.Headings)
            {
                table.Window.Press(Key.Left);
            }

            Settle();
            Assert.AreEqual(0, rows.Offset.X, 0.5, table.Name + ": Left does not reach the first column.");
            Assert.AreEqual(0, table.List.SelectedIndex, table.Name);
        });
    }

    // The pointer on a heading: one cut by either edge comes into sight as it
    // is pressed, and that same click sorts by it; a click on a heading in
    // sight sorts, which fills the rows again, and leaves the table where it
    // is across.
    [TestMethod]
    public void AClickOnAHeadingSortsAndMovesTheTableOnlyToShowIt()
    {
        Each(Narrow, table =>
        {
            ScrollViewer rows = table.Rows;
            double room = table.HeadingRow.Bounds.Width;
            double most = rows.Extent.Width - rows.Viewport.Width;
            foreach (double across in new[] { 0, Math.Floor(most / 2), most })
            {
                foreach (bool atTheRight in new[] { false, true })
                {
                    rows.Offset = new Vector(across, 0);
                    Settle();
                    double edge = atTheRight ? room : 0;
                    Button? cut = table.Headings.FirstOrDefault(heading => Left(heading, table.HeadingRow) < edge - 12 && Left(heading, table.HeadingRow) + heading.Bounds.Width > edge + 12);
                    if (cut is null)
                    {
                        continue;
                    }

                    string before = AutomationProperties.GetItemStatus(cut) ?? string.Empty;
                    Point at = table.HeadingRow.TranslatePoint(new Point(atTheRight ? room - 6 : 6, table.HeadingRow.Bounds.Height / 2), table.Window.Window)!.Value;
                    table.Window.Window.MouseMove(at);
                    table.Window.Window.MouseDown(at, MouseButton.Left);
                    Settle();
                    table.Window.Window.MouseUp(at, MouseButton.Left);
                    Settle();
                    string name = $"{table.Name}, {AutomationProperties.GetName(cut)} at {across}, {(atTheRight ? "right" : "left")}";
                    Assert.AreNotEqual(before, AutomationProperties.GetItemStatus(cut) ?? string.Empty, name + ": the click did not sort.");
                    AssertColumnsMeet(table, name);
                    AssertInSight(table, cut);

                    // Again, now that it is whole.
                    double shown = rows.Offset.X;
                    before = AutomationProperties.GetItemStatus(cut) ?? string.Empty;
                    table.Window.Click(cut);
                    Settle();
                    Assert.AreNotEqual(before, AutomationProperties.GetItemStatus(cut) ?? string.Empty, name + ": the second click did not sort.");
                    Assert.AreEqual(shown, rows.Offset.X, 0.5, name + ": the second click moved the table sideways.");
                    AssertColumnsMeet(table, name + ", again");
                }
            }
        });
    }

    // The bar at the foot, dragged to its end and back.
    [TestMethod]
    public void DraggingTheBarMovesTheTableSideways()
    {
        Each(Narrow, table =>
        {
            double most = table.Rows.Extent.Width - table.Rows.Viewport.Width;
            Thumb thumb = SidewaysBar(table).GetVisualDescendants().OfType<Thumb>().Single();
            Point from = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), table.Window.Window)!.Value;
            Point to = from + new Vector(table.List.Bounds.Width, 0);
            table.Window.Window.MouseMove(from);
            table.Window.Window.MouseDown(from, MouseButton.Left);
            table.Window.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            Settle();
            Assert.AreEqual(most, table.Rows.Offset.X, 0.5, table.Name + ": the bar does not reach the last column.");
            AssertColumnsMeet(table, "dragged to the end");
            table.Window.Window.MouseMove(from, RawInputModifiers.LeftMouseButton);
            table.Window.Window.MouseUp(from, MouseButton.Left);
            Settle();
            Assert.AreEqual(0, table.Rows.Offset.X, 1.5, table.Name + ": the bar does not go back.");
            AssertColumnsMeet(table, "dragged back");
        });
    }

    // A filter that lists nothing, and is cleared again, leaves the Library's
    // table where it is across and its columns as wide as they were, with the
    // last heading within reach meanwhile.
    [TestMethod]
    public void AFilterKeepsThePlaceAcross()
    {
        using DiskLibrarySession session = Open();
        Headless.Run(
            () =>
            {
                using BoardWindow window = BoardWindow.Show(session, null, Narrow, Tall);
                Table table = Show(window, "ManuscriptTable");
                var page = (ViewModels.Library.LibraryViewModel)table.List.FindAncestorOfType<LibraryView>()!.DataContext!;
                double most = Math.Floor(table.Rows.Extent.Width - table.Rows.Viewport.Width);
                table.Rows.Offset = new Vector(most, 0);
                Settle();
                double[] wide = [.. table.Headings.Select(heading => heading.Bounds.Width)];
                foreach ((string filter, bool none) in new[] { ("no manuscript has this", true), (string.Empty, false) })
                {
                    page.FilterText = filter;
                    Assert.IsTrue(BoardWindow.WaitFor(() => page.Rows.Count == 0 == none, TimeSpan.FromSeconds(10)), "The filter did not fill the table.");
                    Settle();
                    CollectionAssert.AreEqual(wide, table.Headings.Select(heading => heading.Bounds.Width).ToArray(), $"\"{filter}\": the filter changed a column's width.");
                    Assert.IsTrue(SidewaysBar(table).IsVisible, $"\"{filter}\": no bar.");
                    Assert.AreEqual(table.Rows.Offset.X, table.HeadingRow.Offset.X, 0.5, $"\"{filter}\": the headings left their rows.");
                    most = Math.Min(most, table.Rows.Extent.Width - table.Rows.Viewport.Width);
                    Assert.IsGreaterThan(1, most, $"\"{filter}\": there is nothing to scroll to.");
                    Assert.AreEqual(most, table.Rows.Offset.X, 1.5, $"\"{filter}\": the filter moved the table sideways.");
                    if (none)
                    {
                        AssertInSight(table, table.Headings[^1]);
                    }
                }

                AssertColumnsMeet(table, "after the filter");
                return true;
            },
            TimeSpan.FromMinutes(3));
    }

    // The place across is kept while the window is made wider and narrower,
    // as far as there is one; wide enough, the table is at its left with no
    // bar; and the next visit begins at the left.
    [TestMethod]
    public void AWiderWindowEndsTheScrollingAndTheNextVisitBeginsAtTheLeft()
    {
        Each(Narrow, table =>
        {
            table.Rows.Offset = new Vector(table.Rows.Extent.Width, 0);
            Settle();
            table.Window.Window.Width = Wide;
            Settle();
            Assert.IsFalse(SidewaysBar(table).IsVisible, table.Name + ": the bar stayed.");
            Assert.AreEqual(0, table.Rows.Offset.X, table.Name);
            Assert.AreEqual(0, table.HeadingRow.Offset.X, table.Name);
            AssertColumnsMeet(table, "made wider");

            table.Window.Window.Width = Narrow;
            Settle();
            Assert.IsTrue(SidewaysBar(table).IsVisible, table.Name + ": the bar did not come back.");
            table.Rows.Offset = new Vector(table.Rows.Extent.Width, 0);
            Settle();
            PageRequest here = table.Window.Shell.Navigator.Current!;
            table.Window.Shell.Navigator.GoAsync(new PageRequest(PageKey.Board));
            Settle();
            table.Window.Shell.Navigator.GoAsync(here);
            Settle();
            Assert.AreEqual(0, table.Rows.Offset.X, table.Name + ": the visit did not begin at the left.");
            Assert.AreEqual(0, table.HeadingRow.Offset.X, table.Name);
        });
    }

    // Larger text makes the columns wider and never breaks a word: at a size
    // half as large again the tables scroll in a window that held them, and
    // the Library's shared columns still hold their whole heading.
    [TestMethod]
    public void LargerTextScrollsAndCutsNoHeading()
    {
        using DiskLibrarySession session = Open();
        Headless.Run(
            () =>
            {
                using BoardWindow window = BoardWindow.Show(session, null, Narrow, Tall);
                window.Window.Resources["BodyFontSize"] = 21d;
                foreach (string name in s_tables)
                {
                    Table table = Show(window, name);
                    Assert.IsTrue(SidewaysBar(table).IsVisible, name);
                    AssertColumnsMeet(table, "in larger text");
                    if (name == "ManuscriptTable")
                    {
                        LibraryView view = table.List.FindAncestorOfType<LibraryView>()!;
                        foreach ((int column, string word) in new[] { (3, "Target journal"), (4, "Route"), (6, "Tags") })
                        {
                            var probe = new TextBlock { Text = word, FontFamily = view.FontFamily, FontSize = 21, FontWeight = Avalonia.Media.FontWeight.Bold };
                            probe.Measure(Size.Infinity);
                            Assert.IsGreaterThanOrEqualTo(probe.DesiredSize.Width + 12, view.ColumnWidths[column], $"\"{word}\" is cut.");
                        }
                    }
                }

                return true;
            },
            TimeSpan.FromMinutes(3));
    }

    // Pictures of each table at the least window, at the left and at the
    // right end, in Light, Dark and a contrast theme, to look at.
    [TestMethod]
    public void PicturesOfTheLeastWindow()
    {
        using DiskLibrarySession session = Open();
        foreach (ThemeCase theme in new[] { ThemeCase.Light, ThemeCase.Dark, ThemeCase.Hc1 })
        {
            Headless.Run(
                () =>
                {
                    theme.Apply(Application.Current!);
                    using BoardWindow window = BoardWindow.Show(session, null, Narrow, Tall);
                    foreach (string name in s_tables)
                    {
                        Table table = Show(window, name);
                        foreach (string end in new[] { "left", "right" })
                        {
                            table.Rows.Offset = new Vector(end == "left" ? 0 : table.Rows.Extent.Width, 0);
                            Settle();
                            Easing.WaitUntilSteady(window.Window);
                            Pictures.Save(window.Window, $"sideways-{name}-{end}-{theme}", TestContext);
                        }
                    }

                    ThemeCase.Light.Apply(Application.Current!);
                    return true;
                },
                TimeSpan.FromMinutes(3));
        }
    }

    // One of the tables in a shown window.
    private sealed record Table(BoardWindow Window, string Name, ListBox List, ScrollViewer Rows, ScrollViewer HeadingRow, IReadOnlyList<Button> Headings);

    // Runs a check on each table, in one window of that width.
    private void Each(double width, Action<Table> check)
    {
        using DiskLibrarySession session = Open();
        Headless.Run(
            () =>
            {
                foreach (string name in s_tables)
                {
                    using BoardWindow window = BoardWindow.Show(session, null, width, Tall);
                    check(Show(window, name));
                }

                return true;
            },
            TimeSpan.FromMinutes(5));
    }

    private static Table Show(BoardWindow window, string name)
    {
        window.Shell.Navigator.GoAsync(new PageRequest(name == "ManuscriptTable" ? PageKey.Library : PageKey.Insights));
        Settle();
        UserControl view = window.Window.GetVisualDescendants().OfType<UserControl>().Single(control => control is LibraryView or InsightsView && control.IsEffectivelyVisible);
        if (view.DataContext is InsightsViewModel insights)
        {
            insights.SelectedViewIndex = name == "JournalTable" ? 0 : 1;
            Settle();
        }

        (string headings, string scroller) = name switch
        {
            "ManuscriptTable" => ("Headings", "HeadingScroller"),
            "JournalTable" => ("JournalHeadings", "JournalHeadingScroller"),
            _ => ("RouteHeadings", "RouteHeadingScroller"),
        };
        ListBox list = view.FindControl<ListBox>(name)!;
        Assert.IsTrue(list.IsEffectivelyVisible && list.ItemCount > 1, name + " does not show.");
        return new Table(
            window,
            name,
            list,
            list.GetVisualDescendants().OfType<ScrollViewer>().First(),
            view.FindControl<ScrollViewer>(scroller)!,
            [.. view.FindControl<ItemsControl>(headings)!.GetVisualDescendants().OfType<Button>()]);
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    // Each heading begins where its column begins in every row made.
    private static void AssertColumnsMeet(Table table, string when)
    {
        foreach (ListBoxItem row in Made(table))
        {
            Panel cells = row.GetVisualDescendants().OfType<Panel>().First(panel => panel is LibraryRowPanel or InsightsRowPanel);
            Assert.HasCount(table.Headings.Count, cells.Children, table.Name);
            double edge = Left(cells, table.List);
            for (int index = 0; index < table.Headings.Count; index++)
            {
                double column = edge + cells.Children.Take(index).Sum(cell => cell.Bounds.Width + cell.Margin.Left + cell.Margin.Right);
                Assert.AreEqual(column, HeadingLeft(table, index), 0.75, $"{table.Name}, {when}: heading {index} is not over its column.");
            }
        }
    }

    private static double HeadingLeft(Table table, int index) =>
        Left((Control)table.Headings[index].GetVisualAncestors().First(ancestor => ancestor.GetVisualParent() is LibraryRowPanel or InsightsRowPanel), table.List);

    private static void AssertInSight(Table table, Button heading)
    {
        double left = Left(heading, table.HeadingRow);
        Assert.IsTrue(left >= -0.5 && left + heading.Bounds.Width <= table.HeadingRow.Bounds.Width + 0.5,
            $"{table.Name}: {AutomationProperties.GetName(heading)} is at {left} to {left + heading.Bounds.Width} of {table.HeadingRow.Bounds.Width}.");
    }

    // The rows that show, from the top. A table that shows none is a fault of
    // the test's steps or of the table, never a pass.
    private static List<ListBoxItem> Made(Table table)
    {
        Assert.IsTrue(table.List.IsEffectivelyVisible, table.Name + " does not show any more.");
        List<ListBoxItem> made = [.. table.List.GetVisualDescendants().OfType<ListBoxItem>().Where(row => row.IsEffectivelyVisible).OrderBy(row => table.List.IndexFromContainer(row))];
        Assert.IsNotEmpty(made, table.Name + " shows no row.");
        return made;
    }

    private static ScrollBar SidewaysBar(Table table) => Bar(table, Orientation.Horizontal);

    private static ScrollBar Bar(Table table, Orientation way) =>
        table.Rows.GetVisualDescendants().OfType<ScrollBar>().Single(bar => bar.Orientation == way);

    private static double Left(Control control, Visual of) => control.TranslatePoint(default, of)!.Value.X;

    private static double Top(Control control, Visual of) => control.TranslatePoint(default, of)!.Value.Y;

    // A point in the window over the middle of what shows of a control.
    private static Point Middle(Control control, Table table)
    {
        Point left = table.List.TranslatePoint(default, table.Window.Window)!.Value;
        Point top = control.TranslatePoint(new Point(0, control.Bounds.Height / 2), table.Window.Window)!.Value;
        return new Point(left.X + (table.List.Bounds.Width / 2), top.Y);
    }

    private DiskLibrarySession Open()
    {
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), Path.Combine(_root, "settings"), LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }
}