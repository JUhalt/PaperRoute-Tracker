using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Deadlines;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Responses;

// Build 12 (#427, REVIEWS) in the window: the Reviewer Responses tab under
// the selected submission, shown by the app's own shell over the example
// library, written to a folder of the test's own and read through the
// session (DiskLibrarySession). Its parts and names; a comment added, one
// edited by a double-click and kept with Enter, one removed after the
// question, and the order changed, each saved and read back from the disk by
// a new session; Esc in the editor; Show status; Export Markdown...'s panel
// with the core's text, saved through the window's picker and closed with
// Esc; and the Deadlines page's Open landing on the tab. A save writes that
// folder only, under the assembly's storage guard.
[TestClass]
public sealed class ReviewerResponsesViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialReviews-" + Guid.NewGuid().ToString("N"));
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

    // The tab's filter, count and addressed line, a row per comment named
    // as today's list reads it, the first one's details, and the buttons by
    // their names; the Editorial History is not shown under this tab.
    [TestMethod]
    public void TheExampleShowsItsReviewerResponses()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ResponsesSurfaces.WithComments(session);
        JournalSubmission latest = ResponsesSurfaces.Latest(paper);

        (string listName, string[] rows, string count, string addressed, string details, string detailsName, string filter, string[] names, bool addOn, bool exportOn, bool decisionsShown) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            ShowTab(window);
            ListBox list = window.Part<ListBox>("ResponseList");
            return (
                AutomationProperties.GetName(list) ?? string.Empty,
                list.GetVisualDescendants().OfType<ListBoxItem>().Select(item => AutomationProperties.GetName(item) ?? string.Empty).ToArray(),
                window.Part<TextBlock>("ResponseCount").Text ?? string.Empty,
                window.Part<TextBlock>("ResponseAddressed").Text ?? string.Empty,
                window.Part<TextBox>("ResponseDetails").Text ?? string.Empty,
                AutomationProperties.GetName(window.Part<TextBox>("ResponseDetails")) ?? string.Empty,
                AutomationProperties.GetName(window.Part<ComboBox>("ResponseFilterBox")) ?? string.Empty,
                new[] { "AddResponseButton", "EditResponseButton", "RemoveResponseButton", "MoveUpResponseButton", "MoveDownResponseButton" }
                    .Select(name => AutomationProperties.GetName(window.Part<Button>(name)) ?? string.Empty).ToArray(),
                window.Part<Button>("AddResponseButton").IsEffectivelyEnabled,
                window.Part<Button>("ExportResponsesButton").IsEffectivelyEnabled,
                window.Part<Control>("DecisionsPanel").IsEffectivelyVisible);
        });

        Assert.AreEqual("Reviewer comments", listName);
        CollectionAssert.AreEqual(latest.ReviewerResponses.Select(ResponseTexts.RowName).ToArray(), rows);
        Assert.AreEqual(ResponseTexts.Count(latest.ReviewerResponses.Count, latest.ReviewerResponses.Count), count);
        int done = latest.ReviewerResponses.Count(item => item.Status is ReviewerResponseStatus.Addressed or ReviewerResponseStatus.NotApplicable);
        Assert.AreEqual(ResponseTexts.Addressed(done, latest.ReviewerResponses.Count), addressed);
        Assert.AreEqual(ResponseTexts.Details(latest, latest.ReviewerResponses[0]), details);
        Assert.AreEqual("Selected reviewer comment details", detailsName);
        Assert.AreEqual("Filter response status", filter);
        CollectionAssert.AreEqual(new[] { "Add reviewer comment", "Edit reviewer comment", "Remove reviewer comment", "Move reviewer comment up", "Move reviewer comment down" }, names);
        Assert.IsTrue(addOn);
        Assert.IsTrue(exportOn);
        Assert.IsFalse(decisionsShown, "The Editorial History shows under the Reviewer Responses tab.");
    }

    // Add Comment..., its fields typed, kept with Save Comment, then the
    // page's Save: a new session reads the comment back from the disk.
    [TestMethod]
    public void AnAddedCommentIsSavedAndReadBackFromTheDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ResponsesSurfaces.WithComments(session);
        JournalSubmission latest = ResponsesSurfaces.Latest(paper);
        HashSet<Guid> before = [.. latest.ReviewerResponses.Select(item => item.Id)];

        (bool editorShown, bool listShown, bool tabsOn, string heading, bool kept) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            ShowTab(window);
            ClickInView(window, window.Part<Button>("AddResponseButton"));
            Dispatcher.UIThread.RunJobs();
            bool shown = window.Part<Border>("ResponseEditorHost").IsEffectivelyVisible;
            bool list = window.Part<ListBox>("ResponseList").IsEffectivelyVisible;
            bool tabs = window.Part<TabStrip>("DetailTabs").IsEffectivelyEnabled;
            string title = window.Part<TextBlock>("ResponseHeading").Text ?? string.Empty;
            window.Part<ComboBox>("ResponseDecisionBox").SelectedIndex = 0;
            window.Part<NumericUpDown>("ResponseRoundBox").Value = 2;
            window.Part<TextBox>("ResponseReviewerBox").Text = "Reviewer 3";
            window.Part<ComboBox>("ResponseStatusBox").SelectedIndex = 1;
            window.Part<TextBox>("ResponseCommentBox").Text = "Read back from the disk.";
            window.Part<TextBox>("ResponseDraftBox").Text = "A draft to read back.";
            window.Part<TextBox>("ResponseLocationBox").Text = "Methods";
            window.Part<TextBox>("ResponseNotesBox").Text = "A note.";
            Dispatcher.UIThread.RunJobs();
            Button save = window.Part<Button>("ResponseSave");
            save.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            window.Click(save);
            Dispatcher.UIThread.RunJobs();
            bool closed = Section(window).Responses.Editor is null;
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (shown, list, tabs, title, closed);
        });

        Assert.IsTrue(editorShown, "Add Comment... did not show the editor.");
        Assert.IsFalse(listShown, "The list stayed beside the editor.");
        Assert.IsFalse(tabsOn, "The tabs stayed on while the editor is open.");
        Assert.AreEqual("Add Reviewer Comment", heading);
        Assert.IsTrue(kept, "Save Comment did not keep the comment.");
        JournalSubmission read = ReadBack(paper.Id).Submissions.Single(item => item.Id == latest.Id);
        ReviewerResponseItem added = read.ReviewerResponses.Single(item => !before.Contains(item.Id));
        Assert.AreEqual(read.Decisions[0].Id, added.DecisionId);
        Assert.AreEqual(2, added.RevisionRoundNumber);
        Assert.AreEqual("Reviewer 3", added.ReviewerLabel);
        Assert.AreEqual(ReviewerResponseStatus.InProgress, added.Status);
        Assert.AreEqual("Read back from the disk.", added.CommentText);
        Assert.AreEqual("A draft to read back.", added.ResponseText);
        Assert.AreEqual("Methods", added.ManuscriptLocation);
        Assert.AreEqual("A note.", added.Notes);
    }

    // A double-click on a row edits it, Enter in a one-line field keeps it;
    // Remove asks in the question window: No keeps, Yes takes out; Move
    // Down changes the order. The page's Save writes all three, and a new
    // session reads them back from the disk.
    [TestMethod]
    public void AnEditARemovalAndAMoveAreReadBackFromTheDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ResponsesSurfaces.WithComments(session);
        JournalSubmission latest = ResponsesSurfaces.Latest(paper);
        List<Guid> order = [.. latest.ReviewerResponses.Select(item => item.Id)];
        Guid edited = order[0];
        Guid removed = order[^1];

        (Guid? editing, bool keptByEnter, int afterNo, int afterYes) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            ShowTab(window);
            ReviewerResponsesList responses = Section(window).Responses;
            ListBox list = window.Part<ListBox>("ResponseList");
            list.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            ListBoxItem row = list.GetVisualDescendants().OfType<ListBoxItem>().First();
            window.Click(row);
            Dispatcher.UIThread.RunJobs();
            window.Click(row);
            Dispatcher.UIThread.RunJobs();
            Guid? open = responses.Editor?.ItemId;
            TextBox reviewer = window.Part<TextBox>("ResponseReviewerBox");
            reviewer.Focus(NavigationMethod.Tab);
            reviewer.Text = "Reviewer One";
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            bool kept = responses.Editor is null;

            responses.SelectedRow = responses.Rows.Single(item => item.Id == removed);
            Dispatcher.UIThread.RunJobs();
            ClickInView(window, window.Part<Button>("RemoveResponseButton"));
            window.Answer(Key.N);
            int no = responses.Rows.Count;
            ClickInView(window, window.Part<Button>("RemoveResponseButton"));
            window.Answer(Key.Y);
            int yes = responses.Rows.Count;

            responses.SelectedRow = responses.Rows.Single(item => item.Id == edited);
            Dispatcher.UIThread.RunJobs();
            ClickInView(window, window.Part<Button>("MoveDownResponseButton"));
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (open, kept, no, yes);
        });

        Assert.AreEqual(edited, editing, "The double-click did not edit the row.");
        Assert.IsTrue(keptByEnter, "Enter did not keep the comment.");
        Assert.AreEqual(order.Count, afterNo, "No removed the comment.");
        Assert.AreEqual(order.Count - 1, afterYes, "Yes did not remove the comment.");
        List<ReviewerResponseItem> read = ReadBack(paper.Id).Submissions.Single(item => item.Id == latest.Id).ReviewerResponses;
        Assert.IsFalse(read.Any(item => item.Id == removed), "The comment removed is still on the disk.");
        Assert.AreEqual("Reviewer One", read.Single(item => item.Id == edited).ReviewerLabel);
        CollectionAssert.AreEqual(new[] { order[1], order[0] }.Concat(order.Skip(2).Take(order.Count - 3)).ToArray(), read.Select(item => item.Id).ToArray(), "Move Down did not reach the disk.");
    }

    // Move Down in the window leaves the comment moved selected, in the
    // list too, so a second Move Down moves the same comment again, as
    // today's matrix kept its selection (RefreshItems(item.Id)).
    [TestMethod]
    public void TheCommentMovedDownStaysSelectedInTheWindow()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ResponsesSurfaces.WithComments(session);
        JournalSubmission latest = ResponsesSurfaces.Latest(paper);
        Guid moved = latest.ReviewerResponses[0].Id;
        int moves = Math.Min(2, latest.ReviewerResponses.Count - 1);
        Assert.IsGreaterThan(0, moves, "The example's submission needs two reviewer comments.");

        (Guid? inModel, Guid? inList, int at) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            ShowTab(window);
            ReviewerResponsesList responses = Section(window).Responses;
            responses.SelectedRow = responses.Rows.Single(item => item.Id == moved);
            Dispatcher.UIThread.RunJobs();
            for (int move = 0; move < moves; move++)
            {
                ClickInView(window, window.Part<Button>("MoveDownResponseButton"));
                Dispatcher.UIThread.RunJobs();
            }

            JournalSubmission working = window.Page.Copy.Working.Submissions.Single(item => item.Id == latest.Id);
            return (
                responses.SelectedRow?.Id,
                (window.Part<ListBox>("ResponseList").SelectedItem as ResponseRow)?.Id,
                working.ReviewerResponses.FindIndex(item => item.Id == moved));
        });

        Assert.AreEqual(moved, inModel, "The comment moved is not the one selected.");
        Assert.AreEqual(moved, inList, "The list does not show the comment moved as selected.");
        Assert.AreEqual(moves, at, "Each Move Down did not move the same comment.");
    }

    // The round typed into its box with the keyboard, then Enter there: the
    // comment is kept with the round typed, and the page's Save writes it.
    [TestMethod]
    public void TheRoundTypedIsKeptWithEnterAndReadBackFromTheDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ResponsesSurfaces.WithComments(session);
        JournalSubmission latest = ResponsesSurfaces.Latest(paper);
        HashSet<Guid> before = [.. latest.ReviewerResponses.Select(item => item.Id)];

        bool kept = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            ShowTab(window);
            ClickInView(window, window.Part<Button>("AddResponseButton"));
            Dispatcher.UIThread.RunJobs();
            window.Part<ComboBox>("ResponseDecisionBox").SelectedIndex = 0;
            window.Part<TextBox>("ResponseReviewerBox").Text = "Reviewer 9";
            window.Part<TextBox>("ResponseCommentBox").Text = "The round is typed.";
            Dispatcher.UIThread.RunJobs();
            TextBox round = window.Part<NumericUpDown>("ResponseRoundBox").GetVisualDescendants().OfType<TextBox>().First();
            round.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            round.Focus(NavigationMethod.Tab);
            round.SelectAll();
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(window.Window, "4");
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            bool closed = Section(window).Responses.Editor is null;
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return closed;
        });

        Assert.IsTrue(kept, "Enter in the round's box did not keep the comment.");
        ReviewerResponseItem added = ReadBack(paper.Id).Submissions.Single(item => item.Id == latest.Id).ReviewerResponses.Single(item => !before.Contains(item.Id));
        Assert.AreEqual(4, added.RevisionRoundNumber, "The round typed did not reach the disk.");
        Assert.AreEqual("Reviewer 9", added.ReviewerLabel);
    }

    // With the export panel open the submissions list and the tabs are off,
    // as under an open editor, and Close brings them back.
    [TestMethod]
    public void TheExportPanelHoldsTheListAndTheTabs()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ResponsesSurfaces.WithComments(session);

        (bool listOn, bool tabsOn, bool listBack, bool tabsBack) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            ShowTab(window);
            ClickInView(window, window.Part<Button>("ExportResponsesButton"));
            Dispatcher.UIThread.RunJobs();
            bool list = window.Part<ListBox>("SubmissionList").IsEffectivelyEnabled;
            bool tabs = window.Part<TabStrip>("DetailTabs").IsEffectivelyEnabled;
            ClickInView(window, window.Part<Button>("ResponseExportClose"));
            Dispatcher.UIThread.RunJobs();
            return (list, tabs, window.Part<ListBox>("SubmissionList").IsEffectivelyEnabled, window.Part<TabStrip>("DetailTabs").IsEffectivelyEnabled);
        });

        Assert.IsFalse(listOn, "The submissions list stayed on under the export panel.");
        Assert.IsFalse(tabsOn, "The tabs stayed on under the export panel.");
        Assert.IsTrue(listBack, "Close did not bring the submissions list back.");
        Assert.IsTrue(tabsBack, "Close did not bring the tabs back.");
    }

    // Esc in the editor is its Cancel: nothing is kept, and the list is
    // shown again with the tabs on.
    [TestMethod]
    public void EscCancelsTheCommentEditor()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ResponsesSurfaces.WithComments(session);

        (bool closed, bool listBack, bool tabsOn, bool unsaved) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            ShowTab(window);
            ClickInView(window, window.Part<Button>("AddResponseButton"));
            Dispatcher.UIThread.RunJobs();
            TextBox comment = window.Part<TextBox>("ResponseCommentBox");
            comment.Focus();
            comment.Text = "Typed and dropped.";
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            return (Section(window).Responses.Editor is null, window.Part<ListBox>("ResponseList").IsEffectivelyVisible, window.Part<TabStrip>("DetailTabs").IsEffectivelyEnabled, window.Page.HasUnsavedWork);
        });

        Assert.IsTrue(closed, "Esc did not cancel the editor.");
        Assert.IsTrue(listBack, "The list did not come back.");
        Assert.IsTrue(tabsOn, "The tabs stayed off.");
        Assert.IsFalse(unsaved, "Esc kept what was typed.");
    }

    // Show status in the window: one status's rows, Move Up and Move Down
    // off; All statuses brings every row back.
    [TestMethod]
    public void ShowStatusFiltersTheRows()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ResponsesSurfaces.WithComments(session);
        JournalSubmission latest = ResponsesSurfaces.Latest(paper);
        ReviewerResponseStatus status = latest.ReviewerResponses[0].Status;

        (int filtered, bool upOn, bool downOn, string count, int all) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            ShowTab(window);
            ComboBox filter = window.Part<ComboBox>("ResponseFilterBox");
            filter.SelectedItem = ResponseTexts.Filters.Single(choice => choice.Status == status);
            Dispatcher.UIThread.RunJobs();
            ListBox list = window.Part<ListBox>("ResponseList");
            int shown = list.ItemCount;
            bool up = window.Part<Button>("MoveUpResponseButton").IsEffectivelyEnabled;
            bool down = window.Part<Button>("MoveDownResponseButton").IsEffectivelyEnabled;
            string text = window.Part<TextBlock>("ResponseCount").Text ?? string.Empty;
            filter.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            return (shown, up, down, text, list.ItemCount);
        });

        int expected = latest.ReviewerResponses.Count(item => item.Status == status);
        Assert.AreEqual(expected, filtered);
        Assert.IsFalse(upOn, "Move Up is on under one status.");
        Assert.IsFalse(downOn, "Move Down is on under one status.");
        Assert.AreEqual(ResponseTexts.Count(expected, latest.ReviewerResponses.Count), count);
        Assert.AreEqual(latest.ReviewerResponses.Count, all);
    }

    // Export Markdown...: the panel in place of the list, its box holding the
    // core's text with the keyboard at its start; Save Markdown... writes
    // the file the window's picker gives; Esc closes the panel.
    [TestMethod]
    public void ExportShowsTheCoresTextAndSavesThroughThePicker()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ResponsesSurfaces.WithComments(session);
        JournalSubmission latest = ResponsesSurfaces.Latest(paper);
        string expected = ReviewerResponseExportService.ExportMarkdown(paper, latest);
        string target = Path.Combine(_root, "Exported responses.md");

        (bool panelShown, bool listShown, string text, string focused, int caret, string heading, bool closed, bool listBack) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Board.Shell.WindowDialogs = new SavePicker(target);
            ShowTab(window);
            ClickInView(window, window.Part<Button>("ExportResponsesButton"));
            Dispatcher.UIThread.RunJobs();
            bool shown = window.Part<Border>("ResponseExportHost").IsEffectivelyVisible;
            bool list = window.Part<ListBox>("ResponseList").IsEffectivelyVisible;
            TextBox box = window.Part<TextBox>("ResponseMarkdownBox");
            string markdown = box.Text ?? string.Empty;
            Assert.IsFalse(Section(window).Responses.Export!.HasInput, "The box alone changed the text: the page would ask to save it.");
            string at = window.FocusedId;
            int caretAt = box.CaretIndex;
            Button save = window.Part<Button>("ResponseSaveMarkdown");
            save.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            window.Click(save);
            Assert.IsTrue(BoardWindow.WaitFor(() => File.Exists(target), PageWindow.Limit), "Save Markdown... wrote no file.");
            Dispatcher.UIThread.RunJobs();
            string title = window.Part<TextBlock>("ResponseExportHeading").Text ?? string.Empty;
            box.Focus();
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            return (shown, list, markdown, at, caretAt, title, Section(window).Responses.Export is null, window.Part<ListBox>("ResponseList").IsEffectivelyVisible);
        });

        Assert.IsTrue(panelShown, "Export Markdown... did not show the panel.");
        Assert.IsFalse(listShown, "The list stayed beside the export panel.");
        Assert.AreEqual(expected, text);
        Assert.AreEqual("Manuscript.Responses.Markdown", focused, "The keyboard is not in the export's box.");
        Assert.AreEqual(0, caret, "The caret is not at the start of the export.");
        Assert.AreEqual(expected, File.ReadAllText(target));
        Assert.AreEqual("Export Reviewer Responses — Saved", heading);
        Assert.IsTrue(closed, "Esc did not close the export panel.");
        Assert.IsTrue(listBack, "The list did not come back.");
    }

    // The Deadlines page's Open on a revision with reviewer comments lands
    // on that submission's Reviewer Responses, as today's showResponses.
    [TestMethod]
    public void OpenFromTheDeadlinesLandsOnTheReviewerResponses()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ResponsesSurfaces.WithComments(session);

        (bool found, string section, Guid? submission, int tab, bool panelShown) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            window.Go(PageRequest.ForPage(PageKey.Deadlines));
            var deadlines = window.Board.Shell.Navigator.CurrentPage as DeadlinesViewModel
                ?? throw new AssertFailedException("The Deadlines page is not shown.");
            DeadlineRowViewModel? row = deadlines.Rows.FirstOrDefault(item => item.Kind == DeadlineKind.Revision && item.Item.ManuscriptId == paper.Id && item.Item.ProgressTotal > 0);
            if (row is null)
            {
                return (false, string.Empty, (Guid?)null, -1, false);
            }

            Task run = row.Action(DeadlineActionKind.Open).RunCommand.ExecuteAsync(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, PageWindow.Limit), "Open did not finish.");
            Dispatcher.UIThread.RunJobs();
            SubmissionsSection shown = Section(window);
            return (true, window.Page.SelectedSection?.Key ?? string.Empty, shown.SelectedRow?.Id, shown.DetailTab, window.Part<Control>("ResponsesPanel").IsEffectivelyVisible);
        });

        Assert.IsTrue(found, "The example's Deadlines page has no revision row with reviewer comments for this manuscript.");
        Assert.AreEqual(SubmissionsSection.SectionKey, section);
        Assert.AreEqual(ResponsesSurfaces.Latest(paper).Id, submission);
        Assert.AreEqual(SubmissionsSection.ResponsesTab, tab);
        Assert.IsTrue(panelShown, "The Reviewer Responses are not shown.");
    }

    private static PageWindow Show(ILibrarySession session, Manuscript paper)
    {
        PageWindow window = PageWindow.Show(session);
        window.Go(new PageRequest(PageKey.Manuscript, paper.Id, SubmissionsSection.SectionKey));
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // Clicks the Reviewer Responses tab, as a person does.
    private static void ShowTab(PageWindow window)
    {
        TabStripItem tab = window.Part<TabStripItem>("ReviewerResponsesTab");
        tab.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        window.Click(tab);
        Dispatcher.UIThread.RunJobs();
        Assert.AreEqual(SubmissionsSection.ResponsesTab, Section(window).DetailTab, "The click did not show the Reviewer Responses tab.");
    }

    // Brings the control into view first, so the click lands on it, as a
    // person scrolls to a button before clicking it.
    private static void ClickInView(PageWindow window, Control control)
    {
        control.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        window.Click(control);
    }

    private static SubmissionsSection Section(PageWindow window) => (SubmissionsSection)window.Page.SelectedSection!;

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

    // The window's save picker, which gives the path set.
    private sealed class SavePicker(string path) : IWindowDialogs
    {
        public Task<string?> ChooseReviewerResponsesFileAsync(string suggestedName) => Task.FromResult<string?>(path);
    }
}
