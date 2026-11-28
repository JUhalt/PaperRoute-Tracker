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
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// The page host and the window's layout (shell design B6a, 2.1 and 6): the
// Board sits in the page host, to the right of the rail and above the notice
// strip, as today's page area does (Form1.vb:336-371, 647-674); the host is
// the window's one Main landmark, named by the page it shows; and Tab goes
// through the rail, then the page, then the strip. Each test builds the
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
    // another page's when that page is the one shown.
    [TestMethod]
    public void ThePageHostIsTheMainLandmarkNamedByThePage()
    {
        using DiskLibrarySession session = OpenSession();
        var library = new FakePage(PageKey.Library);

        (AutomationLandmarkType? landmark, AutomationLandmarkType? peerLandmark, int mains, string id, string board, string other) = Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session, ThemeVariant.Light);
            PageHost host = Find<PageHost>(window.Window, "PageHost");
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(host);
            int count = window.Window.GetVisualDescendants().OfType<Control>()
                .Count(control => AutomationProperties.GetLandmarkType(control) == AutomationLandmarkType.Main);
            string boardName = peer.GetName() ?? string.Empty;

            window.Shell.CurrentPage = library;
            Dispatcher.UIThread.RunJobs();
            string otherName = peer.GetName() ?? string.Empty;
            window.Shell.CurrentPage = window.Board;
            Dispatcher.UIThread.RunJobs();
            return (AutomationProperties.GetLandmarkType(host), peer.GetLandmarkType(), count, peer.GetAutomationId() ?? string.Empty, boardName, otherName);
        });

        Assert.AreEqual(AutomationLandmarkType.Main, landmark, "The page host's landmark.");
        Assert.AreEqual(AutomationLandmarkType.Main, peerLandmark, "The landmark its automation peer reports.");
        Assert.AreEqual(1, mains, "The window has one Main landmark.");
        Assert.AreEqual("PageHost", id);
        Assert.AreEqual("Board", board, "The host is named by the Board's title while the Board is shown.");
        Assert.AreEqual("Library", other, "The host is named by the page shown.");
    }

    // Tab from the window's start goes through the rail's stops, then the
    // page's, then the strip's, and never back (section 6; the guide's Tab
    // route, 5.2). The strip holds no stop until its notices have buttons
    // (B11), so the test puts one button in it, standing for those.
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
        Assert.AreEqual("Rail.Board", first, "Tab first reaches the rail's Board item.");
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
