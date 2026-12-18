using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.ManuscriptPage.Route;
using PaperRoute.Desktop.RouteMap;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Route;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.RouteMap;

// The Route section in the window (#429, build 14): shown by the app's own
// shell over the example library, written to a folder of the test's own and
// read through the session (DiskLibrarySession). Its parts, the keyboard's
// order through its waypoints (the guide's: Tab from waypoint to waypoint in
// route order, Enter opens the one it is on), a double-click on a card, its
// accessibility tree, its pictures in Light and Dark, and the read-only case.
[TestClass]
public sealed class RouteViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialRoute-" + Guid.NewGuid().ToString("N"));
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

    // The section's tab, its header card, the map card with its key and the
    // route drawn to scale, and a card per waypoint, each with its Open in
    // Manuscript named for its waypoint.
    [TestMethod]
    public void TheExampleShowsTheRouteWithItsParts()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = RouteSurfaces.Routed(session);

        Dictionary<string, string> facts = Headless.Run(() => English(() =>
        {
            using PageWindow window = Show(session, paper);
            RouteSection section = window.Page.Sections.OfType<RouteSection>().Single();
            RouteMapBar bar = window.Part<RouteMapBar>("Bar");
            return new Dictionary<string, string>
            {
                ["Tab"] = AutomationProperties.GetName(window.SelectedTab()) ?? string.Empty,
                ["Eyebrow"] = window.Part<TextBlock>("Eyebrow").Text ?? string.Empty,
                ["Summary"] = (window.Part<TextBlock>("Summary").Text == section.Summary && section.Summary.Length > 0).ToString(),
                ["Hint"] = window.Part<TextBlock>("Hint").Text ?? string.Empty,
                ["Map"] = (window.Part<RouteMapView>("Map").IsEffectivelyVisible && bar.Bounds.Height > 0 && bar.Bounds.Width > 0).ToString(),
                ["MapTitle"] = (window.Part<TextBlock>("MapTitle").Text == section.Map?.Title).ToString(),
                ["BarName"] = AutomationProperties.GetName(bar) ?? string.Empty,
                ["Legend"] = string.Join(", ", window.Part<ItemsControl>("Legend").GetVisualDescendants().OfType<RouteSwatch>().Select(swatch => swatch.Kind)),
                ["Cards"] = Cards(window).Count.ToString(CultureInfo.InvariantCulture),
                ["Rows"] = section.Waypoints.Count.ToString(CultureInfo.InvariantCulture),
                ["Opens"] = string.Join(" | ", Opens(window).Select(button => AutomationProperties.GetName(button))),
                ["Names"] = string.Join(" | ", section.Waypoints.Select(row => row.OpenName)),
                ["Empty"] = window.Part<TextBlock>("EmptyLine").IsEffectivelyVisible.ToString(),
            };
        }));

        Assert.AreEqual("Route", facts["Tab"]);
        Assert.AreEqual("MANUSCRIPT ROUTE", facts["Eyebrow"]);
        Assert.AreEqual("True", facts["Summary"]);
        Assert.AreEqual("Double-click a route card—or use Open in Manuscript—to inspect the authoritative record.", facts["Hint"]);
        Assert.AreEqual("True", facts["Map"]);
        Assert.AreEqual("True", facts["MapTitle"]);
        StringAssert.StartsWith(facts["BarName"], "Route drawn to scale. ");
        StringAssert.Contains(facts["Legend"], "Journal");
        Assert.AreEqual(facts["Rows"], facts["Cards"]);
        Assert.AreNotEqual("0", facts["Rows"]);
        Assert.AreEqual(facts["Names"], facts["Opens"]);
        Assert.AreEqual("False", facts["Empty"]);
    }

    // The done test (#429, USER_GUIDE.md: "Tab moves from waypoint to
    // waypoint in route order, and Enter opens the one you are on in the
    // manuscript page"): from the drawn map, each Tab goes to the next
    // waypoint's Open in Manuscript, in the core's route order; Enter on one
    // shows the section it refers to (the Overview while that one is not
    // built) and gives that section's tab the keyboard.
    [TestMethod]
    public void WaypointKeyboardOrderIsTheGuides()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = RouteSurfaces.Routed(session);

        (List<string> walked, string[] expected, string mapFocused, string afterEnter, string asked, string keyboard) = Headless.Run(() => English(() =>
        {
            using PageWindow window = Show(session, paper);
            RouteSection section = window.Page.Sections.OfType<RouteSection>().Single();
            RouteMapBar bar = window.Part<RouteMapBar>("Bar");
            bar.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            string onMap = window.FocusedId;

            var walked = new List<string>();
            for (int step = 0; step < section.Waypoints.Count; step++)
            {
                window.Press(Key.Tab);
                walked.Add(window.Focused is Button { Name: "OpenButton" } open ? AutomationProperties.GetName(open) ?? string.Empty : window.FocusedId);
            }

            // Back to the second waypoint, and Enter.
            Button second = Opens(window)[1];
            second.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            WaypointRow row = section.Waypoints[1];
            window.Press(Key.Enter);
            BoardWindow.WaitFor(() => window.Page.SelectedSection is not RouteSection, PageWindow.Limit);
            Dispatcher.UIThread.RunJobs();
            string expectedKey = ManuscriptEditorViewModel.WaypointSectionKey(row.Waypoint);
            Guid? want = expectedKey == ManuscriptSectionKeys.Versions ? row.Waypoint.VersionId
                : expectedKey == ManuscriptSectionKeys.Submissions ? row.Waypoint.SubmissionId
                : null;
            Guid? got = window.Page.SelectedSection switch
            {
                PaperRoute.ViewModels.ManuscriptPage.Versions.VersionsSection versions => versions.SelectedRow?.Id,
                PaperRoute.ViewModels.ManuscriptPage.Submissions.SubmissionsSection submissions => submissions.SelectedRow?.Id,
                _ => null,
            };
            Assert.AreEqual(want, got, "Enter did not select the waypoint's own version or submission.");
            return (
                walked,
                section.Waypoints.Select(item => item.OpenName).ToArray(),
                onMap,
                window.Page.SelectedSection?.Key ?? "nothing",
                expectedKey,
                window.FocusedId);
        }));

        Assert.AreEqual("RouteMap.Bar", mapFocused, "The drawn map is a stop of its own.");
        CollectionAssert.AreEqual(expected, walked, "Tab goes from waypoint to waypoint in route order.");
        Assert.AreEqual(asked, afterEnter, "Enter shows the waypoint's section.");
        Assert.AreEqual("Manuscript.Section." + asked, keyboard, "The keyboard is not on the shown section's tab.");
    }

    // A double-click on a waypoint's card opens it, as today's did; one click
    // does nothing.
    [TestMethod]
    public void ADoubleClickOnACardOpensItsWaypoint()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = RouteSurfaces.Routed(session);

        (bool afterOne, string after) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            Border card = Cards(window)[0];
            TextBlock title = card.GetVisualDescendants().OfType<TextBlock>().First(block => block.Classes.Contains("route-title"));
            window.Click(title);
            bool one = window.Page.SelectedSection is RouteSection;
            window.Click(title);
            BoardWindow.WaitFor(() => window.Page.SelectedSection is not RouteSection, PageWindow.Limit);
            Dispatcher.UIThread.RunJobs();
            return (one, window.Page.SelectedSection?.Key ?? "nothing");
        });

        Assert.IsTrue(afterOne, "One click left the Route.");
        Assert.AreNotEqual(ManuscriptSectionKeys.Route, after, "The double-click did not open the waypoint.");
    }

    // The section's accessibility tree and its Tab order, against the
    // checked-in text (Expected/route-section-tree.txt).
    [TestMethod]
    public void TheRouteSectionsTreeIsUnchanged()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = RouteSurfaces.Routed(session);

        string text = Headless.Run(() => English(() =>
        {
            using PageWindow window = Show(session, paper);
            return Describe(window);
        }));

        AccessibilityTreeTests.Compare("route-section-tree", text);
    }

    // Pictures of the section for people to look at, in Light and in Dark.
    [TestMethod]
    public void TheRouteSectionIsSavedInLight() => SaveRoute(ThemeVariant.Light, "light");

    [TestMethod]
    public void TheRouteSectionIsSavedInDark() => SaveRoute(ThemeVariant.Dark, "dark");

    // On a library that saves nothing the Route shows and opens as on any:
    // it writes nothing, so nothing is off.
    [TestMethod]
    public void OnALibraryThatSavesNothingTheRouteStillOpens()
    {
        (List<Manuscript> manuscripts, AuthorLibraryData library) = ExampleLibraryService.Create(Papers.Today);
        using var session = new MemorySession(manuscripts, Papers.Today, authorLibrary: library);
        Manuscript paper = RouteSurfaces.Routed(session);

        (bool allOn, int cards, string after) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            List<Button> opens = Opens(window);
            bool on = opens.Count > 0 && opens.All(button => button.IsEffectivelyEnabled) && window.Part<RouteMapBar>("Bar").Focusable;
            int count = Cards(window).Count;
            opens[0].Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Enter);
            BoardWindow.WaitFor(() => window.Page.SelectedSection is not RouteSection, PageWindow.Limit);
            Dispatcher.UIThread.RunJobs();
            return (on, count, window.Page.SelectedSection?.Key ?? "nothing");
        });

        Assert.IsTrue(allOn, "An Open in Manuscript is off on a library that saves nothing.");
        Assert.IsGreaterThan(0, cards);
        Assert.AreNotEqual(ManuscriptSectionKeys.Route, after);
    }

    private void SaveRoute(ThemeVariant variant, string theme)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = RouteSurfaces.Routed(session);
        string path = Headless.Run(() => English(() =>
        {
            using PageWindow window = PageWindow.Show(session, variant: variant);
            window.Go(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Route));
            Easing.WaitUntilSteady(window.Window);
            return Pictures.Save(window.Window, "route-section-" + theme, TestContext);
        }));

        Assert.IsTrue(File.Exists(path), $"No picture at {path}.");
        TestContext.WriteLine(path);
    }

    // The Route view's peers as a tree, then its Tab order from the drawn
    // map until the keyboard leaves the section, in AccessibilityTree's form.
    private static string Describe(PageWindow window)
    {
        RouteView view = window.View.GetVisualDescendants().OfType<RouteView>().Single(item => item.IsEffectivelyVisible);
        var text = new StringBuilder();
        text.Append("# tree\n");
        Walk(ControlAutomationPeer.CreatePeerForElement(view), 0, text);

        window.Part<RouteMapBar>("Bar").Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        var stops = new List<Control>();
        while (window.Focused is Control stop && stop.GetVisualAncestors().Contains(view) && stops.Count < 100)
        {
            stops.Add(stop);
            window.Press(Key.Tab);
        }

        text.Append("# tab order\n");
        for (int index = 0; index < stops.Count; index++)
        {
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(stops[index]);
            text.Append(CultureInfo.InvariantCulture, $"{index + 1} | {stops[index].GetType().Name} | {peer.GetAutomationControlType()} | name=\"{Clean(peer.GetName())}\" | id=\"{Clean(peer.GetAutomationId())}\"\n");
        }

        return text.ToString();
    }

    private static void Walk(AutomationPeer peer, int depth, StringBuilder text)
    {
        Control? owner = (peer as ControlAutomationPeer)?.Owner;
        text.Append(new string(' ', depth * 2))
            .Append(peer.GetAutomationControlType())
            .Append(" | name=\"").Append(Clean(peer.GetName())).Append('"')
            .Append(" | help=\"").Append(Clean(peer.GetHelpText())).Append('"')
            .Append(" | id=\"").Append(Clean(peer.GetAutomationId())).Append('"')
            .Append(" | tabstop=").Append(owner is { Focusable: true, IsTabStop: true } ? "yes" : "no")
            .Append('\n');
        foreach (AutomationPeer child in peer.GetChildren())
        {
            Walk(child, depth + 1, text);
        }
    }

    private static string Clean(string? value) =>
        (value ?? string.Empty).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);

    private static PageWindow Show(ILibrarySession session, Manuscript paper)
    {
        PageWindow window = PageWindow.Show(session);
        window.Go(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Route));
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static List<Border> Cards(PageWindow window) =>
        [.. window.View.GetVisualDescendants().OfType<Border>().Where(border => border.Classes.Contains("route-card") && border.IsEffectivelyVisible)];

    private static List<Button> Opens(PageWindow window) =>
        [.. window.View.GetVisualDescendants().OfType<Button>().Where(button => button.Name == "OpenButton" && button.IsEffectivelyVisible)];

    // Runs with today's English dates (the form's "MMM d, yyyy"), on the
    // interface thread.
    private static T English<T>(Func<T> run)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            return run();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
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
