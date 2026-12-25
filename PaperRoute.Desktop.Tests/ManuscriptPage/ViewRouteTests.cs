using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Route;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// The manuscript header's View Route (#435, build 20, SMALLGAPS; the target
// map's row 37) in the app's own window on the example: the button shows what
// the card's View route shows, and Close Route or Esc comes back to the
// section, the control and the unsaved edits the page had.
[TestClass]
public sealed class ViewRouteTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-ViewRoute-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    // Today's order in the header (Form1.ManuscriptPage.vb:802-890), and the
    // same route as the card's View route opens.
    [TestMethod]
    public void TheHeaderButtonShowsWhatTheCardsViewRouteShows()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Submitted(session);
        (string[] header, string fromCard, string fromHeader) = Headless.Run(() =>
        {
            string card;
            using (PageWindow window = PageWindow.Show(session))
            {
                window.Click(window.Board.Card("PipelineShelf", paper.Title).Part<Button>("ViewRoute"));
                card = Shown(window);
            }

            using PageWindow opened = PageWindow.Show(session, paper.Id);
            string[] buttons = [.. opened.Part<StackPanel>("Actions").Children.Select(child => child.Name ?? string.Empty)];
            opened.Click(opened.Part<Button>("ViewRoute"));
            return (buttons, card, Shown(opened));
        });

        CollectionAssert.AreEqual(new[] { "CopyCitation", "ViewRoute", "More" }, header);
        StringAssert.StartsWith(fromCard, "Route, tab Route, ", StringComparison.Ordinal);
        Assert.AreEqual(fromCard, fromHeader);
    }

    // From the title box with an edit not saved: a click shows the Route,
    // Esc comes back to the box, the edit is still there and nothing was
    // asked or read again; typing goes on where it stopped.
    [TestMethod]
    public void EscComesBackToTheBoxWithTheEditsKept()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Submitted(session);
        List<string> steps = Headless.Run(() =>
        {
            var said = new List<string>();
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" one");
            ViewModels.ManuscriptPage.WorkingCopy copy = window.Page.Copy;
            Manuscript working = copy.Working;
            window.Click(window.Part<Button>("ViewRoute"));
            said.Add($"{window.Page.SelectedSection?.Key}, keyboard on {window.FocusedId}, button {AutomationProperties.GetName(window.Part<Button>("ViewRoute"))}, unsaved {window.Page.HasUnsavedWork}, question {window.Question is not null}");
            window.Press(Key.Escape);
            Keyboard.Type(window.Window, " two");
            Dispatcher.UIThread.RunJobs();
            said.Add($"{window.Page.SelectedSection?.Key}, keyboard on {window.FocusedId}, button {AutomationProperties.GetName(window.Part<Button>("ViewRoute"))}, title kept {window.TitleBox.Text == paper.Title + " one two"}, same copy {ReferenceEquals(working, window.Page.Copy.Working)}");
            window.Press(Key.Escape);
            said.Add($"Esc again: {window.Page.SelectedSection?.Key}");
            return said;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "Route, keyboard on Manuscript.Section.Route, button Close Route, unsaved True, question False",
                "Overview, keyboard on Manuscript.Title, button View Route, title kept True, same copy True",
                "Esc again: Overview",
            },
            steps,
            string.Join(Environment.NewLine, steps));
    }

    // The section comes back scrolled as far as it was, not at its top.
    [TestMethod]
    public void TheSectionComesBackScrolledAsItWas()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Submitted(session);
        (double before, double route, double after) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            ScrollViewer scroll = window.Part<ScrollViewer>("SectionScroll");
            scroll.Offset = new Avalonia.Vector(0, 200);
            Dispatcher.UIThread.RunJobs();
            double from = scroll.Offset.Y;
            window.Click(window.Part<Button>("ViewRoute"));
            double shown = scroll.Offset.Y;
            window.Press(Key.Escape);
            return (from, shown, scroll.Offset.Y);
        });

        Assert.IsGreaterThan(0, before, "The Overview is long enough to scroll.");
        Assert.AreEqual(0, route, "The Route shows from its top.");
        Assert.AreEqual(before, after);
    }

    // By the keyboard alone, and from another section: Enter on the button
    // opens, Esc comes back to the button; Close Route does as Esc.
    [TestMethod]
    public void TheKeyboardOpensAndClosesTheRouteFromAnySection()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Submitted(session);
        List<string> steps = Headless.Run(() =>
        {
            var said = new List<string>();
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.ClickTab("Versions");
            Button button = window.Part<Button>("ViewRoute");
            button.Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            said.Add($"Enter: {window.Page.SelectedSection?.Key}, {window.FocusedId}");
            window.Press(Key.Escape);
            said.Add($"Esc: {window.Page.SelectedSection?.Key}, {window.FocusedId}");
            window.Press(Key.Enter);
            button.Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            said.Add($"Close Route: {window.Page.SelectedSection?.Key}, {window.FocusedId}");
            return said;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "Enter: Route, Manuscript.Section.Route",
                "Esc: Versions, Manuscript.ViewRoute",
                "Close Route: Versions, Manuscript.ViewRoute",
            },
            steps,
            string.Join(Environment.NewLine, steps));
    }

    // A tab chosen instead leaves nothing to close, and a Route shown by its
    // own tab is not the button's: Esc does nothing there. An open Route
    // Report is closed before the Route is, and View Route shows the route,
    // not a report left open over it.
    [TestMethod]
    public void OnlyTheRouteTheButtonOpenedIsClosed()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Submitted(session);
        List<string> steps = Headless.Run(() =>
        {
            var said = new List<string>();
            using PageWindow window = PageWindow.Show(session, paper.Id);
            ManuscriptEditorViewModel page = window.Page;
            RouteSection route = page.Sections.OfType<RouteSection>().Single();
            void Say(string step) => said.Add($"{step}: {page.SelectedSection?.Key}, {page.RouteButtonText}, report {route.HasReport}");

            page.ViewRouteCommand.Execute(null);
            Say("View Route");
            window.ClickTab("Versions");
            Say("The Versions tab");
            window.ClickTab("Route");
            window.Press(Key.Escape);
            Say("The Route tab, then Esc");
            page.ViewRouteCommand.Execute(null);
            Say("View Route on it");

            window.ClickTab("Overview");
            page.ViewRouteCommand.Execute(null);
            Task report = page.RouteReportCommand.ExecuteAsync(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => report.IsCompleted, PageWindow.Limit), "The Route Report did not open.");
            Assert.IsFalse(page.CloseRouteOnEsc(), "Esc is the report's while it is open.");
            Say("Route Report");
            window.ClickTab("Overview");
            page.ViewRouteCommand.Execute(null);
            Say("View Route after it");
            window.Go(new PageRequest(PageKey.Library));
            Assert.IsFalse(page.IsRouteOpenedHere, "The page was left.");
            return said;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "View Route: Route, Close Route, report False",
                "The Versions tab: Versions, View Route, report False",
                "The Route tab, then Esc: Route, View Route, report False",
                "View Route on it: Route, View Route, report False",
                "Route Report: Route, Close Route, report True",
                "View Route after it: Route, Close Route, report False",
            },
            steps,
            string.Join(Environment.NewLine, steps));
    }

    // Off with no record to show, as Copy Citation beside it.
    [TestMethod]
    public void ItIsOffWithNoSavedRecord()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Submitted(session);
        (bool on, bool gone) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            bool shown = window.Page.ViewRouteCommand.CanExecute(null);
            window.Page.Open(Guid.NewGuid());
            return (shown, window.Page.ViewRouteCommand.CanExecute(null));
        });

        Assert.IsTrue(on);
        Assert.IsFalse(gone);
    }

    // The section shown, the tab with the keyboard's place, and the route's words.
    private static string Shown(PageWindow window)
    {
        Assert.IsTrue(BoardWindow.WaitFor(() => window.FocusedId == "Manuscript.Section.Route", PageWindow.Limit), $"The keyboard is on {window.FocusedId}.");
        RouteSection route = window.Page.Sections.OfType<RouteSection>().Single();
        return $"{window.Page.SelectedSection?.Key}, tab {AutomationProperties.GetName(window.SelectedTab())}, {route.Summary}, {string.Join(" | ", route.Waypoints.Select(row => row.OpenName))}";
    }

    private static Manuscript Submitted(DiskLibrarySession session) =>
        session.Manuscripts.FirstOrDefault(manuscript => manuscript.Location == ManuscriptLocation.Pipeline && manuscript.Submissions.Count > 0)
        ?? throw new AssertFailedException("The example has no Pipeline manuscript with a submission.");

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }
}
