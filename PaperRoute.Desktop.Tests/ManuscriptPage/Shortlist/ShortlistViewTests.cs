using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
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

        (bool underRow, bool escClosed, bool unsavedAfterEsc, bool enterKept, bool menuOpened, int afterNo, int afterYes) = Headless.Run(() =>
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

            window.Click(Row(window, first, "EditButton"));
            window.Settle();
            TextBox notes = window.Part<TextBox>("CandidateNotesBox");
            notes.Text = "Kept with Enter.";
            notes.Focus();
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            bool kept = card.Editor is null && window.Page.Copy.Working.JournalShortlist.Single(item => item.Id == first).Notes == "Kept with Enter.";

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
            return (below, escaped, unsaved, kept, opened, no, yes);
        });

        Assert.IsTrue(underRow, "Edit... did not open the editor under its row.");
        Assert.IsTrue(escClosed, "Esc did not cancel the editor.");
        Assert.IsFalse(unsavedAfterEsc, "Esc kept what was typed.");
        Assert.IsTrue(enterKept, "Enter in Why this journal did not keep the change.");
        Assert.IsTrue(menuOpened, "The menu key did not open the row's menu.");
        Assert.AreEqual(afterNo - 1, afterYes, "Yes did not remove the journal, or No did.");
        Manuscript read = ReadBack(paper.Id);
        Assert.IsFalse(read.JournalShortlist.Any(item => item.Id == first), "The journal removed was read back.");
        Assert.AreEqual(last, read.JournalShortlist[^2].Id, "Move Up was not saved.");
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
