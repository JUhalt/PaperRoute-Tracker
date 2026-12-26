using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Shared;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests;

// What a screen reader is told of a shelf's cards, of a chip press and of the
// open stage and sort lists (#442, #478; CardListPeers.cs). VoiceOver's
// next-item command reached only the first card of a shelf, and no reader
// could reach a card the shelf had not drawn. These tests walk the peers as a
// reader does; what is said aloud is heard on the systems themselves.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class BoardCardListTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-CardList-" + Guid.NewGuid().ToString("N"));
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

    // Every card of a long Pipeline is an item, in the shelf's
    // order, with its name, description and place; reading them all makes no
    // card and scrolls nothing. Only the drawn ones hold a card's parts.
    [TestMethod]
    public void EveryCardOfAShelfIsAnItemOfItsListWhetherItIsDrawnOrNot()
    {
        using DiskLibrarySession session = Open(root => LargeLibraryFixture.Create(root, 160));
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            ShelfView shelf = board.Shelf("PipelineShelf");
            ShelfViewModel model = board.Board.Shelves[0];
            ScrollViewer scroller = shelf.FindControl<ScrollViewer>("Scroller")!;
            int made = CardView.MadeCount;

            AutomationPeer list = ListOf(shelf);
            CardItemAutomationPeer[] items = ItemsOf(shelf);

            Assert.IsGreaterThan(40, model.Cards.Count);
            CollectionAssert.AreEqual(model.Cards.ToArray(), items.Select(item => item.Card).ToArray(), "The items are the shelf's cards, in order.");
            for (int place = 0; place < items.Length; place++)
            {
                CardItemAutomationPeer item = items[place];
                CardViewModel card = model.Cards[place];
                Assert.AreEqual(card.Title, item.GetName());
                Assert.AreEqual(card.AutomationKey, item.GetAutomationId());
                Assert.StartsWith(card.AccessibleDescription, item.GetHelpText());
                Assert.AreEqual($"{place + 1} of {items.Length}", $"{item.PositionInSet} of {item.SizeOfSet}");
                Assert.AreSame(list, item.GetParent());
                Assert.IsTrue(item.IsControlElement() && item.IsContentElement(), "The item is an element of its own.");
                Assert.AreEqual(MacScreenReader.Applies ? AutomationControlType.Group : AutomationControlType.ListItem, item.GetAutomationControlType());
                Assert.IsNull(item.GetProvider<ISelectionItemProvider>(), "A reader's cursor selects nothing as it moves.");

                bool drawn = shelf.FindCardView(place) is not null;
                Assert.AreEqual(drawn ? 1 : 0, item.GetChildren().Count, $"Card {place + 1}, drawn {drawn}.");
                if (!drawn)
                {
                    Assert.IsTrue(item.IsOffscreen(), "A card that is not drawn is off the screen.");
                }
            }

            int drawnCount = items.Count(item => item.GetChildren().Count > 0);
            TestContext.WriteLine($"{items.Length} items, {drawnCount} drawn.");
            Assert.IsLessThan(items.Length / 2, drawnCount, "The shelf still draws only what is on screen and a margin.");
            Assert.AreEqual(made, CardView.MadeCount, "Reading the list makes no card.");
            Assert.AreEqual(default, scroller.Offset, "Reading the list scrolls nothing.");
            Assert.AreSame(items[^1], list.GetChildren()[^1], "The items stay the same from one reading to the next.");
        });
    }

    // A reader that brings a card into view (VoiceOver's cursor does, as it
    // moves on) finds the card's parts in it, and is told of them; a card the
    // shelf has let go of says so too. The place given before is the place
    // the card then has.
    [TestMethod]
    public void BringingAnItemIntoViewDrawsItsCardInIt()
    {
        using DiskLibrarySession session = Open(root => LargeLibraryFixture.Create(root, 160));
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            ShelfView shelf = board.Shelf("PipelineShelf");
            CardItemAutomationPeer[] items = ItemsOf(shelf);
            CardItemAutomationPeer first = items[0];
            CardItemAutomationPeer last = items[^1];
            Assert.HasCount(1, first.GetChildren());
            Assert.HasCount(0, last.GetChildren());
            Rect expected = last.GetBoundingRectangle();
            Rect list = ListOf(shelf).GetBoundingRectangle();
            int toldFirst = 0;
            int toldLast = 0;
            int toldList = 0;
            first.ChildrenChanged += (_, _) => toldFirst++;
            last.ChildrenChanged += (_, _) => toldLast++;
            ListOf(shelf).ChildrenChanged += (_, _) => toldList++;

            last.BringIntoView();
            Dispatcher.UIThread.RunJobs();

            Assert.AreEqual("1 1 0", $"{toldLast} {toldFirst} {toldList}", "Told: the last card, the first card, the list.");
            Assert.HasCount(1, last.GetChildren());
            Assert.HasCount(0, first.GetChildren());
            Assert.IsFalse(last.IsOffscreen());
            Assert.AreEqual(last.Card.AutomationKey + ".Title", Find(last, last.Card.AutomationKey + ".Title")?.GetAutomationId());
            Assert.AreSame(last, last.GetChildren()[0].GetParent(), "The way up from the card's view is its item.");

            // Where the card was said to be, measured from the top of the list.
            Rect drawn = last.GetBoundingRectangle();
            Rect scrolled = ListOf(shelf).GetBoundingRectangle();
            Assert.AreEqual(expected.X - list.X, drawn.X - scrolled.X, 1.0);
            Assert.AreEqual(expected.Width, drawn.Width, 1.0);
            Assert.AreEqual(expected.Height, drawn.Height, 1.0);
        });
    }

    // "Move the keyboard here" on a card that is not drawn: the keyboard is
    // on its title, which is a list item's in the shelf's list.
    [TestMethod]
    public void TheKeyboardGivenToAnItemGoesToItsCardsTitle()
    {
        using DiskLibrarySession session = Open(root => LargeLibraryFixture.Create(root, 160));
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            ShelfView shelf = board.Shelf("PipelineShelf");
            CardItemAutomationPeer item = ItemsOf(shelf)[^5];
            Assert.AreEqual(!MacScreenReader.Applies, item.IsKeyboardFocusable());

            item.SetFocus();
            Dispatcher.UIThread.RunJobs();

            var title = board.Focused() as Control;
            Assert.AreEqual(item.Card.AutomationKey + ".Title", CardParts.Id(title));
            var above = new List<AutomationPeer>();
            for (AutomationPeer? peer = ControlAutomationPeer.CreatePeerForElement(title!); peer is not null; peer = peer.GetParent())
            {
                above.Add(peer);
            }

            CollectionAssert.Contains(above, item);
            CollectionAssert.Contains(above, ListOf(shelf));
            Assert.AreSame(ControlAutomationPeer.CreatePeerForElement(board.Window), above[^1], "The way up ends at the window.");
        });
    }

    // A filter changes the list once, however many cards it takes out; the
    // cards that stay are the same items at their new places. A shelf hidden
    // while the filter goes says its cards when it is shown again.
    [TestMethod]
    public void AFilterTellsTheListOnceAndTheCardsKeepTheirItems()
    {
        using DiskLibrarySession session = Open(root => LargeLibraryFixture.Create(root, 160));
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            ShelfView shelf = board.Shelf("PipelineShelf");
            ShelfViewModel model = board.Board.Shelves[0];
            CardItemAutomationPeer[] before = ItemsOf(shelf);
            foreach (CardItemAutomationPeer item in before)
            {
                _ = item.GetChildren();
            }

            int told = 0;
            ListOf(shelf).ChildrenChanged += (_, _) => told++;
            ChipViewModel chip = board.Board.Chips.First(entry => entry.Count > 0);
            board.Board.ToggleChipCommand.Execute(chip);
            CollectionAssert.AreEqual(model.Cards.ToArray(), ItemsOf(shelf).Select(item => item.Card).ToArray(), "The list is right as soon as the cards are.");
            Dispatcher.UIThread.RunJobs();

            CardItemAutomationPeer[] after = ItemsOf(shelf);
            Assert.AreEqual(1, told);
            Assert.IsLessThan(before.Length, after.Length);
            Assert.IsTrue(after.All(item => before.Contains(item)), "The cards that stay are the same items.");
            CollectionAssert.AreEqual(Enumerable.Range(1, after.Length).ToArray(), after.Select(item => item.PositionInSet).ToArray());
            AssertDrawnCardsAreInTheirItems(shelf);

            // Hidden, filtered, shown again.
            board.Board.SelectedShelfIndex = 1;
            Dispatcher.UIThread.RunJobs();
            board.Board.ToggleChipCommand.Execute(chip);
            Dispatcher.UIThread.RunJobs();
            board.Board.SelectedShelfIndex = 0;
            Dispatcher.UIThread.RunJobs();
            CollectionAssert.AreEqual(before, ItemsOf(shelf));
            AssertDrawnCardsAreInTheirItems(shelf);
        });
    }

    // #442: a press on a chip was silent. The Board's one live text is always
    // there, draws nothing, is offered to no reader while it is empty, and
    // tells of each press once.
    [TestMethod]
    public void AChipPressIsToldOnceThroughALiveText()
    {
        using DiskLibrarySession session = Open(root => LargeLibraryFixture.WriteExample(root));
        List<string> found = Headless.Run(() =>
        {
            var lines = new List<string>();
            using BoardWindow board = BoardWindow.Show(session);
            SpokenText text = board.Find<SpokenText>("FilterAnnouncement");
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(text);
            peer.PropertyChanged += (_, e) =>
            {
                if (e.Property == AutomationElementIdentifiers.NameProperty)
                {
                    lines.Add("told: " + e.NewValue);
                }
            };
            lines.Add($"{peer.GetAutomationControlType()} {peer.GetLiveSetting()} element {peer.IsControlElement()} drawn {text.Opacity} on {text.Bounds.Width} by {text.Bounds.Height}");
            Button chip = board.Chip(AttentionFilter.RevisionDueSoon);
            board.Click(chip);
            BoardWindow.WaitFor(() => lines.Count == 2, TimeSpan.FromSeconds(20));
            lines.Add($"{peer.GetAutomationControlType()} element {peer.IsControlElement()}, chip \"{AutomationProperties.GetName(chip)}\" \"{AutomationProperties.GetHelpText(chip)}\"");
            board.Click(chip);
            BoardWindow.WaitFor(() => lines.Count == 4, TimeSpan.FromSeconds(20));
            lines.Add($"chip \"{AutomationProperties.GetName(chip)}\" \"{AutomationProperties.GetHelpText(chip)}\"");
            return lines;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "None Polite element False drawn 0 on 1 by 1",
                "told: Filter applied: 1 revision due soon. Pipeline 1 of 5, Published 0 of 1, File Drawer 0 of 1.",
                "Text element True, chip \"1 revision due soon\" \"Filter applied. Press to clear it.\"",
                "told: Filter cleared. Pipeline 5, Published 1, File Drawer 1.",
                "chip \"1 revision due soon\" \"Filter the board\"",
            },
            found,
            string.Join(Environment.NewLine, found));
    }

    // The stage and sort lists, opened by the keyboard: every item has its
    // text as its name, the item chosen has the keyboard and says it is the
    // chosen one, Down moves to the next, Esc gives the keyboard back.
    [TestMethod]
    [DataRow("StageFilter", "Filter by stage", DisplayName = "TheOpenStageListIsReadItemByItem")]
    [DataRow("BoardSort", "Sort the board", DisplayName = "TheOpenSortListIsReadItemByItem")]
    public void AnOpenBoxIsReadItemByItem(string name, string said)
    {
        using DiskLibrarySession session = Open(root => LargeLibraryFixture.WriteExample(root));
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            ComboBox box = board.Find<ComboBox>(name);
            string[] texts = name == "StageFilter"
                ? [.. board.Board.StageOptions.Select(option => option.Text)]
                : [.. board.Board.SortOptions];
            Assert.AreEqual(said, ControlAutomationPeer.CreatePeerForElement(box).GetName());
            Assert.IsGreaterThan(2, texts.Length);

            box.Focus(NavigationMethod.Tab);
            board.Press(Key.Down, RawInputModifiers.Alt);
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(box.IsDropDownOpen);

            ComboBoxItem[] items = [.. Enumerable.Range(0, box.ItemCount).Select(index => box.ContainerFromIndex(index)).OfType<ComboBoxItem>()];
            CollectionAssert.AreEqual(texts, items.Select(item => ControlAutomationPeer.CreatePeerForElement(item).GetName()).ToArray());
            CollectionAssert.AreEqual(
                items.Select((_, index) => index == 0).ToArray(),
                items.Select(item => ControlAutomationPeer.CreatePeerForElement(item).GetProvider<ISelectionItemProvider>()?.IsSelected == true).ToArray(),
                "The item chosen says so.");
            Assert.AreSame(items[0], board.Focused(), "The chosen item has the keyboard as the list opens.");
            Assert.IsTrue(ControlAutomationPeer.CreatePeerForElement(items[0]).HasKeyboardFocus());

            board.Press(Key.Down);
            Assert.AreSame(items[1], board.Focused(), "Down goes to the next item.");
            board.Press(Key.Escape);
            Assert.IsFalse(box.IsDropDownOpen);
            Assert.AreSame(box, board.Focused(), "Esc gives the keyboard back to the box.");
        });
    }

    // Each card view on the shelf is in the item of its own card, and an
    // item with a view holds no other card's.
    private static void AssertDrawnCardsAreInTheirItems(ShelfView shelf)
    {
        IReadOnlyList<CardView> views = shelf.CardViews();
        Assert.IsNotEmpty(views);
        foreach (CardView view in views)
        {
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(view);
            var item = (CardItemAutomationPeer)peer.GetParent()!;
            Assert.AreSame(view.DataContext, item.Card);
            Assert.AreSame(peer, item.GetChildren().Single());
        }
    }

    private static AutomationPeer ListOf(ShelfView shelf) =>
        ControlAutomationPeer.CreatePeerForElement(shelf.FindControl<CardRowList>("Rows")!);

    private static CardItemAutomationPeer[] ItemsOf(ShelfView shelf) => [.. ListOf(shelf).GetChildren().Cast<CardItemAutomationPeer>()];

    private static AutomationPeer? Find(AutomationPeer peer, string id)
    {
        if (peer.GetAutomationId() == id)
        {
            return peer;
        }

        return peer.GetChildren().Select(child => Find(child, id)).FirstOrDefault(found => found is not null);
    }

    private DiskLibrarySession Open(Action<string> write)
    {
        write(_root);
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
