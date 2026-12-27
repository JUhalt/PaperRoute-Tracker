using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Shortlist;

// Build 9 (#424, SHORTLIST) in the window: the Overview's Journal shortlist
// card shown by the app's own shell over the example library, written to a
// folder of the test's own and read through the session
// (DiskLibrarySession). Its rows and names, the offer of the next journal,
// a journal added in the editor, one edited, moved and removed after the
// question, the editor's keys and the row menu's key, each saved and read
// back from the disk by a new session. A save writes that folder only, under
// the assembly's storage guard.
[TestClass]
public sealed class ShortlistViewTests : StorageCheckedTests
{
    private const string Added = "Journal of Headless Tests";

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialShortlist-" + Guid.NewGuid().ToString("N"));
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

    // The card under its title: a row per journal with its number and
    // status, its Edit... and more buttons named for the journal, the offer
    // after the rejection, and Add Journal...; Make It the Target Journal is
    // saved and read back from the disk.
    [TestMethod]
    public void TheExampleShowsItsShortlistAndItsOfferIsSaved()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Rerouting(session);
        string next = JournalShortlistService.RerouteOfferFor(paper, CoreClock.Now.Date)!.NextCandidate.JournalName;
        string[] journals = [.. paper.JournalShortlist.Select(item => item.JournalName)];

