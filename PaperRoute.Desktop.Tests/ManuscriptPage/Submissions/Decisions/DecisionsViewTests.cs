using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Decisions;

// Build 12 (#427, DECISIONS) in the window: the Editorial History under the
// selected submission and the Overview's Set / Edit..., shown by the app's
// own shell over the example library, written to a folder of the test's own
// and read through the session (DiskLibrarySession). Its parts and names, a
// decision added and one deleted after the question, each saved and read
// back from the disk by a new session, and Esc in the editor. A save writes
// that folder only, under the assembly's storage guard.
[TestClass]
public sealed class DecisionsViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialDecisions-" + Guid.NewGuid().ToString("N"));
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

    // The tab's help line, its buttons and their names, a row per decision
    // named as today's list reads it, and the details box; Edit and Delete
    // show once a row is selected, with its details.
    [TestMethod]
    public void TheExampleShowsItsEditorialHistory()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = WithDecisions(session);
        JournalSubmission latest = Latest(paper);

        (string help, string listName, string[] rows, string detailsName, string addName, bool addOn, bool editShownBefore, bool editShownAfter, string details) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, SubmissionsSection.SectionKey);
            ListBox list = window.Part<ListBox>("DecisionList");
            bool before = window.Part<Button>("EditDecisionButton").IsEffectivelyVisible;
            list.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            return (
                window.Part<TextBlock>("DecisionHelp").Text ?? string.Empty,
                AutomationProperties.GetName(list) ?? string.Empty,
                list.GetVisualDescendants().OfType<ListBoxItem>().Select(item => AutomationProperties.GetName(item) ?? string.Empty).ToArray(),
                AutomationProperties.GetName(window.Part<TextBox>("DecisionDetails")) ?? string.Empty,
                AutomationProperties.GetName(window.Part<Button>("AddDecisionButton")) ?? string.Empty,
                window.Part<Button>("AddDecisionButton").IsEffectivelyEnabled,
                before,
                window.Part<Button>("EditDecisionButton").IsEffectivelyVisible,
                window.Part<TextBox>("DecisionDetails").Text ?? string.Empty);
        });

        Assert.AreEqual(DecisionTexts.SelectHelp, help);
        Assert.AreEqual("Editorial history", listName);
        CollectionAssert.AreEqual(latest.Decisions.Select(DecisionTexts.Row).ToArray(), rows);
        Assert.AreEqual("Selected decision details", detailsName);
        Assert.AreEqual("Add Decision", addName);
        Assert.IsTrue(addOn);
        Assert.IsFalse(editShownBefore, "Edit Decision shows with no decision selected.");
        Assert.IsTrue(editShownAfter, "Edit Decision does not show with a decision selected.");
        Assert.AreEqual(DecisionTexts.Details(latest.Decisions[0]), details);
    }

    // + Add Decision, a decision, a deadline and notes, kept with Add
    // Decision, then the page's Save: a new session reads the decision back
    // from the disk, stamped as created.
    [TestMethod]
    public void AnAddedDecisionIsSavedAndReadBackFromTheDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = WithDecisions(session);
        JournalSubmission latest = Latest(paper);
        HashSet<Guid> before = [.. latest.Decisions.Select(item => item.Id)];

        (bool editorShown, bool listShown, string heading, bool kept) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, SubmissionsSection.SectionKey);
            window.Click(window.Part<Button>("AddDecisionButton"));
            Dispatcher.UIThread.RunJobs();
            bool shown = window.Part<Border>("DecisionEditorHost").IsEffectivelyVisible;
            bool list = window.Part<ListBox>("DecisionList").IsEffectivelyVisible;
            Control editor = window.Part<Border>("DecisionEditorHost");
            string title = Within<TextBlock>(editor, "DecisionHeading").Text ?? string.Empty;
            Within<ComboBox>(editor, "DecisionBox").SelectedIndex = 4;
            Within<CheckBox>(editor, "DecisionDeadlineSetBox").IsChecked = true;
            Within<TextBox>(editor, "DecisionNotesBox").Text = "Read back from the disk.";
            Dispatcher.UIThread.RunJobs();
            Button save = Within<Button>(editor, "DecisionSave");
            save.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            window.Click(save);
            Dispatcher.UIThread.RunJobs();
            bool closed = ((SubmissionsSection)window.Page.SelectedSection!).Decisions.Editor is null;
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (shown, list, title, closed);
        });

        Assert.IsTrue(editorShown, "+ Add Decision did not show the editor.");
        Assert.IsFalse(listShown, "The list stayed beside the editor.");
        Assert.AreEqual("Record Editorial Decision", heading);
        Assert.IsTrue(kept, "Add Decision did not keep the decision.");
        EditorialDecisionEvent added = ReadBack(paper.Id).Submissions.Single(item => item.Id == latest.Id).Decisions.Single(item => !before.Contains(item.Id));
        Assert.AreEqual(EditorialDecision.MinorRevision, added.Decision);
        Assert.AreEqual("Read back from the disk.", added.Notes);
        Assert.IsNotNull(added.RevisionDeadline, "The deadline ticked was not kept.");
        Assert.IsNotNull(added.RecordedAtUtc, "The decision was not stamped as created.");
    }

    // Delete Decision asks in the question window: No keeps it; Yes takes it
    // out, and the page's Save writes that to the disk. The decision deleted
    // is one added and saved first, as the example's decisions have reviewer
    // responses, which keep them.
    [TestMethod]
    public void ADeletedDecisionIsGoneFromTheDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = WithDecisions(session);
        JournalSubmission latest = Latest(paper);
        int count = latest.Decisions.Count;
        Guid gone = Guid.Empty;

        (int afterNo, int afterYes) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, SubmissionsSection.SectionKey);
            var section = (SubmissionsSection)window.Page.SelectedSection!;
            section.Decisions.AddCommand.Execute(null);
            section.Decisions.Editor!.SaveCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            gone = section.Decisions.SelectedRow?.Id ?? throw new AssertFailedException("The decision added is not selected.");
            window.Part<ListBox>("DecisionList").SelectedIndex = section.Decisions.Rows.Count - 1;
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("DeleteDecisionButton"));
            window.Answer(Key.N);
            int no = section.Decisions.Rows.Count;
            window.Click(window.Part<Button>("DeleteDecisionButton"));
            window.Answer(Key.Y);
            int yes = section.Decisions.Rows.Count;
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (no, yes);
        });

        Assert.AreEqual(count + 1, afterNo, "No deleted the decision.");
        Assert.AreEqual(count, afterYes, "Yes did not delete the decision.");
        Assert.IsFalse(ReadBack(paper.Id).Submissions.Single(item => item.Id == latest.Id).Decisions.Any(item => item.Id == gone), "The decision deleted is still on the disk.");
    }

    // Issue 368, case 2, for a decision, in the window: In Press chosen in
    // the Current stage box of a manuscript Under Review, and Save; the
    // acceptance that stage needs chosen in the new decision and kept with
    // Record and Save. Back on the Overview, the stage box shows In Press,
    // the stage saved, not Accepted, the stage of the step recorded (1.0.x's
    // fault), and a new session reads In Press and the decision from the disk.
    [TestMethod]
    public void Issue368TheStageBoxShowsTheStageSavedAfterADecisionIsRecorded()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.FirstOrDefault(item => item.Location == ManuscriptLocation.Pipeline && item.CurrentStage == PaperStage.UnderReview && item.Submissions.Count > 0)
            ?? throw new AssertFailedException("The example has no Pipeline manuscript Under Review.");
        JournalSubmission latest = Latest(paper);
        HashSet<Guid> before = [.. latest.Decisions.Select(item => item.Id)];

        (string[] steps, string chosen, PaperStage? selected, string shown) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            var steps = new List<string>();
            ComboBox box = window.Part<ComboBox>("StageBox");
            StageChoice inPress = ((OverviewSection)window.Page.SelectedSection!).Stages.Single(choice => choice.Stage == PaperStage.InPress);
            box.SelectedItem = inPress;
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("Save"));
            window.Settle();

            var section = (SubmissionsSection)window.Page.SelectedSection!;
            Control editor = window.Part<Border>("DecisionEditorHost");
            Button record = Within<Button>(editor, "DecisionSave");
            steps.Add($"stopped on {section.Decisions.Editor?.Kind.ToString() ?? "no editor"}, {record.Content}");
            Within<ComboBox>(editor, "DecisionBox").SelectedItem = DecisionTexts.Choices.Single(choice => choice.Decision == EditorialDecision.Accepted);
            Dispatcher.UIThread.RunJobs();
            record.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            window.Click(record);
            window.Settle();
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            steps.Add($"editor {(section.Decisions.Editor is null ? "closed" : "open")}, unsaved {window.Page.HasUnsavedWork}" +
                string.Concat(window.Page.Problems.Select(problem => ", problem: " + problem.Message)));

            window.ClickTab("Overview");
            steps.Add("on " + (AutomationProperties.GetName(window.SelectedTab()) ?? string.Empty));
            ComboBox shownBox = window.Part<ComboBox>("StageBox");
            return (steps.ToArray(), inPress.Name, (shownBox.SelectedItem as StageChoice)?.Stage, PageWindow.Shown(shownBox));
        });

        CollectionAssert.AreEqual(new[] { $"stopped on {DecisionEditorKind.Required}, {DecisionTexts.RecordAndSaveText}", "editor closed, unsaved False", "on Overview" }, steps,
            "Found: " + string.Join(" | ", steps));
        Assert.AreEqual(PaperStage.InPress, selected, "The stage box does not hold the stage saved.");
        Assert.AreEqual(chosen, shown, "The stage box does not show the stage saved.");
        Manuscript read = ReadBack(paper.Id);
        Assert.AreEqual(PaperStage.InPress, read.CurrentStage);
        Assert.AreEqual(EditorialDecision.Accepted, read.Submissions.Single(item => item.Id == latest.Id).Decisions.Single(item => !before.Contains(item.Id)).Decision);
    }

    // A double-click on a row edits it, as today's list did; one click
    // selects it only.
    [TestMethod]
    public void ADoubleClickOnARowEditsIt()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = WithDecisions(session);
        Guid first = Latest(paper).Decisions[0].Id;

        (bool afterOne, Guid? editing) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, SubmissionsSection.SectionKey);
            var section = (SubmissionsSection)window.Page.SelectedSection!;
            ListBox list = window.Part<ListBox>("DecisionList");
            list.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            ListBoxItem row = list.GetVisualDescendants().OfType<ListBoxItem>().First();
            window.Click(row);
            Dispatcher.UIThread.RunJobs();
            bool one = section.Decisions.Editor is not null;
            window.Click(row);
            Dispatcher.UIThread.RunJobs();
            return (one, section.Decisions.Editor?.DecisionId);
        });

        Assert.IsFalse(afterOne, "One click opened the editor.");
        Assert.AreEqual(first, editing, "The double-click did not edit the row.");
    }

    // Esc in the editor is its Cancel: nothing is kept, and the list and
    // details are shown again.
    [TestMethod]
    public void EscCancelsTheDecisionEditor()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = WithDecisions(session);

        (bool closed, bool listBack, bool unsaved) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, SubmissionsSection.SectionKey);
            window.Click(window.Part<Button>("AddDecisionButton"));
            Dispatcher.UIThread.RunJobs();
            TextBox notes = Within<TextBox>(window.Part<Border>("DecisionEditorHost"), "DecisionNotesBox");
            notes.Focus();
            notes.Text = "Typed and dropped.";
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            var section = (SubmissionsSection)window.Page.SelectedSection!;
            return (section.Decisions.Editor is null, window.Part<ListBox>("DecisionList").IsEffectivelyVisible, window.Page.HasUnsavedWork);
        });

        Assert.IsTrue(closed, "Esc did not cancel the editor.");
        Assert.IsTrue(listBack, "The list did not come back.");
        Assert.IsFalse(unsaved, "Esc kept what was typed.");
    }

    // The Overview's Revision deadline line: Set / Edit... beside the date on
    // the Revision stage, which opens the decision editor under the line.
    [TestMethod]
    public void TheOverviewsDeadlineOpensTheEditorInPlace()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.FirstOrDefault(item => item.Location == ManuscriptLocation.Pipeline && item.CurrentStage == PaperStage.Revision && item.Submissions.Count > 0)
            ?? throw new AssertFailedException("The example has no Pipeline manuscript in Revision.");

        (bool buttonOn, string text, bool editorShown, bool buttonHidden, string heading) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, OverviewSection.SectionKey);
            Button button = window.Part<Button>("RevisionDeadlineButton");
            bool on = button.IsEffectivelyEnabled && button.IsEffectivelyVisible;
            string content = button.Content as string ?? string.Empty;
            window.Click(button);
            Dispatcher.UIThread.RunJobs();
            return (
                on,
                content,
                window.Part<Border>("RevisionDeadlineEditorHost").IsEffectivelyVisible,
                !button.IsEffectivelyVisible,
                Within<TextBlock>(window.Part<Border>("RevisionDeadlineEditorHost"), "DecisionHeading").Text ?? string.Empty);
        });

        Assert.IsTrue(buttonOn, "Set / Edit... is off on the Revision stage.");
        CollectionAssert.Contains(new[] { RevisionDeadlineEditing.SetEditText, RevisionDeadlineEditing.EditText }, text);
        Assert.IsTrue(editorShown, "Set / Edit... did not show the editor.");
        Assert.IsTrue(buttonHidden, "Set / Edit... stayed beside the editor.");
        StringAssert.EndsWith(heading, "Editorial Decision");
    }

    private static PageWindow Show(ILibrarySession session, Manuscript paper, string section)
    {
        PageWindow window = PageWindow.Show(session);
        window.Go(new PageRequest(PageKey.Manuscript, paper.Id, section));
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // A control of that name under the part given: the decision editor's
    // view is in both the Editorial History and the Overview.
    private static T Within<T>(Control part, string name)
        where T : Control =>
        part.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"{part.Name} has no {typeof(T).Name} named {name}.");

    private static JournalSubmission Latest(Manuscript paper) =>
        paper.Submissions.OrderBy(item => item.SubmittedDate).Last();

    // A Pipeline manuscript whose latest submission, the one the section
    // selects, has a decision.
    private static Manuscript WithDecisions(ILibrarySession session) =>
        session.Manuscripts.FirstOrDefault(item => item.Location == ManuscriptLocation.Pipeline && item.Submissions.Count > 0 && Latest(item).Decisions.Count > 0)
        ?? throw new AssertFailedException("The example has no Pipeline manuscript whose latest submission has a decision.");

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
