using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Modal.DeleteManuscript;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Board.CardActions;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Board;

// A card's menus act (#423, build 8; board design BD1, BD9a and BD9b): each
// item names its action; Open and View Route run the card's own commands;
// Delete... asks the typed-word window and removes the card's own record
// through the session, which writes first; the writing items are off, with
// the read-only rule's line, on a library that cannot be saved and while
// library work runs, a page save among it; the menu key and Shift+F10 open ⋯'s
// menu below ⋯, the menu takes the keyboard, and Esc gives it back (#442).
// View-model tests run over a library in memory; the disk tests over a
// library written to a folder of the test's own; the view tests headless,
// over the example in such a folder.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class CardMenuTests : StorageCheckedTests
{
    private const string Sleep = "Example: sleep and memory consolidation in older adults";

    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-CardMenu-" + Guid.NewGuid().ToString("N"));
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

    // ---- The items and their actions (BD1) ----

    // Today's items by shelf (Form1.vb BuildCardMenu, :3488-3549), each with
    // the action it runs, Delete... in the danger colour, and no item for the
    // line between groups.
    [TestMethod]
    public void EveryCardMenuItemNamesItsAction()
    {
        var harness = new BoardHarness(
        [
            Papers.Paper("On the Pipeline"),
            Papers.Paper("Published", PaperStage.Published, ManuscriptLocation.Published),
            Papers.Paper("In the drawer", location: ManuscriptLocation.FileDrawer),
        ]);

        static string Describe(CardViewModel card) => string.Join(" / ", card.MenuItems.Select(item =>
            item.IsSeparator ? "-" : $"{item.Header} {item.Action}{(item.IsDanger ? " danger" : string.Empty)}"));

        Assert.AreEqual("Open Open / View Route ViewRoute / - / Move to File Drawer... MoveToFileDrawer / - / Delete... Delete danger", Describe(harness.Card("On the Pipeline")));
        Assert.AreEqual("Open Open / View Route ViewRoute / - / Delete... Delete danger", Describe(harness.Card("Published")));
        Assert.AreEqual("Open Open / View Route ViewRoute / - / Restore to Pipeline RestoreToPipeline / - / Delete... Delete danger", Describe(harness.Card("In the drawer")));
        Assert.IsTrue(harness.Card("On the Pipeline").MenuItems.Where(item => item.IsSeparator).All(item => item.Action is null), "A line between groups runs nothing.");
    }

    // Open and View Route from the menu run what the title and the route link
    // run: OpenRequested and the manuscript's page, and its Route section
    // (shell design B10), on a read-only library too, since they write nothing.
    [TestMethod]
    public async Task EveryCardMenuItemDoesWhatItSays()
    {
        Manuscript paper = Papers.Paper("Opened from its menu");
        var harness = new BoardHarness([paper]);
        var log = new NoticeLog();
        var navigator = new Navigator(StandInPages.Catalog(), harness.Session, log, harness.Posts, harness.Debouncer);
        harness.Board.Interactions = log;
        harness.Board.Navigator = navigator;
        var opened = new List<string>();
        harness.Board.OpenRequested += (_, card) => opened.Add(card.Title);
        CardViewModel card = harness.Card("Opened from its menu");
        Assert.IsTrue(harness.Session.IsReadOnly, "The library in memory is read-only.");

        Assert.IsTrue(card.CanAct(CardAction.Open), card.OffReason(CardAction.Open));
        await card.ActAsync(CardAction.Open);
        Assert.AreEqual(PageKey.Manuscript, navigator.Current?.Page, "Open showed the manuscript page.");
        Assert.AreEqual(paper.Id, navigator.Current?.ManuscriptId);
        Assert.IsNull(navigator.Current?.Section, "Open asks for no section.");
        CollectionAssert.AreEqual(new[] { "Opened from its menu" }, opened, "Open raised OpenRequested once.");

        Assert.IsTrue(card.CanAct(CardAction.ViewRoute), card.OffReason(CardAction.ViewRoute));
        await card.ActAsync(CardAction.ViewRoute);
        Assert.AreEqual(PageKey.Manuscript, navigator.Current?.Page, "View Route showed the manuscript page.");
        Assert.AreEqual(BoardViewModel.RouteSection, navigator.Current?.Section, "View Route asks for the Route section.");
        Assert.HasCount(1, opened, "View Route is not an open.");
        Assert.IsEmpty(log.Notices, "Neither gave a notice.");
    }

    // The writing items are off on a library that cannot be saved, and while
    // library work runs, each with the read-only rule's line (LibraryWrites);
    // Move and Restore (FILING) are on, as Delete is, on a library that may
    // be written: the example, and a person's own since 1.1.0-preview.1.
    // Open and View Route are off only while library work runs (the
    // navigator refuses every move then).
    [TestMethod]
    [DataRow("example", false, false, "", "", "")]
    [DataRow("snapshot", true, false, "", LibraryWrites.ReadOnlyLine, LibraryWrites.ReadOnlyLine)]
    [DataRow("own", false, false, "", "", "")]
    [DataRow("example busy", false, true, LibrarySaveReport.SavingText, LibrarySaveReport.SavingText, LibrarySaveReport.SavingText)]
    [DataRow("own busy", false, true, LibrarySaveReport.SavingText, LibrarySaveReport.SavingText, LibrarySaveReport.SavingText)]
    [DataRow("snapshot busy", true, true, LibrarySaveReport.SavingText, LibraryWrites.ReadOnlyLine, LibraryWrites.ReadOnlyLine)]
    public void WritingItemsStayOffWithTheirReason(string library, bool readOnly, bool working, string open, string delete, string filing)
    {
        var harness = new BoardHarness(
        [
            Papers.Paper("On the Pipeline"),
            Papers.Paper("In the drawer", location: ManuscriptLocation.FileDrawer),
        ]);
        harness.Session.Kind = library.StartsWith("own", StringComparison.Ordinal) ? LibraryKind.Own
            : library.StartsWith("snapshot", StringComparison.Ordinal) ? LibraryKind.Snapshot
            : LibraryKind.Example;
        harness.Session.IsReadOnly = readOnly;
        CardViewModel pipeline = harness.Card("On the Pipeline");
        CardViewModel drawer = harness.Card("In the drawer");
        harness.Session.IsWorking = working;

        Assert.AreEqual(open, pipeline.OffReason(CardAction.Open), "Open");
        Assert.AreEqual(open, pipeline.OffReason(CardAction.ViewRoute), "View Route");
        Assert.AreEqual(delete, pipeline.OffReason(CardAction.Delete), "Delete...");
        Assert.AreEqual(filing, pipeline.OffReason(CardAction.MoveToFileDrawer), "Move to File Drawer...");
        Assert.AreEqual(filing, drawer.OffReason(CardAction.RestoreToPipeline), "Restore to Pipeline");
        Assert.AreEqual(delete.Length == 0, pipeline.CanAct(CardAction.Delete));
        Assert.AreEqual(filing.Length == 0, pipeline.CanAct(CardAction.MoveToFileDrawer), "Move to File Drawer...");
        Assert.AreEqual(filing.Length == 0, drawer.CanAct(CardAction.RestoreToPipeline), "Restore to Pipeline");
    }

    // ---- Delete (BD9a, BD9b) ----

    // With no window, the typed-word window answers as its Cancel does: the
    // session is asked nothing, the record stays, nothing is said.
    [TestMethod]
    public async Task ACancelledDeleteChangesNothing()
    {
        Manuscript paper = Papers.Paper("Kept");
        var harness = new BoardHarness([paper]);
        harness.Session.IsReadOnly = false;
        var log = new NoticeLog();
        harness.Board.Interactions = log;

        Assert.IsFalse(await harness.Board.DeleteCardAsync(harness.Card("Kept")), "A delete with no window went on.");
        Assert.IsEmpty(harness.Session.DeletesAsked, "The session was asked to delete.");
        CollectionAssert.AreEqual(new[] { paper }, harness.Session.Library);
        Assert.IsEmpty(log.Notices);

        var dialogs = new ScriptedDialogs(confirm: false);
        harness.Board.Interactions = new DialogLog(log, dialogs);
        Assert.IsFalse(await harness.Board.DeleteCardAsync(harness.Card("Kept")), "A cancelled delete went on.");
        CollectionAssert.AreEqual(new[] { "Kept" }, dialogs.Asked, "The window was asked with the record's title.");
        Assert.IsEmpty(harness.Session.DeletesAsked, "A cancelled delete asked the session.");
        Assert.IsEmpty(log.Notices);
    }

    // On the window's yes the card's own record goes (today's line, with the
    // save's warning after a space: Form1.vb:3770-3775, 3924-3941), and the
    // Board renders without it.
    [TestMethod]
    public async Task ADeleteThatSavedRemovesTheCardAndSaysSo()
    {
        Manuscript paper = Papers.Paper("Removed");
        var harness = new BoardHarness([paper, Papers.Paper("Stays")]);
        harness.Session.IsReadOnly = false;
        harness.Session.DeleteAnswer = ManuscriptSaveResult.SavedWith("A folder was in use.");
        var log = new NoticeLog();
        harness.Board.Interactions = new DialogLog(log, new ScriptedDialogs(confirm: true));

        Assert.IsTrue(await harness.Board.DeleteCardAsync(harness.Card("Removed")));

        Assert.AreSame(paper, harness.Session.DeletesAsked.Single(), "The card's own record was asked for.");
        CollectionAssert.AreEqual(new[] { "Deleted \"Removed\". A folder was in use." }, log.Notices);
        CollectionAssert.AreEqual(new[] { "Stays" }, BoardHarness.Titles(harness.Pipeline), "The card left the Board.");
    }

    // A failed write keeps the record and the card, and the status line says
    // why in the window's failure words (LibrarySaveReport.CouldNotSave).
    [TestMethod]
    public async Task AFailedDeleteKeepsTheCardAndSaysWhy()
    {
        Manuscript paper = Papers.Paper("Not removed");
        var harness = new BoardHarness([paper]);
        harness.Session.IsReadOnly = false;
        harness.Session.DeleteAnswer = ManuscriptSaveResult.Failed("The disk is full.", authorLibraryWritten: false);
        var log = new NoticeLog();
        harness.Board.Interactions = new DialogLog(log, new ScriptedDialogs(confirm: true));

        Assert.IsFalse(await harness.Board.DeleteCardAsync(harness.Card("Not removed")));

        CollectionAssert.AreEqual(new[] { "PaperRoute could not save your data: The disk is full." }, log.Notices);
        CollectionAssert.AreEqual(new[] { paper }, harness.Session.Library, "A failed delete removed the record.");
        CollectionAssert.AreEqual(new[] { "Not removed" }, BoardHarness.Titles(harness.Pipeline));
    }

    // The rule is read again when the action runs, and again after the
    // window: an action on a library that became read-only, or busy while the
    // window was open, asks nothing more and writes nothing; the second says
    // why. A card whose record the library no longer holds says so.
    [TestMethod]
    public async Task DeleteIsCheckedAgainWhenItRuns()
    {
        Manuscript paper = Papers.Paper("Checked");
        var harness = new BoardHarness([paper]);
        harness.Session.IsReadOnly = false;
        var log = new NoticeLog();
        var dialogs = new ScriptedDialogs(confirm: true);
        harness.Board.Interactions = new DialogLog(log, dialogs);
        CardViewModel card = harness.Card("Checked");

        harness.Session.IsReadOnly = true;
        await card.ActAsync(CardAction.Delete);
        Assert.IsEmpty(dialogs.Asked, "An off item asked the window.");

        harness.Session.IsReadOnly = false;
        dialogs.WhileAsked = () => harness.Session.IsWorking = true;
        Assert.IsFalse(await harness.Board.DeleteCardAsync(card));
        Assert.IsEmpty(harness.Session.DeletesAsked, "A delete went on while library work ran.");
        CollectionAssert.AreEqual(new[] { LibrarySaveReport.SavingText }, log.Notices);

        harness.Session.IsWorking = false;
        dialogs.WhileAsked = null;
        harness.Session.Library.Clear();
        log.Notices.Clear();
        Assert.IsFalse(await harness.Board.DeleteCardAsync(card));
        CollectionAssert.AreEqual(new[] { BoardViewModel.NoLongerInLibrary }, log.Notices);
        Assert.HasCount(1, dialogs.Asked, "A record the library lacks asked the window.");
    }

    // DeleteManuscriptForm.vb:137-152: Delete Manuscript is on only while the
    // text, trimmed, is DELETE, compared ordinally; off it says how to turn it on.
    [TestMethod]
    [DataRow("DELETE", true)]
    [DataRow(" DELETE ", true)]
    [DataRow("delete", false)]
    [DataRow("DELET", false)]
    [DataRow("DELETE.", false)]
    [DataRow("", false)]
    public void DeleteIsEnabledOnlyByTheTypedWord(string typed, bool on)
    {
        var model = new DeleteManuscriptViewModel("A title") { TypedText = typed };

        Assert.AreEqual(on, model.CanDelete);
        Assert.AreEqual(on ? string.Empty : "Type DELETE to enable.", model.DeleteHelp);
    }

    // Today's words (DeleteManuscriptForm.vb:40, 64, 74-77, 83, 99, 105), the
    // title as given (an empty one too), and the window's help text.
    [TestMethod]
    public void TheWindowSaysTodaysWords()
    {
        var model = new DeleteManuscriptViewModel("Sleep and memory");

        Assert.AreEqual("Delete Manuscript", model.Title);
        Assert.AreEqual("Permanently remove this manuscript?", model.Heading);
        Assert.AreEqual("'Sleep and memory' will be removed from PaperRoute, including its submission history, editorial decisions, notes, and file references.", model.Warning);
        Assert.AreEqual("Type DELETE to confirm:", model.Instruction);
        Assert.AreEqual("Delete Manuscript", DeleteManuscriptViewModel.DeleteText);
        Assert.AreEqual("Cancel", DeleteManuscriptViewModel.CancelText);
        Assert.AreEqual(model.Heading + Environment.NewLine + model.Warning, model.Description);
        StringAssert.StartsWith(new DeleteManuscriptViewModel(string.Empty).Warning, "'' will be removed", StringComparison.Ordinal);
    }

    // M2: a library with two records of one Id. Delete... on the second card
    // writes the library without that record only: after a reload the first
    // record is there, unchanged, and so is the third.
    [TestMethod]
    public async Task DeleteRemovesOnlyTheChosenOfTwoRecordsThatShareAnId()
    {
        Manuscript first = Papers.Paper("First of the Id");
        Manuscript second = Papers.Paper("Second of the Id");
        second.Id = first.Id;
        Manuscript third = Papers.Paper("Another manuscript");
        WriteLibrary(first, second, third);
        using DiskLibrarySession session = await LoadedSession();
        string before = RecordText(session.Manuscripts[0]);
        var board = new BoardViewModel(session, new ManualDebouncer(), new QueuedUiDispatcher());
        var log = new NoticeLog();
        board.Interactions = new DialogLog(log, new ScriptedDialogs(confirm: true));
        board.Render();
        CardViewModel chosen = board.Shelves[0].Cards.Single(card => card.Title == "Second of the Id");
        Assert.AreEqual(1, chosen.Occurrence, "The second record of the Id has the second slot.");

        Assert.IsTrue(await board.DeleteCardAsync(chosen), string.Join(" | ", log.Notices));

        CollectionAssert.AreEqual(new[] { "Deleted \"Second of the Id\"." }, log.Notices);
        CollectionAssert.AreEqual(new[] { "First of the Id", "Another manuscript" }, session.Manuscripts.Select(item => item.Title).ToArray(), "Memory holds the other two.");
        using DiskLibrarySession reread = await LoadedSession();
        CollectionAssert.AreEqual(new[] { "First of the Id", "Another manuscript" }, reread.Manuscripts.Select(item => item.Title).ToArray(), "The file holds the other two.");
        Assert.AreEqual(first.Id, reread.Manuscripts[0].Id);
        Assert.AreEqual(before, RecordText(reread.Manuscripts[0]), "The first record of the Id changed.");
    }

    // S6: a page save is library work. While one runs (held on its worker),
    // the Board's writing items are off with the busy line, Open and View
    // Route too, a Delete asks nothing, and the session refuses one; the
    // Board is told as the work starts and as it ends, and Delete is on again.
    [TestMethod]
    public async Task BoardWritesAreOffWhileAPageSaveRuns()
    {
        WriteLibrary(Papers.Paper("Saved on its page"), Papers.Paper("On the Board"));
        using DiskLibrarySession session = await LoadedSession();
        var board = new BoardViewModel(session, new ManualDebouncer(), new QueuedUiDispatcher());
        var dialogs = new ScriptedDialogs(confirm: true);
        board.Interactions = new DialogLog(new NoticeLog(), dialogs);
        board.Render();
        CardViewModel card = board.Shelves[0].Cards.Single(item => item.Title == "On the Board");
        Assert.IsTrue(card.CanAct(CardAction.Delete), card.OffReason(CardAction.Delete));
        int told = 0;
        card.ActionsChanged += (_, _) => told++;

        Manuscript saved = session.Manuscripts[0];
        Manuscript candidate = ManuscriptCloneService.CloneManuscript(saved);
        candidate.Title = "Saved while the Board waited";
        Task<ManuscriptSaveResult> save;
        using (var held = new LibrarySaveTests.HeldWork(session))
        {
            save = session.SaveManuscriptAsync(candidate, new LibraryChanges(), CancellationToken.None);
            held.WaitUntilHeld();

            Assert.IsTrue(session.IsWorking, "The page save is library work.");
            Assert.AreEqual(1, told, "The Board's items were told as the page save began.");
            foreach (CardAction action in new[] { CardAction.Open, CardAction.ViewRoute, CardAction.Delete, CardAction.MoveToFileDrawer })
            {
                Assert.AreEqual(LibrarySaveReport.SavingText, card.OffReason(action), $"{action} while a page save runs.");
            }

            Assert.IsFalse(await board.DeleteCardAsync(card), "A delete went on while a page save ran.");
            Assert.IsEmpty(dialogs.Asked, "The window was asked while a page save ran.");
            Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await session.DeleteManuscriptRecordAsync(card.Manuscript, CancellationToken.None)).Outcome,
                "The session did not refuse a delete while a page save ran.");
            held.Release();
            Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await save).Outcome);
        }

        Assert.AreEqual(2, told, "The Board's items were told as the page save ended.");
        CardViewModel after = board.Shelves[0].Cards.Single(item => item.Title == "On the Board");
        Assert.IsTrue(after.CanAct(CardAction.Delete), "Delete... is on again once the page save has ended.");
        Assert.HasCount(2, session.Manuscripts, "Nothing was deleted.");
    }

    // A record the library no longer holds is refused by the session, writing
    // nothing; a read-only kind refuses every delete.
    [TestMethod]
    public async Task TheSessionRefusesARecordItDoesNotHold()
    {
        WriteLibrary(Papers.Paper("Held"));
        using DiskLibrarySession session = await LoadedSession();
        Manuscript stranger = Papers.Paper("Held");
        stranger.Id = session.Manuscripts[0].Id;
        int events = 0;
        session.StateChanged += (_, _) => events++;

        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await session.DeleteManuscriptRecordAsync(stranger, CancellationToken.None)).Outcome,
            "A record with the Id but not the library's own was deleted.");
        Assert.HasCount(1, session.Manuscripts);
        Assert.AreEqual(0, events, "A refused delete raised an event.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await ((ILibrarySession)new MemorySession([], Papers.Today) { IsReadOnly = true })
            .DeleteManuscriptRecordAsync(stranger, CancellationToken.None)).Outcome);
    }

    // ---- The menus in the window (BD1) ----

    // The menu key (on its release) and Shift+F10 on any part of a card open
    // ⋯'s menu below ⋯, never the right-click menu, and the menu takes the
    // keyboard on its first item.
    [TestMethod]
    [DataRow("Title", "Context Menu")]
    [DataRow("More", "Context Menu")]
    [DataRow("ViewRoute", "Context Menu")]
    [DataRow("Title", "Shift+F10")]
    [DataRow("More", "Shift+F10")]
    [DataRow("ViewRoute", "Shift+F10")]
    public void TheMenuKeyOpensTheMoreMenuBelowIt(string part, string chord)
    {
        using DiskLibrarySession session = OpenExample();

        (bool open, bool rightClick, bool below, string focused) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            CardView card = board.Card("PipelineShelf", Sleep);
            card.Part<Button>(part).Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            Keyboard.Chord(board.Window, chord);
            Dispatcher.UIThread.RunJobs();
            var result = (card.MoreMenu.IsOpen, card.RightClickMenu.IsOpen, ReferenceEquals(card.MoreMenu.Target, card.Part<Button>("More")), NameOf(board.Focused()));
            card.MoreMenu.Hide();
            Dispatcher.UIThread.RunJobs();
            return result;
        });

        Assert.IsTrue(open, $"{chord} on {part} did not open the More menu.");
        Assert.IsFalse(rightClick, $"{chord} on {part} opened the right-click menu.");
        Assert.IsTrue(below, "The menu is placed at More.");
        Assert.AreEqual("MenuItem Open", focused, "The menu took the keyboard on its first item.");
    }

    // #442: Enter on ⋯ opens the menu, the keyboard goes into it, Esc closes
    // it and the keyboard is on ⋯ again; the same from the menu key on the
    // title gives the keyboard back to the title. An item off says why, as
    // its tooltip and help text; Open from the menu opens the page.
    [TestMethod]
    public void TheMenuTakesTheKeyboardAndEscGivesItBack()
    {
        using DiskLibrarySession session = OpenExample();

        List<string> rows = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session);
            CardView card = board.Card("PipelineShelf", Sleep);
            Button more = card.Part<Button>("More");
            Button title = card.Part<Button>("Title");

            more.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            board.Press(Key.Enter);
            found.Add($"Enter on More: open {card.MoreMenu.IsOpen}, keyboard on {NameOf(board.Focused())}");
            board.Press(Key.Down);
            found.Add($"Down: keyboard on {NameOf(board.Focused())}");
            board.Press(Key.Up);
            found.Add($"Up: keyboard on {NameOf(board.Focused())}");
            board.Press(Key.Escape);
            found.Add($"Esc: open {card.MoreMenu.IsOpen}, keyboard on {NameOf(board.Focused())}");

            title.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            board.Press(Key.Apps);
            found.Add($"Menu key on the title: open {card.MoreMenu.IsOpen}, keyboard on {NameOf(board.Focused())}");
            MenuItem move = card.MoreMenu.Items.OfType<MenuItem>().Single(item => (string?)item.Header == "Move to File Drawer...");
            found.Add($"Move: on {move.IsEnabled}, tip \"{ToolTip.GetTip(move)}\", help \"{AutomationProperties.GetHelpText(move)}\"");
            board.Press(Key.Escape);
            found.Add($"Esc: open {card.MoreMenu.IsOpen}, keyboard on {NameOf(board.Focused())}");

            more.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            board.Press(Key.Enter);
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => board.Shell.Navigator.Current?.Page == PageKey.Manuscript, s_limit), "Open did not show the manuscript page.");
            found.Add($"Enter on Open: menu open {card.MoreMenu.IsOpen}, page {board.Shell.Navigator.Current?.Page}");
            return found;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "Enter on More: open True, keyboard on MenuItem Open",
                "Down: keyboard on MenuItem View Route",
                "Up: keyboard on MenuItem Open",
                "Esc: open False, keyboard on More",
                "Menu key on the title: open True, keyboard on MenuItem Open",
                "Move: on True, tip \"\", help \"\"",
                "Esc: open False, keyboard on Title",
                "Enter on Open: menu open False, page Manuscript",
            },
            rows,
            string.Join(Environment.NewLine, rows));
    }

    // An item's action that fails is not dropped: its fault reaches the
    // dispatcher, where the app's error report hears it, as a command's does.
    [TestMethod]
    public void AnItemsFaultReachesTheDispatcher()
    {
        using DiskLibrarySession session = OpenExample();

        List<string> heard = Headless.Run(() =>
        {
            var found = new List<string>();
            void Hear(object? sender, DispatcherUnhandledExceptionEventArgs e)
            {
                found.Add(e.Exception.GetType().Name + ": " + e.Exception.Message);
                e.Handled = true;
            }

            Dispatcher.UIThread.UnhandledException += Hear;
            try
            {
                using BoardWindow board = BoardWindow.Show(session);
                board.Board.OpenRequested += (_, _) => throw new InvalidOperationException("The open failed.");
                CardView card = board.Card("PipelineShelf", Sleep);
                card.OpenMoreMenu();
                Dispatcher.UIThread.RunJobs();
                MenuItem open = card.MoreMenu.Items.OfType<MenuItem>().Single(item => (string?)item.Header == "Open");
                open.Focus(NavigationMethod.Directional);
                board.Press(Key.Enter);
                Dispatcher.UIThread.RunJobs();
            }
            finally
            {
                Dispatcher.UIThread.UnhandledException -= Hear;
            }

            return found;
        });

        CollectionAssert.AreEqual(new[] { "InvalidOperationException: The open failed." }, heard, string.Join(Environment.NewLine, heard));
    }

    // Delete... from a card on the example: the typed-word window opens owned
    // by the main window with the box focused; "delete" leaves Delete
    // Manuscript off and Enter presses nothing; DELETE turns it on; it deletes
    // the card's record, the status line says so, and the card leaves.
    [TestMethod]
    public void DeleteFromACardRemovesItAfterTheTypedWord()
    {
        using DiskLibrarySession session = OpenExample();

        List<string> rows = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session);
            CardView card = board.Card("PipelineShelf", Sleep);
            card.OpenMoreMenu();
            Dispatcher.UIThread.RunJobs();
            MenuItem delete = card.MoreMenu.Items.OfType<MenuItem>().Single(item => (string?)item.Header == "Delete...");
            found.Add($"Delete...: on {delete.IsEnabled}");
            delete.Focus(NavigationMethod.Directional);
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => board.Window.OwnedWindows.OfType<DeleteManuscriptWindow>().Any(), s_limit), "The typed-word window did not open.");
            DeleteManuscriptWindow window = board.Window.OwnedWindows.OfType<DeleteManuscriptWindow>().Single();
            Dispatcher.UIThread.RunJobs();
            Button confirm = Part<Button>(window, "Delete");
            found.Add($"Window: \"{window.Title}\", keyboard on {NameOf(FocusWalk.Focused(window))}, Delete Manuscript on {confirm.IsEffectivelyEnabled}");
            Keyboard.Type(window, "delete");
            Keyboard.Press(window, Key.Enter);
            found.Add($"\"delete\" and Enter: open {window.IsVisible}, Delete Manuscript on {confirm.IsEffectivelyEnabled}");
            Part<TextBox>(window, "Confirm").Text = string.Empty;
            Keyboard.Type(window, "DELETE");
            found.Add($"\"DELETE\": Delete Manuscript on {confirm.IsEffectivelyEnabled}");
            confirm.Focus(NavigationMethod.Tab);
            PressIn(window, Key.Enter, PhysicalKey.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !board.Board.Shelves[0].Cards.Any(item => item.Title == Sleep), s_limit), "The card did not leave.");
            found.Add($"Deleted: window open {window.IsVisible}, notice \"{board.Shell.Notice}\"");
            return found;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "Delete...: on True",
                "Window: \"Delete Manuscript\", keyboard on TextBox Confirm, Delete Manuscript on False",
                "\"delete\" and Enter: open True, Delete Manuscript on False",
                "\"DELETE\": Delete Manuscript on True",
                $"Deleted: window open False, notice \"Deleted \"{Sleep}\".\"",
            },
            rows,
            string.Join(Environment.NewLine, rows));
        Assert.IsFalse(session.Manuscripts.Any(item => item.Title == Sleep), "The record is still in the library.");
    }

    // Esc in the box, and Cancel, answer no, and the keyboard is back where
    // it was in the window that owns it.
    [TestMethod]
    public void ACancelledDeleteChangesNothingAndGivesTheKeyboardBack()
    {
        List<string> rows = Headless.Run(() =>
        {
            var found = new List<string>();
            var opener = new Button { Name = "Opener", Content = "Open" };
            var owner = new Window { Content = opener, Width = 600, Height = 400 };
            owner.Show();
            opener.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            foreach (string how in new[] { "Esc", "Cancel" })
            {
                Task<bool> answer = DeleteManuscriptWindow.ConfirmAsync(owner, "Kept");
                Dispatcher.UIThread.RunJobs();
                DeleteManuscriptWindow window = owner.OwnedWindows.OfType<DeleteManuscriptWindow>().Single();
                Keyboard.Type(window, "DELETE");
                if (how == "Esc")
                {
                    PressIn(window, Key.Escape, PhysicalKey.Escape);
                }
                else
                {
                    Part<Button>(window, "Cancel").Focus(NavigationMethod.Tab);
                    PressIn(window, Key.Enter, PhysicalKey.Enter);
                }

                Assert.IsTrue(BoardWindow.WaitFor(() => answer.IsCompleted, s_limit), $"{how} did not close the window.");
                found.Add($"{how}: answer {answer.Result}, keyboard on {NameOf(FocusWalk.Focused(owner))}");
            }

            owner.Close();
            return found;
        });

        CollectionAssert.AreEqual(new[] { "Esc: answer False, keyboard on Button Opener", "Cancel: answer False, keyboard on Button Opener" }, rows, string.Join(Environment.NewLine, rows));
    }

    // What a screen reader meets in the window, held to a checked-in text
    // (AccessibilityTreeTests' form): the tree as shown, then the Tab order.
    [TestMethod]
    public void TheDeleteWindowsTreeIsUnchanged()
    {
        string text = Headless.Run(() =>
        {
            var window = new DeleteManuscriptWindow(new DeleteManuscriptViewModel(DeleteManuscriptSurfaces.Title));
            window.Show();
            Dispatcher.UIThread.RunJobs();
            string described = Describe(window, 10);
            window.Close();
            return described;
        });

        AccessibilityTreeTests.Compare("delete-manuscript-tree", text);
    }

    // The window as it opens and with the word typed, in Light and in Dark,
    // over the main window that owns it.
    [TestMethod]
    public void TheDeleteWindowIsPicturedInLightAndDark()
    {
        foreach (ThemeCase theme in new[] { ThemeCase.Light, ThemeCase.Dark })
        {
            string[] paths = Headless.Run(() =>
            {
                theme.Apply(Application.Current!);
                var owner = new Window { Width = 900, Height = 600 };
                owner.Show();
                Task<bool> answer = DeleteManuscriptWindow.ConfirmAsync(owner, DeleteManuscriptSurfaces.Title);
                Dispatcher.UIThread.RunJobs();
                DeleteManuscriptWindow window = owner.OwnedWindows.OfType<DeleteManuscriptWindow>().Single();
                Easing.WaitUntilSteady(window);
                string empty = Pictures.Save(window, "delete-manuscript-" + theme.Name.ToLowerInvariant(), TestContext);
                Keyboard.Type(window, "DELETE");
                Easing.WaitUntilSteady(window);
                string typed = Pictures.Save(window, "delete-manuscript-typed-" + theme.Name.ToLowerInvariant(), TestContext);
                window.Close();
                Dispatcher.UIThread.RunJobs();
                Assert.IsTrue(answer.IsCompleted && !answer.Result, "Closing the window answers no.");
                owner.Close();
                return new[] { empty, typed };
            });

            foreach (string path in paths)
            {
                Assert.IsTrue(File.Exists(path), $"No picture at {path}.");
            }
        }
    }

    // The catalog's surface (Modal/DeleteManuscript) shows its main parts.
    [TestMethod]
    public void TheCatalogsDeleteWindowShowsItsParts()
    {
        string parts = Headless.Run(() =>
        {
            var window = new Window { Content = DeleteManuscriptSurfaces.View(), Width = DeleteManuscriptSurfaces.Width, Height = DeleteManuscriptSurfaces.Height };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            string found = string.Join(" | ", new[] { "Heading", "Warning", "Instruction" }.Select(name => Part<TextBlock>(window, name).Text)
                .Append(AutomationProperties.GetName(Part<TextBox>(window, "Confirm")))
                .Append($"{AutomationProperties.GetName(Part<Button>(window, "Delete"))} off {!Part<Button>(window, "Delete").IsEffectivelyEnabled}, help {AutomationProperties.GetHelpText(Part<Button>(window, "Delete"))}")
                .Append(AutomationProperties.GetName(Part<Button>(window, "Cancel"))));
            window.Close();
            return found;
        });

        Assert.AreEqual(
            "Permanently remove this manuscript? | '" + DeleteManuscriptSurfaces.Title + DeleteManuscriptViewModel.WarningEnd + " | Type DELETE to confirm: | Type DELETE to confirm: | Delete Manuscript off True, help Type DELETE to enable. | Cancel",
            parts);
    }

    // A key down and up in a window the key may close: Keyboard.Press would
    // send the release to the closed window, which headless refuses.
    private static void PressIn(Window window, Key key, PhysicalKey physical)
    {
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        window.KeyPress(key, RawInputModifiers.None, physical, null);
        if (!closed)
        {
            window.KeyRelease(key, RawInputModifiers.None, physical, null);
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static T Part<T>(Window window, string name)
        where T : Control =>
        window.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"The window has no {typeof(T).Name} named {name}.");

    private static string NameOf(object? focused) => focused switch
    {
        null => "(nothing)",
        MenuItem item => "MenuItem " + item.Header,
        TextBox { Name: { Length: > 0 } box } => "TextBox " + box,
        Button { Name: { Length: > 0 } name } when name is not ("Title" or "More" or "ViewRoute") => "Button " + name,
        Control { Name: { Length: > 0 } name } => name,
        _ => focused.GetType().Name,
    };

    private DiskLibrarySession OpenExample()
    {
        string root = Path.Combine(_root, "example");
        Directory.CreateDirectory(root);
        LargeLibraryFixture.WriteExample(root);
        var session = new DiskLibrarySession(Path.Combine(root, "data"), Path.Combine(root, "library"), root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.HasCount(7, session.Manuscripts);
        return session;
    }

    private void WriteLibrary(params Manuscript[] manuscripts)
    {
        string data = Path.Combine(_root, "data");
        string managed = Path.Combine(_root, "library");
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(managed);
        new AuthorLibraryRepository(data).Save(new AuthorLibraryData());
        new ManuscriptRepository(data, managed).Save([.. manuscripts]);
    }

    private async Task<DiskLibrarySession> LoadedSession()
    {
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, Papers.Today);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None), "The load was refused.");
        return session;
    }

    private static string RecordText(Manuscript manuscript) => System.Text.Json.JsonSerializer.Serialize(manuscript);

    // The tree and Tab order of a window, in AccessibilityTreeTests' form (as
    // StartupFailureWindowTests writes the Restore confirmation's).
    private static string Describe(Window window, int limit)
    {
        static string Clean(string? value) => (value ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\\', '/')
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

        var nodes = new List<(int Depth, AutomationPeer Peer, Control? Owner)>();
        Walk(ControlAutomationPeer.CreatePeerForElement(window), 0, nodes);
        IReadOnlyList<Control> stops = FocusWalk.Tab(window, limit);
        var places = new Dictionary<Control, int>(ReferenceEqualityComparer.Instance);
        for (int index = 0; index < stops.Count; index++)
        {
            places[stops[index]] = index + 1;
        }

        var text = new StringBuilder();
        text.Append("# tree\n");
        foreach ((int depth, AutomationPeer peer, Control? owner) in nodes)
        {
            bool tabStop = owner is not null && owner.Focusable && owner.IsTabStop;
            string place = owner is not null && places.TryGetValue(owner, out int at) ? at.ToString(CultureInfo.InvariantCulture) : "-";
            text.Append(new string(' ', depth * 2))
                .Append(peer.GetAutomationControlType())
                .Append(" | name=\"").Append(Clean(peer.GetName())).Append('"')
                .Append(" | help=\"").Append(Clean(peer.GetHelpText())).Append('"')
                .Append(" | id=\"").Append(Clean(peer.GetAutomationId())).Append('"')
                .Append(" | tabstop=").Append(tabStop ? "yes" : "no")
                .Append(" | tab=").Append(place)
                .Append('\n');
        }

        text.Append(CultureInfo.InvariantCulture, $"# tab order (up to {limit} stops)\n");
        for (int index = 0; index < stops.Count; index++)
        {
            Control stop = stops[index];
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(stop);
            text.Append(CultureInfo.InvariantCulture, $"{index + 1} | {stop.GetType().Name} | {peer.GetAutomationControlType()} | name=\"{Clean(peer.GetName())}\" | id=\"{Clean(peer.GetAutomationId())}\"\n");
        }

        return text.ToString();
    }

    private static void Walk(AutomationPeer peer, int depth, List<(int, AutomationPeer, Control?)> nodes)
    {
        bool shown = peer.IsControlElement();
        if (shown)
        {
            nodes.Add((depth, peer, (peer as ControlAutomationPeer)?.Owner));
        }

        foreach (AutomationPeer child in peer.GetChildren())
        {
            Walk(child, shown ? depth + 1 : depth, nodes);
        }
    }

    // The window's dialogs, scripted: the typed-word window's answer, the
    // titles it was asked with, and something to do while it is open.
    private sealed class ScriptedDialogs(bool confirm) : IWindowDialogs
    {
        public List<string> Asked { get; } = [];

        public Action? WhileAsked { get; set; }

        public Task<bool> ConfirmDeleteManuscriptAsync(string title)
        {
            Asked.Add(title);
            WhileAsked?.Invoke();
            return Task.FromResult(confirm);
        }
    }

    // A notice log whose window has the given dialogs.
    private sealed class DialogLog(NoticeLog log, IWindowDialogs dialogs) : IInteractions
    {
        public IWindowDialogs Dialogs => dialogs;

        public void Notice(string text) => log.Notice(text);

        public void Show(StandingNotice notice) => log.Show(notice);

        public void Withdraw(string key) => log.Withdraw(key);
    }
}

// Modal/DeleteManuscript in the target catalog: the window's content for a
// manuscript of the example, as it opens, at today's window size.
internal static class DeleteManuscriptSurfaces
{
    public const string Title = "Example: sleep and memory consolidation in older adults";

    // Today's 520 x 300 (DeleteManuscriptForm.vb:44).
    public const double Width = 520;
    public const double Height = 300;

    public static DeleteManuscriptView View() => new() { DataContext = new DeleteManuscriptViewModel(Title) };
}