        (string listName, string[] statuses, string[] editNames, string[] moreNames, string offer, string addName, bool emptyShown) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            ItemsControl rows = window.Part<ItemsControl>("ShortlistRows");
            string[] status = [.. rows.GetVisualDescendants().OfType<TextBlock>().Where(block => block.Name == "ShortlistStatus").Select(block => block.Text ?? string.Empty)];
            string[] edit = [.. rows.GetVisualDescendants().OfType<Button>().Where(button => button.Name == "EditButton").Select(button => AutomationProperties.GetName(button) ?? string.Empty)];
            string[] more = [.. rows.GetVisualDescendants().OfType<Button>().Where(button => button.Name == "MoreButton").Select(button => AutomationProperties.GetName(button) ?? string.Empty)];
            string offerText = window.Part<TextBlock>("ShortlistOfferText").Text ?? string.Empty;
            string add = window.Part<Button>("AddJournalButton").Content as string ?? string.Empty;
            bool empty = window.Part<TextBlock>("ShortlistEmpty").IsEffectivelyVisible;
            Button take = window.Part<Button>("ShortlistOfferButton");
            take.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            window.Click(take);
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (AutomationProperties.GetName(rows) ?? string.Empty, status, edit, more, offerText, add, empty);
        });

        Assert.AreEqual("Shortlisted journals", listName);
        CollectionAssert.AreEqual(paper.JournalShortlist.Select((item, index) => ShortlistTexts.StatusText(index, item.Status)).ToArray(), statuses);
        CollectionAssert.AreEqual(journals.Select(name => "Edit " + name).ToArray(), editNames);
        CollectionAssert.AreEqual(journals.Select(name => "More actions for " + name).ToArray(), moreNames);
        StringAssert.EndsWith(offer, ". Next on your shortlist: " + next + " (Preferred).");
        Assert.AreEqual("Add Journal...", addName);
        Assert.IsFalse(emptyShown, "The empty text shows beside the rows.");
        Assert.AreEqual(next, ReadBack(paper.Id).TargetJournal, "Make It the Target Journal was not saved.");
    }

    // Add Journal... opens the editor under the list; a journal typed, its
    // status, its reasons and a question ticked are kept with Add and saved.
    [TestMethod]
    public void AnAddedJournalIsSavedAndReadBackFromTheDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Rerouting(session);

        (bool shown, string heading, bool focused, bool closed) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            Button add = window.Part<Button>("AddJournalButton");
            add.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            window.Click(add);
            window.Settle();
            Control host = window.Part<ContentControl>("NewEditorHost");
            bool visible = host.IsEffectivelyVisible;
            string title = Within<TextBlock>(host, "CandidateHeading").Text ?? string.Empty;
            bool onJournal = Within<AutoCompleteBox>(host, "CandidateJournalBox").IsKeyboardFocusWithin;
            Within<AutoCompleteBox>(host, "CandidateJournalBox").Text = Added;
            Within<ComboBox>(host, "CandidateStatusBox").SelectedIndex = 1;
            Within<TextBox>(host, "CandidateNotesBox").Text = "Read back from the disk.";
            host.GetVisualDescendants().OfType<CheckBox>().First().IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Button ok = Within<Button>(host, "CandidateOk");
            ok.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            window.Click(ok);
            Dispatcher.UIThread.RunJobs();
            bool gone = ((OverviewSection)window.Page.SelectedSection!).Shortlist.Editor is null;
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (visible, title, onJournal, gone);
        });

        Assert.IsTrue(shown, "Add Journal... did not show the editor.");
        Assert.AreEqual("Add Journal to Shortlist", heading);
        Assert.IsTrue(focused, "The keyboard is not on the journal box.");
        Assert.IsTrue(closed, "Add did not keep the journal.");
        JournalCandidate added = ReadBack(paper.Id).JournalShortlist.Last();
        Assert.AreEqual(Added, added.JournalName);
        Assert.AreEqual(CandidateStatus.Preferred, added.Status);
        Assert.AreEqual("Read back from the disk.", added.Notes);
        CollectionAssert.AreEqual(new[] { JournalChoiceGuide.TrustChecks[0].Id }, added.Checks.ToArray());
    }

    // Edit... opens the editor under its row: Esc cancels; Enter in Why
    // this journal keeps; the menu key opens the row's menu; Move Up and
    // Remove from Shortlist (No, then Yes) are saved and read back.
    [TestMethod]
    public void EditMoveAndRemoveAreSavedAndReadBack()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Rerouting(session);
        Guid first = paper.JournalShortlist[0].Id;
        Guid last = paper.JournalShortlist[^1].Id;
        Assert.IsGreaterThan(2, paper.JournalShortlist.Count, "The example's shortlist is too short for this test.");

        (bool underRow, bool escClosed, bool unsavedAfterEsc, bool doubleClicked, bool enterKept, bool menuOpened, int afterNo, int afterYes) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            JournalShortlist card = ((OverviewSection)window.Page.SelectedSection!).Shortlist;
            Button edit = Row(window, first, "EditButton");
            edit.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            window.Click(edit);
            window.Settle();
            bool below = card.Rows.Single(row => row.Id == first).Editor is not null && window.Part<ContentControl>("EditorHost").IsEffectivelyVisible;
            window.Press(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            bool escaped = card.Editor is null;
            bool unsaved = window.Page.HasUnsavedWork;

            // One click on the row's line opens nothing; the second, a
            // double-click, opens the row's editor as Edit... does. The
            // clicks land past the end of the name, where the line is empty.
            TextBlock name = window.Part<ItemsControl>("ShortlistRows").GetVisualDescendants().OfType<TextBlock>()
                .First(block => block.Name == "ShortlistName" && block.DataContext is ShortlistRow row && row.Id == first);
            ClickAtItsEnd(window, name);
            bool afterOne = card.Editor is null;
            ClickAtItsEnd(window, name);
            window.Settle();
            bool doubled = afterOne && card.Editor?.CandidateId == first;
            window.Press(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            doubled &= card.Editor is null;

            // The last journal's reasons, which stay to be read back (the
            // first journal is removed below).
            Button editLast = Row(window, last, "EditButton");
            editLast.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            window.Click(editLast);
            window.Settle();
            TextBox notes = window.Part<TextBox>("CandidateNotesBox");
            notes.Text = "Kept with Enter.";
            notes.Focus();
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            bool kept = card.Editor is null && window.Page.Copy.Working.JournalShortlist.Single(item => item.Id == last).Notes == "Kept with Enter.";

            Button more = Row(window, last, "MoreButton");
            Row(window, last, "EditButton").Focus();
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Apps);
            Dispatcher.UIThread.RunJobs();
            bool opened = more.Flyout is MenuFlyout { IsOpen: true };
            more.Flyout?.Hide();
            Dispatcher.UIThread.RunJobs();

            card.Rows.Single(row => row.Id == last).MoveUpCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            _ = card.Rows.Single(row => row.Id == first).RemoveCommand.ExecuteAsync(null);
            window.Answer(Key.N);
            int no = card.Rows.Count;
            _ = card.Rows.Single(row => row.Id == first).RemoveCommand.ExecuteAsync(null);
            window.Answer(Key.Y);
            int yes = card.Rows.Count;
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (below, escaped, unsaved, doubled, kept, opened, no, yes);
        });

        Assert.IsTrue(underRow, "Edit... did not open the editor under its row.");
        Assert.IsTrue(escClosed, "Esc did not cancel the editor.");
        Assert.IsFalse(unsavedAfterEsc, "Esc kept what was typed.");
        Assert.IsTrue(doubleClicked, "A double-click on the row did not open its editor, or one click did.");
        Assert.IsTrue(enterKept, "Enter in Why this journal did not keep the change.");
        Assert.IsTrue(menuOpened, "The menu key did not open the row's menu.");
        Assert.AreEqual(afterNo - 1, afterYes, "Yes did not remove the journal, or No did.");
        Manuscript read = ReadBack(paper.Id);
        Assert.IsFalse(read.JournalShortlist.Any(item => item.Id == first), "The journal removed was read back.");
        Assert.AreEqual(last, read.JournalShortlist[^2].Id, "Move Up was not saved.");
        Assert.AreEqual("Kept with Enter.", read.JournalShortlist[^2].Notes, "The edited reasons were not saved.");
    }

    // Reasons written in 1.0.x with line breaks (its box took them with
    // Ctrl+Enter), of Windows or of Linux and macOS: the editor opens with
    // nothing changed, and keeping another change keeps the reasons as they
    // were, to the disk.
    [TestMethod]
    public void ReasonsWithLineBreaksOpenUnchangedAndAreKept()
    {
        const string Windows = "First reason.\r\nSecond reason.";
        const string Unix = "First reason.\nSecond reason.";
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Rerouting(session);
        Assert.IsGreaterThan(1, paper.JournalShortlist.Count, "The example's shortlist is too short for this test.");
        Guid first = paper.JournalShortlist[0].Id;
        Guid second = paper.JournalShortlist[1].Id;
        paper.JournalShortlist[0].Notes = Windows;
        paper.JournalShortlist[1].Notes = Unix;

        (bool[] untouched, string[] shown, bool[] closed, bool unsavedBefore) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            JournalShortlist card = ((OverviewSection)window.Page.SelectedSection!).Shortlist;
            bool unsaved = window.Page.HasUnsavedWork;
            List<bool> clean = [];
            List<string> texts = [];
            List<bool> gone = [];
            foreach (Guid id in (Guid[])[first, second])
            {
                Button edit = Row(window, id, "EditButton");
                edit.BringIntoView();
                Dispatcher.UIThread.RunJobs();
                window.Click(edit);
                window.Settle();
                TextBox notes = window.Part<TextBox>("CandidateNotesBox");
                notes.Focus();
                Dispatcher.UIThread.RunJobs();
                clean.Add(card.Editor is { HasInput: false } && !window.Page.HasUnsavedWork);
                texts.Add(notes.Text ?? string.Empty);
                window.Part<ComboBox>("CandidateStatusBox").SelectedIndex = (int)CandidateStatus.Backup;
                Dispatcher.UIThread.RunJobs();
                Button ok = window.Part<Button>("CandidateOk");
                ok.BringIntoView();
                Dispatcher.UIThread.RunJobs();
                window.Click(ok);
                Dispatcher.UIThread.RunJobs();
                gone.Add(card.Editor is null);
                window.Click(window.Part<Button>("Save"));
                window.WaitForSave();
                Dispatcher.UIThread.RunJobs();
            }

            return (clean.ToArray(), texts.ToArray(), gone.ToArray(), unsaved);
        });

        Assert.IsFalse(unsavedBefore, "The page opened with something unsaved.");
        CollectionAssert.AreEqual(new[] { true, true }, untouched, "An editor just opened holds a change: the box rewrote the reasons.");
        CollectionAssert.AreEqual(new[] { Windows, Unix }, shown, "The box does not show the reasons as they are stored.");
        CollectionAssert.AreEqual(new[] { true, true }, closed, "OK did not keep the journal.");
        Manuscript read = ReadBack(paper.Id);
        Assert.AreEqual(Windows, read.JournalShortlist.Single(item => item.Id == first).Notes, "The reasons' line break was lost.");
        Assert.AreEqual(Unix, read.JournalShortlist.Single(item => item.Id == second).Notes, "The reasons' line break was lost.");
        Assert.AreEqual(CandidateStatus.Backup, read.JournalShortlist.Single(item => item.Id == first).Status);
        Assert.AreEqual(CandidateStatus.Backup, read.JournalShortlist.Single(item => item.Id == second).Status);
    }

    // Enter on a question keeps the journal, as in today's window, and does
    // not tick the question; Space ticks it.
    [TestMethod]
    public void EnterOnAQuestionKeepsTheJournalAndSpaceTicksIt()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Rerouting(session);
        int listed = paper.JournalShortlist.Count;

        (bool ticked, bool closed, string[] names, string[][] checks) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            JournalShortlist card = ((OverviewSection)window.Page.SelectedSection!).Shortlist;
            Button add = window.Part<Button>("AddJournalButton");
            add.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            window.Click(add);
            window.Settle();
            Control host = window.Part<ContentControl>("NewEditorHost");
            Within<AutoCompleteBox>(host, "CandidateJournalBox").Text = Added;
            Dispatcher.UIThread.RunJobs();
            CheckBox[] boxes = [.. host.GetVisualDescendants().OfType<CheckBox>()];
            boxes[0].BringIntoView();
            boxes[0].Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Space);
            bool space = boxes[0].IsChecked == true;
            boxes[1].Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            return (
                space,
                card.Editor is null,
                window.Page.Copy.Working.JournalShortlist.Select(item => item.JournalName).ToArray(),
                window.Page.Copy.Working.JournalShortlist.Select(item => item.Checks.ToArray()).ToArray());
        });

        Assert.IsTrue(ticked, "Space did not tick the question.");
        Assert.IsTrue(closed, "Enter on a question did not keep the journal.");
        Assert.HasCount(listed + 1, names);
        Assert.AreEqual(Added, names[^1]);
        CollectionAssert.AreEqual(new[] { JournalChoiceGuide.TrustChecks[0].Id }, checks[^1], "Enter ticked the question it was pressed on.");
    }

    // Why this journal takes several lines, pasted or with Ctrl+Enter, as
    // 1.0.x's box does; Enter alone keeps the journal.
    [TestMethod]
    public void ReasonsTakeSeveralLines()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Rerouting(session);
        Guid first = paper.JournalShortlist[0].Id;
        paper.JournalShortlist[0].Notes = string.Empty;

        bool kept = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            JournalShortlist card = ((OverviewSection)window.Page.SelectedSection!).Shortlist;
            Button edit = Row(window, first, "EditButton");
            edit.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            window.Click(edit);
            window.Settle();
            TextBox notes = window.Part<TextBox>("CandidateNotesBox");
            notes.BringIntoView();
            notes.Focus();
            Dispatcher.UIThread.RunJobs();
            Task copied = window.Window.Clipboard!.SetTextAsync("One.\nTwo.");
            Assert.IsTrue(BoardWindow.WaitFor(() => copied.IsCompleted, PageWindow.Limit), "The clipboard took nothing.");
            notes.Paste();
            BoardWindow.WaitFor(() => notes.Text is { Length: > 8 }, TimeSpan.FromSeconds(2));
            window.Press(Key.Enter, RawInputModifiers.Control);
            Keyboard.Type(window.Window, "Three.");
            window.Press(Key.Enter);
            bool closed = card.Editor is null;
            window.Press(Key.S, RawInputModifiers.Control);
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return closed;
        });

        Assert.IsTrue(kept, "Enter did not keep the journal.");
        string read = ReadBack(paper.Id).JournalShortlist.Single(item => item.Id == first).Notes;
        CollectionAssert.AreEqual(new[] { "One.", "Two.", "Three." }, read.ReplaceLineEndings("\n").Split('\n'));
    }

    private static PageWindow Show(ILibrarySession session, Manuscript paper)
    {
        PageWindow window = PageWindow.Show(session);
        window.Go(new PageRequest(PageKey.Manuscript, paper.Id, OverviewSection.SectionKey));
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // The button of that name on the row of that journal.
    private static Button Row(PageWindow window, Guid id, string name) =>
        window.Part<ItemsControl>("ShortlistRows").GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(button => button.Name == name && button.DataContext is ShortlistRow row && row.Id == id)
        ?? throw new AssertFailedException($"No {name} shows for the journal.");

    // A press and release of the left button just inside the control's right
    // edge, where a short text leaves its line empty.
    private static void ClickAtItsEnd(PageWindow window, Control control)
    {
        Point at = control.TranslatePoint(new Point(control.Bounds.Width - 6, control.Bounds.Height / 2), window.Window)
            ?? throw new AssertFailedException($"{control.Name} is not in the window.");
        window.Window.MouseMove(at, RawInputModifiers.None);
        window.Window.MouseDown(at, MouseButton.Left, RawInputModifiers.None);
        window.Window.MouseUp(at, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    // A control of that name under the part given.
    private static T Within<T>(Control part, string name)
        where T : Control =>
        part.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"{part.Name} has no {typeof(T).Name} named {name}.");

    // The example's manuscript whose submission was rejected, with its shortlist.
    private static Manuscript Rerouting(ILibrarySession session) =>
        session.Manuscripts.FirstOrDefault(item => item.JournalShortlist.Count > 0 && JournalShortlistService.RerouteOfferFor(item, CoreClock.Now.Date) is not null)
        ?? throw new AssertFailedException("The example has no rejected manuscript with a shortlist.");

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // The record as a new session reads it from the disk.
    private Manuscript ReadBack(Guid id)
    {
        using var again = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        again.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return again.Manuscripts.Single(manuscript => manuscript.Id == id);
    }
}
