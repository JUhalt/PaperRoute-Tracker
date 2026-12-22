using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// The page host and the window's layout (shell design B6a, 2.1 and 6): the
// Board sits in the page host, to the right of the rail and above the notice
// strip, as today's page area does (Form1.vb:336-371, 647-674); the host is
// the window's one Main landmark, named by the page it shows; and Tab goes
// through the rail, then the page, then the strip. Pages other than the
// Board are the tests' own stand-ins (StandInPages), so building a page
// changes none of these tests. Each test builds the
// example in a temporary folder of its own, under the assembly's storage
// guard.
[TestClass]
public sealed class PageHostTests : StorageCheckedTests
{
    private const int TabLimit = 120;

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialPageHost-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        LargeLibraryFixture.WriteExample(_root);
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

    // The Board's view, found by its name as the Board's tests and the
    // measurement find it, is the page host's one child, shown and filling
    // it; the host lies right of the rail, under the banner, and over the
    // strip, which runs under it to the window's foot; the rail runs from
    // the banner to the foot.
    [TestMethod]
    public void TheBoardIsShownInsideThePageHost()
    {
        using DiskLibrarySession session = OpenSession();

        (bool inHost, int children, bool shown, Rect view, Rect host, Rect rail, Rect banner, Rect strip, Size client) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            MainWindow window = board.Window;
            PageHost pageHost = Find<PageHost>(window, "PageHost");
            return (ReferenceEquals(board.View.Parent, pageHost), pageHost.Children.Count, board.View.IsEffectivelyVisible,
                    board.View.Bounds, InWindow(pageHost, window), InWindow(Find<Border>(window, "Rail"), window),
                    InWindow(Find<Border>(window, "Banner"), window), InWindow(Find<Border>(window, "NoticeStrip"), window), window.ClientSize);
        });

        Assert.IsTrue(inHost, "The Board's view is not a child of the page host.");
        Assert.AreEqual(1, children, "The Board is the only page the host holds.");
        Assert.IsTrue(shown, "The Board's view is not shown.");
        Assert.AreEqual(new Rect(host.Size), view, "The Board's view fills the page host.");

        Assert.AreEqual(new Point(0, 0), banner.TopLeft, "The banner starts at the window's top left.");
        Assert.AreEqual(client.Width, banner.Width, "The banner runs across the window.");
        Assert.AreEqual(new Point(0, banner.Bottom), rail.TopLeft, "The rail starts under the banner, at the window's left.");
        Assert.AreEqual(client.Height, rail.Bottom, "The rail runs to the window's foot.");
        Assert.AreEqual(new Point(rail.Right, banner.Bottom), host.TopLeft, "The page host starts right of the rail, under the banner.");
        Assert.AreEqual(client.Width, host.Right, "The page host runs to the window's right edge.");
        Assert.AreEqual(new Rect(host.Left, host.Bottom, host.Width, client.Height - host.Bottom), strip, "The strip lies under the page host, as wide, down to the window's foot.");
        Assert.IsGreaterThan(0, strip.Height, "The strip has no height.");
    }

    // The page host is the Main landmark (section 6), the window's only one,
    // on the element and on its automation peer, with the automation id
    // PageHost, and its name is the shown page's title: the Board's, and
    // another page's when the navigator shows that page (here a Library
    // stand-in of the test's own, StandInPages), whose view is then the one the host shows, the Board's
    // hidden (B6b).
    [TestMethod]
    public void ThePageHostIsTheMainLandmarkNamedByThePage()
    {
        using DiskLibrarySession session = OpenSession();

        (AutomationLandmarkType? landmark, AutomationLandmarkType? peerLandmark, int mains, string id, string board, string other, string otherShown) = Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session, ThemeVariant.Light, catalog: StandInPages.Catalog());
            PageHost host = Find<PageHost>(window.Window, "PageHost");
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(host);
            int count = window.Window.GetVisualDescendants().OfType<Control>()
                .Count(control => AutomationProperties.GetLandmarkType(control) == AutomationLandmarkType.Main);
            string boardName = peer.GetName() ?? string.Empty;

            Go(window.Shell, PageKey.Library);
            string otherName = peer.GetName() ?? string.Empty;
            string shown = string.Join(", ", host.Children.Where(child => child.IsVisible)
                .Select(child => child.GetType().Name + (ReferenceEquals(child.DataContext, window.Shell.CurrentPage) ? " of the page shown" : " of another page")));
            Go(window.Shell, PageKey.Board);
            return (AutomationProperties.GetLandmarkType(host), peer.GetLandmarkType(), count, peer.GetAutomationId() ?? string.Empty, boardName, otherName, shown);
        });

        Assert.AreEqual(AutomationLandmarkType.Main, landmark, "The page host's landmark.");
        Assert.AreEqual(AutomationLandmarkType.Main, peerLandmark, "The landmark its automation peer reports.");
        Assert.AreEqual(1, mains, "The window has one Main landmark.");
        Assert.AreEqual("PageHost", id);
        Assert.AreEqual("Board", board, "The host is named by the Board's title while the Board is shown.");
        Assert.AreEqual("Library", other, "The host is named by the page shown.");
        Assert.AreEqual("PageBeingBuiltView of the page shown", otherShown, "The views the host shows while Library's stand-in is the page.");
    }

    // The window's pages come from the catalog through the shell's navigator,
    // which starts on the Board (shell design 2.3; section 4, CreateShell):
    // the Board shown is the shell's one Board, the one the window's
    // BoardView binds, at the start and after a switch and Back; the page
    // shown is the navigator's, the shell says so each time it changes, and
    // the page host follows it.
    [TestMethod]
    public void TheShellShowsItsOneBoardThroughTheNavigator()
    {
        using DiskLibrarySession session = OpenSession();

        (bool boardFirst, string start, string away, bool hostAway, bool boardAgain, string changes) = Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session, ThemeVariant.Light, catalog: StandInPages.Catalog());
            ShellViewModel shell = window.Shell;
            PageHost host = Find<PageHost>(window.Window, "PageHost");
            var changed = new List<string>();
            shell.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ShellViewModel.CurrentPage))
                {
                    changed.Add(shell.CurrentPage.Title);
                }
            };

            bool first = OneBoard(window, host);
            string startedOn = shell.Navigator.Current?.ToString() ?? "nothing";
            Go(shell, PageKey.Library);
            string awayTitle = shell.CurrentPage.Title + (ReferenceEquals(shell.CurrentPage, shell.Navigator.CurrentPage) ? string.Empty : " (not the navigator's page)");
            bool hostFollows = ReferenceEquals(shell.CurrentPage, host.Page);
            Assert.IsTrue(shell.Navigator.GoBackAsync().GetAwaiter().GetResult(), "Back did not return to the Board.");
            Dispatcher.UIThread.RunJobs();
            return (first, startedOn, awayTitle, hostFollows, OneBoard(window, host), string.Join(", ", changed));
        });

        Assert.IsTrue(boardFirst, "At the start, the page shown, the navigator's page and the host's page are not all the shell's one Board.");
        Assert.AreEqual(new PageRequest(PageKey.Board).ToString(), start, "The navigator starts on the Board.");
        Assert.AreEqual("Library", away, "The page shown after the switch.");
        Assert.IsTrue(hostAway, "The page host does not follow the page shown.");
        Assert.IsTrue(boardAgain, "After Back, the Board shown is not the shell's one Board.");
        Assert.AreEqual("Library, Board", changes, "The shell reports each change of the page shown, once.");
    }

    // The navigator's page, the shell's and the host's are the shell's one
    // Board, which the window's BoardView shows.
    private static bool OneBoard(BoardWindow window, PageHost host) =>
        ReferenceEquals(window.Shell.Board, window.Shell.Navigator.CurrentPage)
        && ReferenceEquals(window.Shell.Board, window.Shell.CurrentPage)
        && ReferenceEquals(window.Shell.Board, host.Page)
        && ReferenceEquals(window.Shell.Board, window.View.DataContext);

    // A switch through the navigator, the one way pages are switched; it
    // ends at once, since no page here asks anything before it is left.
    private static void Go(ShellViewModel shell, PageKey page)
    {
        Task<bool> move = shell.Navigator.GoAsync(new PageRequest(page));
        Assert.IsTrue(move.IsCompleted && move.GetAwaiter().GetResult(), $"The navigator did not show {page}.");
        Dispatcher.UIThread.RunJobs();
    }

    // Tab from the window's start goes through the rail's stops, then the
    // page's, then the strip's, and never back (section 6; the guide's Tab
    // route, 5.2). The strip's real notice buttons come after the page in
    // NoticeStripViewTests.TheStripsButtonsComeAfterThePageInTabOrder (B11);
    // this test keeps a stand-in button in the strip, so that it pins the
    // window's layout order alone, whatever the notices do.
    [TestMethod]
    public void TheTabOrderIsRailThenPageThenStrip()
    {
        using DiskLibrarySession session = OpenSession();

        (string order, string first, string last, int stops) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            MainWindow window = board.Window;
            Border rail = Find<Border>(window, "Rail");
            PageHost host = Find<PageHost>(window, "PageHost");
            Border strip = Find<Border>(window, "NoticeStrip");

            var button = new Button { Name = "StripButton", Content = "Notice button" };
            Control text = strip.Child ?? throw new AssertFailedException("The strip holds nothing.");
            strip.Child = null;
            strip.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { text, button } };
            Dispatcher.UIThread.RunJobs();

            IReadOnlyList<Control> walk = FocusWalk.Tab(window, TabLimit);
            var regions = new List<string>();
            foreach (Control stop in walk)
            {
                string region = Within(stop, rail) ? "rail" : Within(stop, host) ? "page" : Within(stop, strip) ? "strip" : "elsewhere: " + stop.Name;
                if (regions.Count == 0 || regions[^1] != region)
                {
                    regions.Add(region);
                }
            }

            return (string.Join(", ", regions),
                    walk.Count > 0 ? AutomationProperties.GetAutomationId(walk[0]) ?? string.Empty : string.Empty,
                    walk.Count > 0 ? walk[^1].Name ?? string.Empty : string.Empty,
                    walk.Count);
        });

        Assert.AreEqual("rail, page, strip", order, $"The regions Tab goes through, in order ({stops} stops).");
        Assert.AreEqual("Rail.Toggle", first, "Tab first reaches the rail's Collapse navigation, as today's (Form1.Shell.vb:206-208; #420, build 5, RAILLOOK).");
        Assert.AreEqual("StripButton", last, "Tab last reaches the strip's button.");
    }

    private static T Find<T>(Window window, string name)
        where T : Control =>
        window.FindControl<T>(name) ?? throw new AssertFailedException($"The window has no {typeof(T).Name} named {name}.");

    private static Rect InWindow(Control control, Window window)
    {
        Point topLeft = control.TranslatePoint(default, window) ?? throw new AssertFailedException($"{control.Name} is not in the window.");
        return new Rect(topLeft, control.Bounds.Size);
    }

    private static bool Within(Control control, Control region) =>
        ReferenceEquals(control, region) || control.GetVisualAncestors().Contains(region);

    private DiskLibrarySession OpenSession()
    {
        var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }
}
