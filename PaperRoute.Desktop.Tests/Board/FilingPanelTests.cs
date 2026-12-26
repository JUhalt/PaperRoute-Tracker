using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Board.FilingPanel;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Board.CardActions;
using PaperRoute.ViewModels.Board.Filing;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Board;

// Move to File Drawer and Restore to Pipeline from a card (#423, build 8;
// board design BD5 and BD6), against today's Form1.vb MoveToFileDrawer
// (:3788-3864), RestoreToPipeline (:3867-3917) and MoveToFileDrawerForm.vb:
// the filing panel's words and keys, the write through the session and the
// save's report, the step taken back when the session refuses the save, the
// change kept when the save fails, the writing items off with the read-only
// rule's line on a library that cannot be written and while the library
// works, and where the keyboard goes after a card leaves its shelf (a
// deleted card's too). View-model tests run over a library in memory or a
// library written to a folder of the test's own; the view tests headless,
// over the example in such a folder.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class FilingPanelTests : StorageCheckedTests
{
    private const string Sleep = "Example: sleep and memory consolidation in older adults";

    // The clock's instant: the filing's date and the save line's time.
    private static readonly DateTimeOffset s_instant = new(2026, 12, 11, 20, 4, 0, TimeSpan.Zero);

    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-Filing-" + Guid.NewGuid().ToString("N"));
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

    // ---- The panel and its words (BD6) ----

    // MoveToFileDrawerForm.vb:35-113: the question with the title as the
    // record holds it, in single quotes; the reason's label (now the box's
    // placeholder) and name; the preservation sentence (now the box's help
    // text and Move's tooltip); Move to File Drawer and Cancel. Move is on.
    [TestMethod]
    public void ThePanelSaysTodaysWords()
    {
        var harness = new BoardHarness([Papers.Paper("  A title with blanks  ")]);
        harness.Session.Writable();
        CardViewModel card = harness.Board.Shelves[0].Cards.Single();

        Assert.IsTrue(harness.Board.OpenFilingPanel(card));
        FilingPanelViewModel panel = card.Filing ?? throw new AssertFailedException("No panel.");

        Assert.AreSame(panel, harness.Board.Filing);
        Assert.AreEqual("Move '  A title with blanks  ' to the File Drawer?", panel.Heading);
        Assert.AreEqual("Why are you filing it? (optional)", FilingPanelViewModel.ReasonPrompt);
        Assert.AreEqual("File Drawer reason", FilingPanelViewModel.ReasonName);
        Assert.AreEqual("Optional. Its history, submissions, decisions, and correspondence will be preserved.", FilingPanelViewModel.ReasonHelp);
        Assert.AreEqual("Move to File Drawer", FilingPanelViewModel.MoveText);
        Assert.AreEqual("Cancel", FilingPanelViewModel.CancelText);
        Assert.AreEqual(string.Empty, panel.Reason);
        Assert.IsTrue(panel.CanMove, panel.MoveOffReason);
        Assert.AreEqual(FilingPanelViewModel.PreservedText, panel.MoveToolTip);
        Assert.IsTrue(panel.MoveCommand.CanExecute(null));
        Assert.AreEqual(card.Id, panel.Id);
        Assert.AreEqual(0, panel.Occurrence);
    }

    // Form1.vb:3813-3864: the card's record filed now, with the reason
    // trimmed (none, blanks and text, as the Overview's File Drawer card
    // trims it), the one stamped event, the library saved once, the save's
    // line and then today's line with the save's warning; the Board renders,
    // so the card leaves the Pipeline for the File Drawer, and the panel closes.
    [TestMethod]
    [DataRow("", "", "Moved to File Drawer.", DisplayName = "no reason")]
    [DataRow("   ", "", "Moved to File Drawer.", DisplayName = "blanks only")]
    [DataRow("  Not worth another round.  ", "Not worth another round.", "Moved to File Drawer. Reason: Not worth another round.", DisplayName = "a reason, trimmed")]
    public async Task MoveFilesTheRecordSavesAndSaysSo(string typed, string reason, string note)
    {
        using var clock = new FixedClock(s_instant);
        Manuscript paper = Papers.Paper("Filed from its card");
        var harness = new BoardHarness([paper, Papers.Paper("Stays on the Pipeline")]);
        harness.Session.Writable().SaveAnswer = SaveOutcome.Saved("A folder was in use.");
        var log = new NoticeLog();
        harness.Board.Interactions = log;
        CardViewModel card = harness.Card("Filed from its card");
        int events = paper.History.Count;

        await card.ActAsync(CardAction.MoveToFileDrawer);
        FilingPanelViewModel panel = card.Filing ?? throw new AssertFailedException("Move to File Drawer... opened no panel.");
        Assert.AreEqual(0, harness.Session.SavesAsked, "Opening the panel saved.");
        panel.Reason = typed;
        await panel.MoveCommand.ExecuteAsync(null);

        Assert.AreEqual(ManuscriptLocation.FileDrawer, paper.Location);
        Assert.AreEqual(clock.Local, paper.FileDrawerDate);
        Assert.AreEqual(reason, paper.FileDrawerReason);
        Assert.HasCount(events + 1, paper.History, "One event was added.");
        Assert.AreEqual(note, paper.History[^1].Note);
        Assert.AreEqual(1, harness.Session.SavesAsked, "The library was saved once.");
        Assert.HasCount(2, log.Notices, string.Join(" | ", log.Notices));
        Assert.AreEqual(LibrarySaveReport.SavedLocally(clock.Local, "A folder was in use."), log.Notices[0]);
        Assert.AreEqual("Moved \"Filed from its card\" to the File Drawer. A folder was in use.", log.Notices[1]);
        CollectionAssert.AreEqual(new[] { "Stays on the Pipeline" }, BoardHarness.Titles(harness.Pipeline), "The card left the Pipeline.");
        CollectionAssert.AreEqual(new[] { "Filed from its card" }, BoardHarness.Titles(harness.FileDrawer));
        Assert.IsNull(harness.Board.Filing, "The panel is still open.");
        Assert.IsNull(card.Filing);
    }

    // Form1.vb:3867-3917: no question; the note keeps when and why it was
    // filed (#202), the date and reason are cleared, the library is saved,
    // and today's line says so; the card leaves the File Drawer.
    [TestMethod]
    public async Task RestoreAsksNothingSavesAndSaysSo()
    {
        using var culture = new TodaysCulture();
        using var clock = new FixedClock(s_instant);
        Manuscript paper = Papers.Paper("Restored from its card", location: ManuscriptLocation.FileDrawer);
        paper.FileDrawerDate = new DateTime(2026, 8, 17);
        paper.FileDrawerReason = "Three rejections.";
        var harness = new BoardHarness([paper]);
        harness.Session.Writable().SaveAnswer = SaveOutcome.Saved(null);
        var log = new NoticeLog();
        harness.Board.Interactions = log;
        string expectedNote = ManuscriptLifecycleService.WithFiledClause(ManuscriptAttentionService.RestoredFromFileDrawerNote, paper.FileDrawerDate, paper.FileDrawerReason);

        await harness.Card("Restored from its card").ActAsync(CardAction.RestoreToPipeline);

        Assert.AreEqual(ManuscriptLocation.Pipeline, paper.Location);
        Assert.IsNull(paper.FileDrawerDate);
        Assert.AreEqual(string.Empty, paper.FileDrawerReason);
        Assert.AreEqual(expectedNote, paper.History[^1].Note);
        StringAssert.Contains(expectedNote, "Three rejections.", "The note keeps why it was filed.");
        Assert.AreEqual(clock.Local, paper.History[^1].EventDate);
        Assert.AreEqual(1, harness.Session.SavesAsked);
        CollectionAssert.AreEqual(new[] { LibrarySaveReport.SavedLocally(clock.Local, null), "Restored \"Restored from its card\" to the Pipeline." }, log.Notices);
        CollectionAssert.AreEqual(new[] { "Restored from its card" }, BoardHarness.Titles(harness.Pipeline));
        Assert.IsEmpty(harness.FileDrawer.Cards);
        Assert.IsNull(harness.Board.Filing, "Restore opened a panel.");
    }

    // A save the session refuses (ChangeAndSaveAsync) takes the step back:
    // the record is exactly as before, the card stays, Move's panel stays
    // open with its reason, and the status line says to try again.
    [TestMethod]
    [DataRow(CardAction.MoveToFileDrawer, DisplayName = "refused move")]
    [DataRow(CardAction.RestoreToPipeline, DisplayName = "refused restore")]
    public async Task ARefusedSaveTakesTheStepBack(CardAction action)
    {
        bool move = action == CardAction.MoveToFileDrawer;
        Manuscript paper = Papers.Paper("Refused", location: move ? ManuscriptLocation.Pipeline : ManuscriptLocation.FileDrawer);
        paper.FileDrawerDate = move ? null : new DateTime(2026, 8, 17);
        paper.FileDrawerReason = move ? string.Empty : "Kept as it was.";
        var harness = new BoardHarness([paper]);
        harness.Session.Writable().SaveAnswer = SaveOutcome.Refused;
        var log = new NoticeLog();
        harness.Board.Interactions = log;
        string before = RecordText(paper);
        CardViewModel card = harness.Card("Refused");

        bool changed;
        if (move)
        {
            Assert.IsTrue(harness.Board.OpenFilingPanel(card));
            card.Filing!.Reason = "A reason kept in the panel";
            changed = await harness.Board.FileCardAsync(card, card.Filing.Reason);
        }
        else
        {
            changed = await harness.Board.RestoreCardAsync(card);
        }

        Assert.IsFalse(changed);
        Assert.AreEqual(1, harness.Session.SavesAsked, "The save was asked for.");
        Assert.AreEqual(before, RecordText(paper), "The step was not taken back.");
        CollectionAssert.AreEqual(new[] { BoardViewModel.BusyTryAgain }, log.Notices);
        Assert.AreEqual(move ? "Refused" : null, harness.Pipeline.Cards.SingleOrDefault()?.Title);
        Assert.AreEqual(move ? null : "Refused", harness.FileDrawer.Cards.SingleOrDefault()?.Title);
        if (move)
        {
            Assert.AreEqual("A reason kept in the panel", harness.Board.Filing?.Reason, "The panel closed or lost its reason.");
        }
    }

    // A failed save keeps the change in memory, as today's does, with the
    // failure line (and no action line); the card leaves its shelf.
    [TestMethod]
    [DataRow(CardAction.MoveToFileDrawer, DisplayName = "failed move")]
    [DataRow(CardAction.RestoreToPipeline, DisplayName = "failed restore")]
    public async Task AFailedSaveKeepsTheChangeAndSaysWhy(CardAction action)
    {
        bool move = action == CardAction.MoveToFileDrawer;
        Manuscript paper = Papers.Paper("Not saved", location: move ? ManuscriptLocation.Pipeline : ManuscriptLocation.FileDrawer);
        var harness = new BoardHarness([paper]);
        harness.Session.Writable().SaveAnswer = SaveOutcome.Failed("The disk is full.");
        var log = new NoticeLog();
        harness.Board.Interactions = log;
        CardViewModel card = harness.Card("Not saved");

        bool changed = move ? await harness.Board.FileCardAsync(card, null) : await harness.Board.RestoreCardAsync(card);

        Assert.IsTrue(changed);
        Assert.AreEqual(move ? ManuscriptLocation.FileDrawer : ManuscriptLocation.Pipeline, paper.Location);
        CollectionAssert.AreEqual(new[] { "PaperRoute could not save your data: The disk is full." }, log.Notices);
        Assert.AreEqual("Not saved", (move ? harness.FileDrawer : harness.Pipeline).Cards.Single().Title, "The card did not move.");
    }

    // A snapshot and a library at work (the example, or a person's own, which
    // saves since 1.1.0-preview.1): Move and Restore are shown off with the
    // read-only rule's line (LibraryWrites); no panel opens; a restore called
    // anyway says why and writes nothing.
    [TestMethod]
    [DataRow(LibraryKind.Snapshot, true, false, LibraryWrites.ReadOnlyLine, DisplayName = "snapshot")]
    [DataRow(LibraryKind.Own, false, true, LibrarySaveReport.SavingText, DisplayName = "own library at work")]
    [DataRow(LibraryKind.Example, false, true, LibrarySaveReport.SavingText, DisplayName = "library at work")]
    public async Task MoveAndRestoreAreOffWithTheirReason(LibraryKind kind, bool readOnly, bool working, string line)
    {
        Manuscript filed = Papers.Paper("In the drawer", location: ManuscriptLocation.FileDrawer);
        var harness = new BoardHarness([Papers.Paper("On the Pipeline"), filed]);
        harness.Session.Kind = kind;
        harness.Session.Writable(!readOnly).IsWorking = working;
        var log = new NoticeLog();
        harness.Board.Interactions = log;
        CardViewModel pipeline = harness.Card("On the Pipeline");
        CardViewModel drawer = harness.Card("In the drawer");
        string before = RecordText(filed);

        Assert.AreEqual(line, pipeline.OffReason(CardAction.MoveToFileDrawer));
        Assert.AreEqual(line, drawer.OffReason(CardAction.RestoreToPipeline));
        Assert.IsFalse(pipeline.CanAct(CardAction.MoveToFileDrawer));
        Assert.IsFalse(drawer.CanAct(CardAction.RestoreToPipeline));

        await pipeline.ActAsync(CardAction.MoveToFileDrawer);
        Assert.IsFalse(harness.Board.OpenFilingPanel(pipeline));
        Assert.IsNull(harness.Board.Filing, "A panel opened.");
        await drawer.ActAsync(CardAction.RestoreToPipeline);
        Assert.IsEmpty(log.Notices, "An off item said something.");
        Assert.IsFalse(await harness.Board.RestoreCardAsync(drawer));
        CollectionAssert.AreEqual(new[] { line }, log.Notices);
        Assert.AreEqual(0, harness.Session.SavesAsked);
        Assert.AreEqual(before, RecordText(filed));
    }

    // An open panel's Move follows the library's work: off with the busy line
    // as its tooltip and help while a save runs, on again once it has ended.
    [TestMethod]
    public void AnOpenPanelsMoveFollowsTheLibrarysWork()
    {
        var harness = new BoardHarness([Papers.Paper("Waits for the save")]);
        harness.Session.Writable();
        CardViewModel card = harness.Card("Waits for the save");
        Assert.IsTrue(harness.Board.OpenFilingPanel(card));
        FilingPanelViewModel panel = card.Filing!;
        var heard = new List<string>();
        panel.PropertyChanged += (_, e) => heard.Add(e.PropertyName ?? string.Empty);

        harness.Session.SetWorking(true);
        Assert.IsFalse(panel.CanMove);
        Assert.IsFalse(panel.MoveCommand.CanExecute(null));
        Assert.AreEqual(LibrarySaveReport.SavingText, panel.MoveOffReason);
        Assert.AreEqual(LibrarySaveReport.SavingText, panel.MoveToolTip);
        CollectionAssert.Contains(heard, nameof(FilingPanelViewModel.CanMove), "The view was not told.");

        harness.Session.SetWorking(false);
        Assert.IsTrue(panel.CanMove);
        Assert.AreEqual(FilingPanelViewModel.PreservedText, panel.MoveToolTip);
    }

    // Cancel (#205) changes nothing, saves nothing and says nothing.
    [TestMethod]
    public void CancelChangesNothing()
    {
        Manuscript paper = Papers.Paper("Kept on the Pipeline");
        var harness = new BoardHarness([paper]);
        harness.Session.Writable().SaveAnswer = SaveOutcome.Saved(null);
        var log = new NoticeLog();
        harness.Board.Interactions = log;
        string before = RecordText(paper);
        CardViewModel card = harness.Card("Kept on the Pipeline");
        Assert.IsTrue(harness.Board.OpenFilingPanel(card));
        card.Filing!.Reason = "Typed, then cancelled";

        card.Filing.CancelCommand.Execute(null);

        Assert.IsNull(harness.Board.Filing);
        Assert.IsNull(card.Filing);
        Assert.AreEqual(0, harness.Session.SavesAsked);
        Assert.IsEmpty(log.Notices);
        Assert.AreEqual(before, RecordText(paper));
        CollectionAssert.AreEqual(new[] { "Kept on the Pipeline" }, BoardHarness.Titles(harness.Pipeline));
    }

    // One panel at a time: opening another closes the first. A render that
    // still shows the card keeps its panel and reason, handed to the slot's
    // new card when the render made one; a render that hides it closes it.
    [TestMethod]
    public void OnePanelAtATimeAndARenderKeepsOrClosesIt()
    {
        Manuscript first = Papers.Paper("The first card");
        var harness = new BoardHarness([first, Papers.Paper("The second card")]);
        harness.Session.Writable();
        CardViewModel a = harness.Card("The first card");
        CardViewModel b = harness.Card("The second card");

        Assert.IsTrue(harness.Board.OpenFilingPanel(a));
        Assert.IsTrue(harness.Board.OpenFilingPanel(b));
        Assert.IsNull(a.Filing, "The first panel stayed open.");
        Assert.AreSame(b, harness.Board.Filing?.Card);

        Assert.IsTrue(harness.Board.OpenFilingPanel(a));
        FilingPanelViewModel panel = a.Filing!;
        panel.Reason = "Kept across renders";
        harness.Session.RaiseChanged();
        Assert.AreSame(panel, harness.Card("The first card").Filing, "A render closed the panel.");

        first.Title = "The first card, renamed";
        harness.Session.RaiseChanged();
        CardViewModel renamed = harness.Card("The first card, renamed");
        Assert.AreSame(panel, renamed.Filing, "The panel did not follow its slot.");
        Assert.AreSame(renamed, panel.Card);
        Assert.IsTrue(ReferenceEquals(a, renamed) || a.Filing is null, "The old card kept the panel.");
        Assert.AreEqual("Kept across renders", panel.Reason);

        harness.Search("second");
        Assert.IsNull(harness.Board.Filing, "A render that hides the card left its panel open.");
        Assert.IsNull(renamed.Filing);
    }

    // A card whose record the library no longer holds writes nothing, says
    // so, and its panel closes (Form1.vb WithLiveManuscript, :3011-3029).
    [TestMethod]
    public async Task AMissingRecordWritesNothingAndSaysSo()
    {
        Manuscript paper = Papers.Paper("Gone meanwhile");
        var harness = new BoardHarness([paper]);
        harness.Session.Writable().SaveAnswer = SaveOutcome.Saved(null);
        var log = new NoticeLog();
        harness.Board.Interactions = log;
        CardViewModel card = harness.Card("Gone meanwhile");
        Assert.IsTrue(harness.Board.OpenFilingPanel(card));
        FilingPanelViewModel panel = card.Filing!;
        harness.Session.Library.Clear();

        await panel.MoveCommand.ExecuteAsync(null);

        CollectionAssert.AreEqual(new[] { BoardViewModel.NoLongerInLibrary }, log.Notices);
        Assert.AreEqual(0, harness.Session.SavesAsked);
        Assert.IsNull(harness.Board.Filing);
        Assert.AreEqual(ManuscriptLocation.Pipeline, paper.Location);
    }

    // The round trip on disk: Move with a reason, then Restore, each read
    // back from the file by a new session; today's lines in the status line.
    [TestMethod]
    public async Task MoveAndRestoreAreOnDiskAfterAReload()
    {
        WriteLibrary(Papers.Paper("Round trip"), Papers.Paper("Another manuscript"));
        using DiskLibrarySession session = await LoadedSession();
        var board = new BoardViewModel(session, new ManualDebouncer(), new QueuedUiDispatcher());
        var log = new NoticeLog();
        board.Interactions = log;
        board.Render();
        CardViewModel card = board.Shelves[0].Cards.Single(item => item.Title == "Round trip");

        Assert.IsTrue(board.OpenFilingPanel(card));
        FilingPanelViewModel panel = card.Filing!;
        panel.Reason = "  Not worth another round.  ";
        await panel.MoveCommand.ExecuteAsync(null);
        Assert.AreEqual("Moved \"Round trip\" to the File Drawer.", log.Notices[^1], string.Join(" | ", log.Notices));

        using (DiskLibrarySession filed = await LoadedSession())
        {
            Manuscript read = filed.Manuscripts.Single(item => item.Title == "Round trip");
            Assert.AreEqual(ManuscriptLocation.FileDrawer, read.Location);
            Assert.AreEqual("Not worth another round.", read.FileDrawerReason);
            Assert.IsNotNull(read.FileDrawerDate);
            Assert.AreEqual("Moved to File Drawer. Reason: Not worth another round.", read.History[^1].Note);
            Assert.AreEqual(ManuscriptLocation.Pipeline, filed.Manuscripts.Single(item => item.Title == "Another manuscript").Location);
        }

        CardViewModel drawer = board.Shelves[2].Cards.Single(item => item.Title == "Round trip");
        Assert.IsTrue(await board.RestoreCardAsync(drawer));
        Assert.AreEqual("Restored \"Round trip\" to the Pipeline.", log.Notices[^1]);

        using DiskLibrarySession restored = await LoadedSession();
        Manuscript back = restored.Manuscripts.Single(item => item.Title == "Round trip");
        Assert.AreEqual(ManuscriptLocation.Pipeline, back.Location);
        Assert.IsNull(back.FileDrawerDate);
        Assert.AreEqual(string.Empty, back.FileDrawerReason);
        StringAssert.StartsWith(back.History[^1].Note, ManuscriptAttentionService.RestoredFromFileDrawerNote, StringComparison.Ordinal);
        Assert.AreEqual("Moved to File Drawer. Reason: Not worth another round.", back.History[^2].Note);
    }

    // A listener of LibraryChanged that throws after the save (board design
    // N1; ILibrarySession.SaveAsync) and so cuts off the Board's own render:
    // the move is on disk, the save's line is read from the session, the
    // Board renders and the panel closes before the fault goes on, and the
    // stale card's second Move writes nothing, so the record is filed once.
    [TestMethod]
    public async Task ASaveThatFaultsInAListenerStillLeavesTheCardFiledOnce()
    {
        using var clock = new FixedClock(s_instant);
        WriteLibrary(Papers.Paper("Faulted listener"), Papers.Paper("Another manuscript"));
        using DiskLibrarySession session = await LoadedSession();
        bool thrown = false;
        session.LibraryChanged += (_, _) =>
        {
            if (!thrown)
            {
                thrown = true;
                throw new InvalidOperationException("A listener failed.");
            }
        };
        var board = new BoardViewModel(session, new ManualDebouncer(), new QueuedUiDispatcher());
        var log = new NoticeLog();
        board.Interactions = log;
        board.Render();
        CardViewModel card = board.Shelves[0].Cards.Single(item => item.Title == "Faulted listener");
        Assert.IsTrue(board.OpenFilingPanel(card));

        InvalidOperationException fault = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => board.FileCardAsync(card, "Once"));

        Assert.AreEqual("A listener failed.", fault.Message);
        Assert.IsNull(board.Filing, "The panel stayed open on a filed record.");
        CollectionAssert.AreEqual(new[] { LibrarySaveReport.SavedLocally(clock.Local, null) }, log.Notices);
        CollectionAssert.AreEqual(new[] { "Another manuscript" }, BoardHarness.Titles(board.Shelves[0]), "The card stayed on the Pipeline.");
        Assert.AreEqual(string.Empty, card.OffReason(CardAction.MoveToFileDrawer), "Move stayed off after the fault.");

        Assert.IsFalse(await board.FileCardAsync(card, "Twice"), "The stale card filed the record again.");
        Manuscript record = session.Manuscripts.Single(item => item.Title == "Faulted listener");
        Assert.AreEqual("Once", record.FileDrawerReason);
        Assert.AreEqual(1, record.History.Count(item => (item.Note ?? string.Empty).StartsWith(FilingSteps.MovedNote, StringComparison.Ordinal)), "Filed twice.");

        using DiskLibrarySession reread = await LoadedSession();
        Assert.AreEqual(ManuscriptLocation.FileDrawer, reread.Manuscripts.Single(item => item.Title == "Faulted listener").Location);
    }

    // While a write runs (held on its worker), every card's writing items are
    // off with the busy line, and a second press of the same item writes
    // nothing and says why: two quick presses write once.
    [TestMethod]
    public async Task TwoQuickPressesWriteOnce()
    {
        Manuscript filed = Papers.Paper("Pressed twice", location: ManuscriptLocation.FileDrawer);
        filed.FileDrawerDate = new DateTime(2026, 8, 17);
        WriteLibrary(filed, Papers.Paper("On the Pipeline"));
        using DiskLibrarySession session = await LoadedSession();
        var board = new BoardViewModel(session, new ManualDebouncer(), new QueuedUiDispatcher());
        var log = new NoticeLog();
        board.Interactions = log;
        board.Render();
        CardViewModel drawer = board.Shelves[2].Cards.Single();
        CardViewModel pipeline = board.Shelves[0].Cards.Single();

        Task<bool> first;
        using (var held = new LibrarySaveTests.HeldWork(session))
        {
            first = board.RestoreCardAsync(drawer);
            held.WaitUntilHeld();

            Assert.AreEqual(LibrarySaveReport.SavingText, pipeline.OffReason(CardAction.MoveToFileDrawer));
            Assert.AreEqual(LibrarySaveReport.SavingText, drawer.OffReason(CardAction.RestoreToPipeline));
            Assert.AreEqual(LibrarySaveReport.SavingText, drawer.OffReason(CardAction.Delete));
            Assert.IsFalse(board.OpenFilingPanel(pipeline));
            Assert.IsFalse(await board.RestoreCardAsync(drawer), "The second press wrote.");
            held.Release();
            Assert.IsTrue(await first);
        }

        Manuscript restored = session.Manuscripts.Single(item => item.Title == "Pressed twice");
        Assert.AreEqual(ManuscriptLocation.Pipeline, restored.Location);
        Assert.AreEqual(1, restored.History.Count(item => (item.Note ?? string.Empty).StartsWith(ManuscriptAttentionService.RestoredFromFileDrawerNote, StringComparison.Ordinal)), "Restored twice.");
        Assert.AreEqual(LibrarySaveReport.SavingText, log.Notices[0], string.Join(" | ", log.Notices));
        Assert.AreEqual("Restored \"Pressed twice\" to the Pipeline.", log.Notices[^1]);
        Assert.AreEqual(string.Empty, pipeline.OffReason(CardAction.MoveToFileDrawer), "Move is still off after the write.");
    }

    // ---- The panel in the window (BD6) ----

    // From ⋯ and from the menu key on the title: the panel opens in place of
    // the card's parts, at their height, with the keyboard in the box; the
    // arrows, Home and End edit the text and no other card takes the
    // keyboard; Tab goes box, Move, Cancel, and an arrow on a button stays in
    // the panel; the menu key in the box opens the box's own menu, not the
    // card's, and Esc closes that first; Esc, and Cancel by Enter, close the
    // panel and give the keyboard back to ⋯ or the title. Nothing is written.
    [TestMethod]
    public void ThePanelsKeysAndTheKeyboardsWayBack()
    {
        using DiskLibrarySession session = OpenExample();
        string before = string.Join("\n", session.Manuscripts.Select(RecordText));

        List<string> rows = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session);
            CardView card = board.Card("PipelineShelf", Sleep);
            Button more = card.Part<Button>("More");
            Button title = card.Part<Button>("Title");
            double height = card.Part<Border>("Card").Bounds.Height;

            more.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            ChooseMove(board, card);
            TextBox reason = card.FilingPanel!.FindControl<TextBox>("Reason")!;
            found.Add($"Move...: parts shown {card.ShowsCardParts}, keyboard on {NameOf(board.Focused())}, same height {Math.Abs(card.Part<Border>("Card").Bounds.Height - height) < 0.5}");

            Keyboard.Type(board.Window, "Not worth it");
            foreach (Key key in new[] { Key.Left, Key.Home, Key.Right, Key.Up, Key.Down, Key.End })
            {
                board.Press(key);
            }

            board.Press(Key.Home);
            found.Add($"Arrows, Home, End: text \"{reason.Text}\", caret {reason.CaretIndex}, keyboard on {NameOf(board.Focused())}");
            board.Press(Key.Tab);
            found.Add($"Tab: keyboard on {NameOf(board.Focused())}");
            board.Press(Key.Apps);
            found.Add($"Menu key on Move: card menus open {card.MoreMenu.IsOpen} {card.RightClickMenu.IsOpen}, keyboard on {NameOf(board.Focused())}");
            board.Press(Key.Tab);
            found.Add($"Tab: keyboard on {NameOf(board.Focused())}");
            board.Press(Key.Right);
            found.Add($"Right: keyboard on {NameOf(board.Focused())}");
            board.Press(Key.Left);
            found.Add($"Left: keyboard on {NameOf(board.Focused())}");
            board.Press(Key.Escape);
            found.Add($"Esc: panel {card.FilingPanel is not null}, parts shown {card.ShowsCardParts}, keyboard on {NameOf(board.Focused())}");

            title.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            board.Press(Key.Apps);
            ChooseMove(board, card);
            board.Press(Key.Apps);
            found.Add($"Menu key in the box: card menus open {card.MoreMenu.IsOpen} {card.RightClickMenu.IsOpen}");
            board.Press(Key.Escape);
            found.Add($"Esc (the box's own menu): panel {card.FilingPanel is not null}, keyboard on {NameOf(board.Focused())}");
            board.Press(Key.Escape);
            found.Add($"Esc: panel {card.FilingPanel is not null}, keyboard on {NameOf(board.Focused())}");

            string notice = board.Shell.Notice;
            more.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            ChooseMove(board, card);
            board.Press(Key.Tab);
            board.Press(Key.Tab);
            board.Press(Key.Enter);
            found.Add($"Enter on Cancel: panel {card.FilingPanel is not null}, keyboard on {NameOf(board.Focused())}, status line unchanged {board.Shell.Notice == notice}");
            return found;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "Move...: parts shown False, keyboard on TextBox Reason, same height True",
                "Arrows, Home, End: text \"Not worth it\", caret 0, keyboard on TextBox Reason",
                "Tab: keyboard on Button Move",
                "Menu key on Move: card menus open False False, keyboard on Button Move",
                "Tab: keyboard on Button Cancel",
                "Right: keyboard on Button Cancel",
                "Left: keyboard on Button Move",
                "Esc: panel False, parts shown True, keyboard on More",
                "Menu key in the box: card menus open False False",
                "Esc (the box's own menu): panel True, keyboard on TextBox Reason",
                "Esc: panel False, keyboard on Title",
                "Enter on Cancel: panel False, keyboard on More, status line unchanged True",
            },
            rows,
            string.Join(Environment.NewLine, rows));
        Assert.AreEqual(before, string.Join("\n", session.Manuscripts.Select(RecordText)), "The panel's keys changed a record.");
    }

    // Tab across an open panel: from the card before's last stop into the
    // box, then Move, Cancel and the next card's title; Shift+Tab back the
    // same way, and from the box to the card before's View route.
    [TestMethod]
    public void TabCrossesAnOpenPanelBoxMoveCancel()
    {
        using DiskLibrarySession session = OpenExample();

        List<string> rows = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session);
            IReadOnlyList<CardViewModel> cards = board.Board.Shelves[0].Cards;
            Assert.IsGreaterThanOrEqualTo(3, cards.Count, "The example's Pipeline has fewer than three cards.");
            Assert.IsTrue(board.Board.OpenFilingPanel(cards[1]));
            Dispatcher.UIThread.RunJobs();
            CardView before = board.Card("PipelineShelf", cards[0].Title);
            before.Part<Button>("ViewRoute").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            foreach (string chord in new[] { "Tab", "Tab", "Tab", "Tab", "Shift+Tab", "Shift+Tab", "Shift+Tab", "Shift+Tab" })
            {
                Keyboard.Chord(board.Window, chord);
                Dispatcher.UIThread.RunJobs();
                found.Add($"{chord}: {Where(board, cards)}");
            }

            return found;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "Tab: card 1 TextBox Reason",
                "Tab: card 1 Button Move",
                "Tab: card 1 Button Cancel",
                "Tab: card 2 Title",
                "Shift+Tab: card 1 Button Cancel",
                "Shift+Tab: card 1 Button Move",
                "Shift+Tab: card 1 TextBox Reason",
                "Shift+Tab: card 0 ViewRoute",
            },
            rows,
            string.Join(Environment.NewLine, rows));
    }

    // Enter in the box moves: the card leaves the Pipeline, the status line
    // says so, the record is filed with the reason, and the keyboard is on
    // the title of the card now at its place.
    [TestMethod]
    public void EnterMovesAndTheKeyboardGoesToTheCardAtItsPlace()
    {
        using DiskLibrarySession session = OpenExample();

        (string notice, string keyboard, string expected) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            IReadOnlyList<CardViewModel> cards = board.Board.Shelves[0].Cards;
            CardViewModel moved = cards.Single(card => card.Title == Sleep);
            int place = IndexOf(cards, moved);
            string next = cards[place + 1 < cards.Count ? place + 1 : place - 1].Title;
            CardView card = board.Card("PipelineShelf", Sleep);
            card.Part<Button>("More").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            ChooseMove(board, card);
            Keyboard.Type(board.Window, "Filed by the keyboard");
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !board.Board.Shelves[0].Cards.Any(item => item.Title == Sleep), s_limit), "The card did not leave the Pipeline.");
            BoardWindow.WaitFor(() => CardTitleOf(board.Focused()) is not null, TimeSpan.FromSeconds(5));
            return (board.Shell.Notice, $"{CardTitleOf(board.Focused())} {NameOf(board.Focused())}", next + " Title");
        });

        Assert.AreEqual("Moved \"" + Sleep + "\" to the File Drawer.", notice);
        Assert.AreEqual(expected, keyboard);
        Manuscript record = session.Manuscripts.Single(item => item.Title == Sleep);
        Assert.AreEqual(ManuscriptLocation.FileDrawer, record.Location);
        Assert.AreEqual("Filed by the keyboard", record.FileDrawerReason);
    }

    // The same with Enter on Move (#442): the button goes off while the
    // library is saved, so the keyboard is on nothing as the card leaves, and
    // the card now at its place has it all the same.
    [TestMethod]
    public void MoveByItsButtonAndTheKeyboardGoesToTheCardAtItsPlace()
    {
        using DiskLibrarySession session = OpenExample();

        (string keyboard, string expected) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            IReadOnlyList<CardViewModel> cards = board.Board.Shelves[0].Cards;
            int place = IndexOf(cards, cards.Single(card => card.Title == Sleep));
            string next = cards[place + 1 < cards.Count ? place + 1 : place - 1].Title;
            CardView card = board.Card("PipelineShelf", Sleep);
            card.Part<Button>("More").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            ChooseMove(board, card);
            Button move = card.FilingPanel!.FindControl<Button>("Move")!;
            Assert.IsTrue(move.Focus(NavigationMethod.Tab), "Move did not take the keyboard.");
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !board.Board.Shelves[0].Cards.Any(item => item.Title == Sleep), s_limit), "The card did not leave the Pipeline.");
            BoardWindow.WaitFor(() => CardTitleOf(board.Focused()) is not null, TimeSpan.FromSeconds(5));
            return ($"{CardTitleOf(board.Focused())} {NameOf(board.Focused())}", next + " Title");
        });

        Assert.AreEqual(expected, keyboard);
    }

    // Restore from the File Drawer's only card: the card leaves, the status
    // line says so, and with the shelf empty the keyboard is on its tab.
    [TestMethod]
    public void RestoreFromTheMenuEmptiesTheShelfAndTheKeyboardIsOnItsTab()
    {
        using DiskLibrarySession session = OpenExample();

        (string notice, string keyboard, string restored) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            board.Board.SelectedShelfIndex = 2;
            Dispatcher.UIThread.RunJobs();
            CardView card = board.Cards("FileDrawerShelf").Single();
            string title = ((CardViewModel)card.DataContext!).Title;
            card.Part<Button>("More").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            Choose(board, card, "Restore to Pipeline");
            Assert.IsTrue(BoardWindow.WaitFor(() => board.Board.Shelves[2].Cards.Count == 0, s_limit), "The card did not leave the File Drawer.");
            BoardWindow.WaitFor(() => board.Focused() is TabStripItem, TimeSpan.FromSeconds(5));
            string on = board.Focused() is TabStripItem { DataContext: ShelfViewModel shelf } ? "tab " + shelf.Name : NameOf(board.Focused());
            return (board.Shell.Notice, on, title);
        });

        Assert.AreEqual("Restored \"" + restored + "\" to the Pipeline.", notice);
        Assert.AreEqual("tab File Drawer", keyboard);
        Assert.AreEqual(ManuscriptLocation.Pipeline, session.Manuscripts.Single(item => item.Title == restored).Location);
    }

    // Leaving the Board closes nothing (board design 3.1 row 15): an open
    // panel stays through a page switch with its reason, and the keyboard
    // comes back to its box (the page host's rule, shell design B8).
    [TestMethod]
    public void ThePanelAndItsReasonSurviveAPageSwitch()
    {
        using DiskLibrarySession session = OpenExample();

        string row = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            CardView card = board.Card("PipelineShelf", Sleep);
            card.Part<Button>("More").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            ChooseMove(board, card);
            Keyboard.Type(board.Window, "Kept across pages");
            Go(board, PageKey.Library);
            Go(board, PageKey.Board);
            CardView shown = board.Card("PipelineShelf", Sleep);
            return $"panel {shown.FilingPanel is not null}, reason \"{shown.FilingPanel?.FindControl<TextBox>("Reason")?.Text}\", keyboard on {NameOf(board.Focused())}";
        });

        Assert.AreEqual("panel True, reason \"Kept across pages\", keyboard on TextBox Reason", row);
        Assert.AreEqual(ManuscriptLocation.Pipeline, session.Manuscripts.Single(item => item.Title == Sleep).Location, "The switch wrote.");
    }

    // Delete... (CARDMENU) from a card's ⋯: once the card has gone, the
    // keyboard is on the title of the card now at its place, not lost with
    // the ⋯ it was on.
    [TestMethod]
    public void ADeletedCardsKeyboardGoesToTheCardAtItsPlace()
    {
        using DiskLibrarySession session = OpenExample();

        (string keyboard, string expected) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            board.Shell.WindowDialogs = new ConfirmingDialogs();
            IReadOnlyList<CardViewModel> cards = board.Board.Shelves[0].Cards;
            string deleted = cards[1].Title;
            string next = cards[2].Title;
            CardView card = board.Card("PipelineShelf", deleted);
            card.Part<Button>("More").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            Choose(board, card, "Delete...");
            Assert.IsTrue(BoardWindow.WaitFor(() => !board.Board.Shelves[0].Cards.Any(item => item.Title == deleted), s_limit), "The card was not deleted.");
            BoardWindow.WaitFor(() => CardTitleOf(board.Focused()) is not null, TimeSpan.FromSeconds(5));
            return ($"{CardTitleOf(board.Focused())} {NameOf(board.Focused())}", next + " Title");
        });

        Assert.AreEqual(expected, keyboard);
    }

    // The panel on the Board in Light, Dark and a contrast theme, and on a
    // narrow window: the card keeps its height, its neighbour keeps its own,
    // and the panel's buttons lie inside the card.
    [TestMethod]
    public void ThePanelIsPicturedAndKeepsTheCardsHeight()
    {
        using DiskLibrarySession session = OpenExample();
        var cases = new (ThemeCase Theme, double Width, string Name)[]
        {
            (ThemeCase.Light, 1280, "filing-panel-light"),
            (ThemeCase.Dark, 1280, "filing-panel-dark"),
            (ThemeCase.Hc2, 1280, "filing-panel-contrast-night-sky"),
            (ThemeCase.Light, 720, "filing-panel-narrow-light"),
        };

        var faults = new List<string>();
        foreach ((ThemeCase theme, double width, string name) in cases)
        {
            string path = Headless.Run(() =>
            {
                try
                {
                    theme.Apply(Application.Current!);
                    using BoardWindow board = BoardWindow.Show(session, width: width);
                    IReadOnlyList<CardViewModel> cards = board.Board.Shelves[0].Cards;
                    CardView card = board.Card("PipelineShelf", cards[0].Title);
                    CardView neighbour = board.Card("PipelineShelf", cards[1].Title);
                    double height = card.Part<Border>("Card").Bounds.Height;
                    Assert.IsTrue(board.Board.OpenFilingPanel(cards[0]));
                    card.FilingPanel!.FindControl<TextBox>("Reason")!.Text = FilingPanelSurfaces.Reason;
                    Easing.WaitUntilSteady(board.Window);
                    Border border = card.Part<Border>("Card");
                    if (Math.Abs(border.Bounds.Height - height) > 0.5)
                    {
                        faults.Add($"{name}: the card is {border.Bounds.Height} tall with its panel, {height} without.");
                    }

                    if (Math.Abs(neighbour.Part<Border>("Card").Bounds.Height - height) > 0.5)
                    {
                        faults.Add($"{name}: the neighbour is {neighbour.Part<Border>("Card").Bounds.Height} tall.");
                    }

                    foreach (string part in new[] { "Move", "Cancel", "Reason", "Heading" })
                    {
                        Control control = card.FilingPanel!.FindControl<Control>(part)!;
                        Rect inside = new(control.TranslatePoint(default, border) ?? default, control.Bounds.Size);
                        if (inside.X < 0 || inside.Y < 0 || inside.Right > border.Bounds.Width + 0.5 || inside.Bottom > border.Bounds.Height + 0.5)
                        {
                            faults.Add($"{name}: {part} at {inside} runs past the card ({border.Bounds.Size}).");
                        }
                    }

                    return Pictures.Save(board.Window, name, TestContext);
                }
                finally
                {
                    ThemeCase.Light.Apply(Application.Current!);
                }
            });

            Assert.IsTrue(File.Exists(path), $"No picture at {path}.");
        }

        Assert.IsEmpty(faults, string.Join(Environment.NewLine, faults));
    }

    // What a screen reader meets in a card with its panel open, held to a
    // checked-in text (AccessibilityTreeTests' form): the card's tree, then
    // the panel's stops in Tab order. The catalog's surface is shown.
    [TestMethod]
    public void TheFilingPanelsTreeIsUnchanged()
    {
        using DiskLibrarySession session = OpenExample();
        string text = Headless.Run(() =>
        {
            var window = new Window { Width = 1280, Height = 800, Content = FilingPanelSurfaces.Board(session) };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            CardView card = window.GetVisualDescendants().OfType<CardView>().Single(view => view.FilingPanel is not null);
            string key = ((CardViewModel)card.DataContext!).AutomationKey;
            string described = Describe(card.Part<Border>("Card"), card.FilingPanel!.Stops()).Replace(key, "Card.(id)", StringComparison.Ordinal);
            window.Close();
            return described;
        });

        AccessibilityTreeTests.Compare("filing-panel-tree", text);
    }

    // The catalog's surface (Page/Board/MoveToFileDrawer) shows the panel's
    // main parts on the first Pipeline card, the card's own parts hidden.
    [TestMethod]
    public void TheCatalogsPanelShowsItsParts()
    {
        using DiskLibrarySession session = OpenExample();
        string parts = Headless.Run(() =>
        {
            var window = new Window { Width = 1280, Height = 800, Content = FilingPanelSurfaces.Board(session) };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            CardView card = window.GetVisualDescendants().OfType<CardView>().Single(view => view.FilingPanel is not null);
            FilingPanelView panel = card.FilingPanel!;
            string found = string.Join(" | ",
                panel.FindControl<TextBlock>("Heading")!.Text,
                panel.FindControl<TextBox>("Reason")!.Text,
                panel.FindControl<TextBox>("Reason")!.PlaceholderText,
                panel.FindControl<Button>("Move")!.Content,
                panel.FindControl<Button>("Cancel")!.Content,
                "parts shown " + card.ShowsCardParts);
            window.Close();
            return found;
        });

        Assert.AreEqual(
            "Move '" + FilingPanelSurfaces.FirstTitle(session) + "' to the File Drawer? | " + FilingPanelSurfaces.Reason + " | Why are you filing it? (optional) | Move to File Drawer | Cancel | parts shown False",
            parts);
    }

    // Opens ⋯'s menu and chooses Move to File Drawer... by the keyboard, then
    // runs the posted action until the panel is open.
    private static void ChooseMove(BoardWindow board, CardView card)
    {
        Choose(board, card, "Move to File Drawer...");
        Assert.IsTrue(BoardWindow.WaitFor(() => card.FilingPanel is not null && card.FilingPanel.IsKeyboardFocusWithin, s_limit), "The panel did not open with the keyboard in it.");
    }

    // A page shown as the rail shows it.
    private static void Go(BoardWindow board, PageKey page)
    {
        Task<bool> go = board.Shell.Navigator.GoAsync(new PageRequest(page));
        Assert.IsTrue(BoardWindow.WaitFor(() => go.IsCompleted, s_limit) && go.Result, $"The navigator did not show {page}.");
        Dispatcher.UIThread.RunJobs();
    }

    private static void Choose(BoardWindow board, CardView card, string header)
    {
        if (!card.MoreMenu.IsOpen)
        {
            card.OpenMoreMenu();
            Dispatcher.UIThread.RunJobs();
        }

        MenuItem item = card.MoreMenu.Items.OfType<MenuItem>().Single(entry => (string?)entry.Header == header);
        Assert.IsTrue(item.IsEnabled, $"{header} is off: {ToolTip.GetTip(item)}");
        item.Focus(NavigationMethod.Directional);
        board.Press(Key.Enter);
        Dispatcher.UIThread.RunJobs();
    }

    // Where the keyboard is: the card's place among cards, and its part.
    private static string Where(BoardWindow board, IReadOnlyList<CardViewModel> cards)
    {
        object? focused = board.Focused();
        CardViewModel? card = ((focused as Visual)?.FindAncestorOfType<CardView>())?.DataContext as CardViewModel;
        return card is null ? NameOf(focused) : $"card {IndexOf(cards, card)} {NameOf(focused)}";
    }

    private static int IndexOf(IReadOnlyList<CardViewModel> cards, CardViewModel card)
    {
        for (int index = 0; index < cards.Count; index++)
        {
            if (ReferenceEquals(cards[index], card))
            {
                return index;
            }
        }

        return -1;
    }

    private static string? CardTitleOf(object? focused) =>
        ((focused as Visual)?.FindAncestorOfType<CardView>()?.DataContext as CardViewModel)?.Title;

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

    private static string RecordText(Manuscript manuscript) => JsonSerializer.Serialize(manuscript);

    // A card's tree as shown, in AccessibilityTreeTests' form, then the given
    // stops in Tab order.
    private static string Describe(Control root, IReadOnlyList<Control> stops)
    {
        static string Clean(string? value) => (value ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\\', '/')
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

        var nodes = new List<(int Depth, AutomationPeer Peer, Control? Owner)>();
        Walk(ControlAutomationPeer.CreatePeerForElement(root), 0, nodes);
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

        text.Append(CultureInfo.InvariantCulture, $"# tab order ({stops.Count} stops)\n");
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

    // The culture today's tests are read in, until disposed (as in
    // FilingStepsTests): the restore note's date is in the current culture.
    private sealed class TodaysCulture : IDisposable
    {
        private readonly CultureInfo _before = CultureInfo.CurrentCulture;

        public TodaysCulture() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

        public void Dispose() => CultureInfo.CurrentCulture = _before;
    }

    // The window's dialogs with Delete Manuscript confirmed, as DELETE typed
    // and Delete Manuscript pressed answer.
    private sealed class ConfirmingDialogs : IWindowDialogs
    {
        public Task<bool> ConfirmDeleteManuscriptAsync(string title) => Task.FromResult(true);
    }
}

// Page/Board/MoveToFileDrawer in the target catalog: the Board over a
// library with the filing panel open on the first Pipeline card and a reason
// typed (board design BD6).
internal static class FilingPanelSurfaces
{
    public const string Reason = "Three rejections; revisit with a larger sample.";

    public static BoardView Board(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        ShellViewModel shell = App.CreateShell(session);
        shell.Board.Render();
        CardViewModel card = shell.Board.Shelves[0].Cards[0];
        if (!shell.Board.OpenFilingPanel(card))
        {
            throw new InvalidOperationException("The filing panel did not open: " + card.OffReason(CardAction.MoveToFileDrawer));
        }

        card.Filing!.Reason = Reason;
        return new BoardView { DataContext = shell.Board };
    }

    // The title of the card the surface opens its panel on.
    public static string FirstTitle(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var board = new BoardViewModel(session, new ManualDebouncer(), new QueuedUiDispatcher());
        board.Render();
        return board.Shelves[0].Cards[0].Title;
    }
}
