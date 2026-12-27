using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests;

// What a screen reader is given on the shown Board (#478): containers it
// knows on the way to a card, the shelf tabs as tabs that say which one is
// selected, the title as a heading, a card's parts with nothing that says
// nothing among them, the application's name. On a real Mac, VoiceOver did
// not go into the Board's view, a shelf or a card (each of the control type
// Custom, which macOS gives the role "unknown"), heard the tabs as table rows
// with no selected state, and "Board" as plain text.
//
// The tabs and the heading are told to macOS differently (ShelfTabs.cs,
// MacScreenReader); both kinds are made here on any system. What macOS itself
// makes of them is read on the macOS runners (Read-TrialAccessibilityOnMac.ps1).
// The whole tree is held by AccessibilityTreeTests.
[TestClass]
public sealed class BoardScreenReaderTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-ScreenReader-" + Guid.NewGuid().ToString("N"));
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

    [TestMethod]
    public void NoContainerOnTheWayToAFirstCardsTitleIsCustom()
    {
        using DiskLibrarySession session = OpenExample();
        string found = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Button title = FirstCardTitle(board);
            var custom = new List<string>();
            var elements = new List<string>();
            AutomationPeer start = ControlAutomationPeer.CreatePeerForElement(title);
            for (AutomationPeer? peer = start; peer is not null; peer = peer.GetParent())
            {
                if (peer.GetAutomationControlType() == AutomationControlType.Custom)
                {
                    custom.Add(peer.GetClassName() + "#" + peer.GetAutomationId());
                }

                if (peer != start && peer.IsControlElement() && elements.Count < 2)
                {
                    elements.Add($"{peer.GetAutomationControlType()} \"{peer.GetName()}\"");
                }
            }

            return $"custom: {string.Join(", ", custom)}; title {start.GetName()} in {string.Join(" in ", elements)}";
        });

        // The two elements nearest the title, as a reader that walks only the
        // elements (Narrator, NVDA, VoiceOver) meets them: the card, one named
        // item (on macOS a group, CardItemAutomationPeer), in the shelf's list.
        string item = MacScreenReader.Applies ? "Group" : "ListItem";
        Assert.AreEqual(
            $"custom: ; title Example: retrieval practice in an introductory statistics course in {item} \"Example: retrieval practice in an introductory statistics course\" in List \"Pipeline (5)\"",
            found,
            "A container of the control type Custom (macOS: the role \"unknown\", which VoiceOver does not go into) lies between the window and the first card's title, or the card is not one named item of its shelf's list.");
    }

    [TestMethod]
    public void TheShelfTabsAreTabItemsInATabListThatSayWhichIsSelected()
    {
        using DiskLibrarySession session = OpenExample();
        string found = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            AutomationPeer strip = ControlAutomationPeer.CreatePeerForElement(board.Find<TabStrip>("ShelfTabs"));
            var lines = new List<string> { $"{strip.GetAutomationControlType()} \"{strip.GetName()}\"" };
            var kinds = new List<string>();
            foreach (TabStripItem tab in board.Tabs())
            {
                // The kind made for Windows and Linux, on any system.
                var peer = new ShelfTabAutomationPeer(tab, selectedAsValue: false);
                lines.Add($"{peer.GetAutomationControlType()} \"{peer.GetName()}\" selected {peer.GetProvider<ISelectionItemProvider>()?.IsSelected} toggle {peer.GetProvider<IToggleProvider>() is not null}");

                // The kind the shown tab makes on this system.
                AutomationPeer real = ControlAutomationPeer.CreatePeerForElement(tab);
                kinds.Add(real is ShelfTabAutomationPeer
                    ? $"selection item {real.GetProvider<ISelectionItemProvider>() is not null} toggle {real.GetProvider<IToggleProvider>() is not null}"
                    : real.GetType().Name);
            }

            // A tab's place, which Windows and macOS need in words, and Linux does not.
            IPositionInSet[] places = [.. board.Tabs().Select(tab => (IPositionInSet)ControlAutomationPeer.CreatePeerForElement(tab))];
            lines.Add(string.Join(", ", places.Select(place => $"\"{ScreenReaderPosition.AddTo(place.Description, place, applies: true)}\" \"{ScreenReaderPosition.AddTo(place.Description, place, applies: false)}\"")));
            string said = string.Join(", ", places.Cast<AutomationPeer>().Select(peer => peer.GetHelpText()));
            lines.Add(said == (ScreenReaderPosition.Applies || MacScreenReader.Applies ? "1 of 3, 2 of 3, 3 of 3" : ", , ") ? "said as this system wants it" : "said: " + said);
            return string.Join("\n", lines) + "\n" + string.Join(", ", kinds);
        });

        // Windows and Linux: a selection item, so Narrator and Orca say which
        // tab is selected. macOS: a toggle and no selection item (ShelfTabs.cs).
        string kind = $"selection item {!MacScreenReader.Applies} toggle {MacScreenReader.Applies}";
        Assert.AreEqual(
            "Tab \"Shelves\"\n" +
            "TabItem \"Pipeline (5)\" selected True toggle False\n" +
            "TabItem \"Published (1)\" selected False toggle False\n" +
            "TabItem \"File Drawer (1)\" selected False toggle False\n" +
            "\"1 of 3\" \"\", \"2 of 3\" \"\", \"3 of 3\" \"\"\n" +
            "said as this system wants it\n" +
            $"{kind}, {kind}, {kind}",
            found);
    }

    [TestMethod]
    public void OnMacOSAShelfTabIsOnWhileItsShelfIsShownAndIsNoSelectionItem()
    {
        using DiskLibrarySession session = OpenExample();
        string found = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            IReadOnlyList<TabStripItem> tabs = board.Tabs();
            ShelfTabAutomationPeer[] peers = [.. tabs.Select(tab => new ShelfTabAutomationPeer(tab, selectedAsValue: true))];
            var changes = new List<string>();
            foreach (ShelfTabAutomationPeer peer in peers)
            {
                peer.PropertyChanged += (_, e) =>
                {
                    if (e.Property == TogglePatternIdentifiers.ToggleStateProperty)
                    {
                        changes.Add($"{peer.GetName()} {e.OldValue}->{e.NewValue}");
                    }
                };
            }

            string States() => string.Join(", ", peers.Select(peer =>
                $"{peer.GetAutomationControlType()} {peer.GetName()} {peer.GetProvider<IToggleProvider>()?.ToggleState} selection item {peer.GetProvider<ISelectionItemProvider>() is not null}"));
            string before = States();
            board.Board.SelectedShelfIndex = 2;
            Dispatcher.UIThread.RunJobs();
            string places = string.Join(", ", tabs.SelectMany(tab => new[] { true, false }.Select(onMac => "\"" + new ShelfTabAutomationPeer(tab, onMac, onWindows: false).GetHelpText() + "\"")));
            return before + "\n" + States() + "\n" + string.Join(", ", changes.Order(StringComparer.Ordinal)) + "\n" + places;
        });

        Assert.AreEqual(
            "TabItem Pipeline (5) On selection item False, TabItem Published (1) Off selection item False, TabItem File Drawer (1) Off selection item False\n" +
            "TabItem Pipeline (5) Off selection item False, TabItem Published (1) Off selection item False, TabItem File Drawer (1) On selection item False\n" +
            "File Drawer (1) Off->On, Pipeline (5) On->Off\n" +
            "\"1 of 3\", \"\", \"2 of 3\", \"\", \"3 of 3\", \"\"",
            found,
            "On macOS a tab's selected state is its value, which Avalonia takes from a toggle only; a selection item would let VoiceOver's cursor choose the shelf.");
    }

    // VoiceOver's cursor chose a shelf by setting the tab's "selected"
    // (automation.mm, setAccessibilitySelected), which Avalonia allows only on
    // a selection item (automation.mm:519-522). So the macOS kind has none;
    // the Windows kind has one, and selecting it chooses the shelf, which is
    // what the macOS kind must not let VoiceOver's cursor do. (Moving the
    // keyboard's focus onto a tab chooses nothing on any system: the strip
    // ignores focus that is not directional, TabStrip.UpdateSelectionFromEvent.)
    [TestMethod]
    public void OnMacOSPressingATabChoosesItsShelfAndMovingOntoItDoesNot()
    {
        using DiskLibrarySession session = OpenExample();
        (bool MacSelectable, bool RealSelectable, int AfterPress, bool WindowsSelectable, int AfterSelect) found = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            IReadOnlyList<TabStripItem> tabs = board.Tabs();
            var published = new ShelfTabAutomationPeer(tabs[1], selectedAsValue: true);
            bool macSelectable = published.GetProvider<ISelectionItemProvider>() is not null;
            bool realSelectable = ControlAutomationPeer.CreatePeerForElement(tabs[1]).GetProvider<ISelectionItemProvider>() is not null;

            // VO-Space (automation.mm, accessibilityPerformPress: a toggle).
            published.GetProvider<IToggleProvider>()!.Toggle();
            Dispatcher.UIThread.RunJobs();
            int afterPress = board.Board.SelectedShelfIndex;

            // The contrast: the Windows kind's selection item chooses its shelf.
            ISelectionItemProvider? drawer = new ShelfTabAutomationPeer(tabs[2], selectedAsValue: false).GetProvider<ISelectionItemProvider>();
            drawer?.Select();
            Dispatcher.UIThread.RunJobs();
            return (macSelectable, realSelectable, afterPress, drawer is not null, board.Board.SelectedShelfIndex);
        });

        Assert.IsFalse(found.MacSelectable, "The macOS kind of tab is a selection item, so VoiceOver's cursor would choose its shelf when it moves onto it.");
        Assert.AreEqual(!MacScreenReader.Applies, found.RealSelectable, "The shown tab's selection item is not as this system wants it.");
        Assert.AreEqual(1, found.AfterPress, "Pressing the Published tab did not choose its shelf.");
        Assert.IsTrue(found.WindowsSelectable, "The Windows kind of tab is no selection item.");
        Assert.AreEqual(2, found.AfterSelect, "Selecting the File Drawer tab's selection item did not choose its shelf.");
    }

    [TestMethod]
    public void TheTitleIsALevelOneHeadingAndMacOSIsToldItIsAHeader()
    {
        using DiskLibrarySession session = OpenExample();
        string found = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            TextBlock title = board.Find<TextBlock>("PageTitle");
            AutomationPeer shown = ControlAutomationPeer.CreatePeerForElement(title);
            AutomationControlType wanted = MacScreenReader.Applies ? AutomationControlType.Header : AutomationControlType.Text;

            var elsewhere = new TextBlock { Text = "Board" };
            AutomationProperties.SetHeadingLevel(elsewhere, 1);
            MacScreenReader.MarkHeading(elsewhere, onMac: false);
            var mac = new TextBlock { Text = "Board" };
            AutomationProperties.SetHeadingLevel(mac, 1);
            MacScreenReader.MarkHeading(mac, onMac: true);

            return $"shown {shown.GetName()} level {shown.GetHeadingLevel()} as wanted here {shown.GetAutomationControlType() == wanted}; " +
                $"elsewhere {Describe(elsewhere)}; on macOS {Describe(mac)}";
        });

        Assert.AreEqual("shown Board level 1 as wanted here True; elsewhere Text Board level 1; on macOS Header Board level 1", found);
    }

    [TestMethod]
    public void ACardsTagsAreOneTextItsDotsAreNoListAndItsListIsNamedByItsShelf()
    {
        using DiskLibrarySession session = OpenExample();
        string found = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            ShelfView shelf = board.Shelf("PipelineShelf");
            AutomationPeer rows = ControlAutomationPeer.CreatePeerForElement(shelf.FindControl<CardRowList>("Rows")!);
            CardView[] cards = [.. shelf.GetVisualDescendants().OfType<CardView>().Where(card => card.IsVisible)];
            var lines = new List<string> { $"cards {rows.GetAutomationControlType()} \"{rows.GetName()}\"" };
            foreach (CardView card in cards.Take(2))
            {
                AutomationPeer strip = ControlAutomationPeer.CreatePeerForElement(card.GetVisualDescendants().OfType<TagStripPanel>().Single());
                AutomationPeer dots = ControlAutomationPeer.CreatePeerForElement(card.GetVisualDescendants().OfType<ItemsControl>().Single(control => control.Name == "RouteDots"));
                lines.Add($"tags {strip.GetAutomationControlType()} \"{strip.GetName()}\" element {strip.IsControlElement()} parts {strip.GetChildren().Count}; " +
                    $"dots {dots.GetAutomationControlType()} element {dots.IsControlElement()}");
            }

            // Nothing inside a card that a reader is offered and that says nothing, nor "+0".
            var silent = new List<string>();
            foreach (CardView card in cards)
            {
                Walk(ControlAutomationPeer.CreatePeerForElement(card), peer =>
                {
                    if (peer.IsControlElement() && peer.GetAutomationControlType() is AutomationControlType.Text or AutomationControlType.List &&
                        (string.IsNullOrWhiteSpace(peer.GetName()) || peer.GetName() == "+0"))
                    {
                        silent.Add($"{peer.GetAutomationControlType()} \"{peer.GetName()}\"");
                    }
                });
            }

            lines.Add($"{cards.Length} cards, silent: {string.Join(", ", silent)}");
            return string.Join("\n", lines);
        });

        Assert.AreEqual(
            "cards List \"Pipeline (5)\"\n" +
            "tags Text \"Tags: teaching\" element True parts 0; dots None element False\n" +
            "tags None \"\" element False parts 0; dots None element False\n" +
            "5 cards, silent: ",
            found);
    }

    [TestMethod]
    public void TheApplicationIsNamedAsTheProduct()
    {
        string name = Headless.Run(() => Application.Current!.Name ?? string.Empty);

        Assert.AreEqual(ProductInfo.ProductName, name, "macOS names the process after the application; Avalonia's own name is \"Avalonia Application\".");
    }

    private static string Describe(TextBlock text)
    {
        AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(text);
        return $"{peer.GetAutomationControlType()} {peer.GetName()} level {peer.GetHeadingLevel()}";
    }

    private static Button FirstCardTitle(BoardWindow board) =>
        board.Shelf("PipelineShelf").GetVisualDescendants().OfType<CardView>().First(card => card.IsVisible).FindControl<Button>("Title")
            ?? throw new AssertFailedException("The first card has no title.");

    private static void Walk(AutomationPeer peer, Action<AutomationPeer> visit)
    {
        visit(peer);
        foreach (AutomationPeer child in peer.GetChildren())
        {
            Walk(child, visit);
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
