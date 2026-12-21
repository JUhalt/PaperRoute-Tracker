using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.LibrarySaveTests;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions;

// Build 12 (#427) in the window: the Submissions section shown by the app's
// own shell over the example library, written to a folder of the test's own
// and read through the session (DiskLibrarySession). Its main parts and
// names, the detail pane's tabs (Editorial History on, two dimmed), an edit kept with Save Changes
// and a new submission kept with Add Submission, each saved, then read back
// from the disk by a new session, Esc in the
// editor, and the off controls of a person's own library. A save writes that
// folder only, under the assembly's storage guard.
[TestClass]
public sealed class SubmissionsViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialSubmissions-" + Guid.NewGuid().ToString("N"));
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

    // The section's tab, its info line and buttons, a list row per
    // submission named as today's list reads it, the selected one's header,
    // and the detail pane's tab list: three named tabs, Editorial History on
    // and selected with its view under it (DECISIONS), Reviewer Responses on
    // (REVIEWS), Correspondence & Files dimmed.
    [TestMethod]
    public void TheExampleShowsItsSubmissions()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = WithSubmissions(session);

        (string tab, string info, int rows, string[] names, string journal, string[] tabs, bool[] tabsOn, bool decisionsShown, string tabsName, bool recordOn) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            ListBox list = window.Part<ListBox>("SubmissionList");
            TabStrip strip = window.Part<TabStrip>("DetailTabs");
            TabStripItem[] items = [.. strip.GetVisualDescendants().OfType<TabStripItem>()];
            return (
                AutomationProperties.GetName(window.SelectedTab()) ?? string.Empty,
                window.Part<TextBlock>("SubmissionInfo").Text ?? string.Empty,
                list.ItemCount,
                list.GetVisualDescendants().OfType<ListBoxItem>().Select(item => AutomationProperties.GetName(item) ?? string.Empty).ToArray(),
                window.Part<TextBlock>("DetailJournal").Text ?? string.Empty,
                items.Select(item => item.Content as string ?? string.Empty).ToArray(),
                items.Select(item => item.IsEffectivelyEnabled).ToArray(),
                window.Part<Control>("DecisionsPanel").IsEffectivelyVisible && items[0].IsSelected,
                AutomationProperties.GetName(strip) ?? string.Empty,
                window.Part<Button>("RecordButton").IsEffectivelyEnabled);
        });

        Assert.AreEqual("Submissions", tab);
        Assert.AreEqual(SubmissionsSection.SelectToSee, info);
        Assert.AreEqual(paper.Submissions.Count, rows);
        CollectionAssert.AreEqual(paper.Submissions.Select(SubmissionRow.Text).ToArray(), names);
        Assert.AreEqual(paper.Submissions.OrderBy(item => item.SubmittedDate).Last().JournalName, journal);
        CollectionAssert.AreEqual(new[] { "Editorial History", "Reviewer Responses", "Correspondence & Files" }, tabs);
        CollectionAssert.AreEqual(new[] { true, true, false }, tabsOn, "A tab not built yet is on, or a built one is off.");
        Assert.IsTrue(decisionsShown, "The Editorial History is not shown under its tab.");
        Assert.AreEqual("Submission details", tabsName);
        Assert.IsTrue(recordOn);
    }

    // Edit, a changed ID and notes kept with Save Changes, then the page's
    // Save: a new session reads the submission back from the disk as changed,
    // its decisions as they were.
    [TestMethod]
    public void AnEditIsSavedAndReadBackFromTheDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = WithSubmissions(session);
        JournalSubmission latest = paper.Submissions.OrderBy(item => item.SubmittedDate).Last();
        int decisions = latest.Decisions.Count;

        Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Click(window.Part<Button>("EditButton"));
            Dispatcher.UIThread.RunJobs();
            TextBox id = window.Part<TextBox>("IdBox");
            id.Text = "RT-2026-0042";
            window.Part<TextBox>("NotesBox").Text = "Read back from the disk.";
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("EditorSave"));
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return 0;
        });

        JournalSubmission back = ReadBack(paper.Id).Submissions.Single(item => item.Id == latest.Id);
        Assert.AreEqual("RT-2026-0042", back.ManuscriptNumber);
        Assert.AreEqual("Read back from the disk.", back.Notes);
        Assert.AreEqual(latest.JournalName, back.JournalName);
        Assert.HasCount(decisions, back.Decisions);
        Assert.IsNotNull(back.LastModifiedAtUtc);
    }

    // Record Submission..., a journal, an ID and a follow-up typed, kept with
    // Add Submission, then the page's Save: a new session reads the new
    // submission back from the disk, stamped as created, its follow-up a
    // month after Submitted.
    [TestMethod]
    public void ARecordedSubmissionIsSavedAndReadBackFromTheDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = WithSubmissions(session);
        HashSet<Guid> before = [.. paper.Submissions.Select(item => item.Id)];

        Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Click(window.Part<Button>("RecordButton"));
            Dispatcher.UIThread.RunJobs();
            window.Part<TextBox>("JournalBox").Text = "Annals of Read-Back Tests";
            window.Part<TextBox>("IdBox").Text = "RB-2026-7";
            window.Part<CheckBox>("FollowUpBox").IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("EditorSave"));
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return 0;
        });

        JournalSubmission added = ReadBack(paper.Id).Submissions.Single(item => !before.Contains(item.Id));
        Assert.AreEqual("Annals of Read-Back Tests", added.JournalName);
        Assert.AreEqual("RB-2026-7", added.ManuscriptNumber);
        Assert.IsNull(added.JournalId, "A journal typed by hand was linked.");
        Assert.AreEqual(added.SubmittedDate.AddDays(30), added.FollowUpDate);
        Assert.IsNotNull(added.RecordedAtUtc, "The submission was not stamped as created.");
    }

    // Issue 368, case 2, in the window: Under Review chosen in the Current
    // stage box of a Draft manuscript with no active submission, and Save;
    // the submission that stage needs typed and kept with Record and Save.
    // Back on the Overview, the stage box shows Under Review, the stage
    // saved, not Submitted, the stage of the step recorded (1.0.x's fault),
    // and a new session reads Under Review and the submission from the disk.
    [TestMethod]
    public void Issue368TheStageBoxShowsTheStageSavedAfterRecordAndSave()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.FirstOrDefault(item => item.Location == ManuscriptLocation.Pipeline && item.CurrentStage == PaperStage.Draft)
            ?? throw new AssertFailedException("The example has no Pipeline manuscript in Draft.");
        HashSet<Guid> before = [.. paper.Submissions.Select(item => item.Id)];

        (string[] steps, string chosen, PaperStage? selected, string shown) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            var steps = new List<string>();
            ComboBox box = window.Part<ComboBox>("StageBox");
            StageChoice underReview = ((OverviewSection)window.Page.SelectedSection!).Stages.Single(choice => choice.Stage == PaperStage.UnderReview);
            box.SelectedItem = underReview;
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("Save"));
            window.Settle();

            var section = (SubmissionsSection)window.Page.SelectedSection!;
            Button record = window.Part<Button>("EditorSave");
            steps.Add($"stopped on {section.Editor?.Kind.ToString() ?? "no editor"}, {record.Content}");
            window.Part<TextBox>("JournalBox").Text = "Annals of Stage Tests";
            Dispatcher.UIThread.RunJobs();
            record.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            window.Click(record);
            window.Settle();
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            steps.Add($"editor {(section.Editor is null ? "closed" : "open")}, unsaved {window.Page.HasUnsavedWork}" +
                string.Concat(window.Page.Problems.Select(problem => ", problem: " + problem.Message)));

            window.ClickTab("Overview");
            steps.Add("on " + (AutomationProperties.GetName(window.SelectedTab()) ?? string.Empty));
            ComboBox shownBox = window.Part<ComboBox>("StageBox");
            return (steps.ToArray(), underReview.Name, (shownBox.SelectedItem as StageChoice)?.Stage, PageWindow.Shown(shownBox));
        });

        CollectionAssert.AreEqual(new[] { $"stopped on {SubmissionEditorKind.Required}, {SubmissionEditor.RecordAndSaveText}", "editor closed, unsaved False", "on Overview" }, steps,
            "Found: " + string.Join(" | ", steps));
        Assert.AreEqual(PaperStage.UnderReview, selected, "The stage box does not hold the stage saved.");
        Assert.AreEqual(chosen, shown, "The stage box does not show the stage saved.");
        Manuscript read = ReadBack(paper.Id);
        Assert.AreEqual(PaperStage.UnderReview, read.CurrentStage);
        Assert.AreEqual("Annals of Stage Tests", read.Submissions.Single(item => !before.Contains(item.Id)).JournalName);
    }

    // Esc in the editor is its Cancel: nothing is kept, and the header is
    // shown again.
    [TestMethod]
    public void EscCancelsTheEditor()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = WithSubmissions(session);

        (bool opened, bool closed, bool headerBack, bool unsaved) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Click(window.Part<Button>("RecordButton"));
            Dispatcher.UIThread.RunJobs();
            bool open = window.Part<Border>("EditorHost").IsEffectivelyVisible;
            TextBox journal = window.Part<TextBox>("JournalBox");
            journal.Focus();
            journal.Text = "A Journal Typed and Dropped";
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            var section = (SubmissionsSection)window.Page.SelectedSection!;
            return (open, section.Editor is null, window.Part<StackPanel>("DetailHeader").IsEffectivelyVisible, window.Page.HasUnsavedWork);
        });

        Assert.IsTrue(opened, "Record Submission... did not open the editor.");
        Assert.IsTrue(closed, "Esc did not cancel the editor.");
        Assert.IsTrue(headerBack, "The header did not come back.");
        Assert.IsFalse(unsaved, "Esc kept what was typed.");
    }

    // A person's own library, which saves since 1.1.0-preview.1: Record is
    // on and the frame says no read-only line (a snapshot's are off, below).
    [TestMethod]
    public void APersonsOwnLibraryOffersItsWrites()
    {
        using DiskLibrarySession session = OpenOwn();
        Manuscript paper = WithSubmissions(session);

        string[] shown = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            Button record = window.Part<Button>("RecordButton");
            return new[] { record.IsEffectivelyEnabled.ToString(), window.Page.WhyReadOnly };
        });

        CollectionAssert.AreEqual(new[] { "True", string.Empty }, shown);
    }

    // A read-only snapshot: the controls that write are off with the frame's
    // line, the section's own line says so, and a Record run anyway and the
    // page's Save write no file.
    [TestMethod]
    public void ASnapshotOffersNoWriteAndWritesNothing()
    {
        string source = Path.Combine(_root, "source");
        string standIn = Path.Combine(_root, "session");
        LargeLibraryFixture.WriteExample(source);
        SnapshotCopy copy = ReadOnlySnapshot.Copy(source, Path.Combine(standIn, "current-data"), standIn);
        using var session = new DiskLibrarySession(copy, Path.Combine(standIn, "managed-library"), LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Manuscript paper = WithSubmissions(session);
        IReadOnlyDictionary<string, string> before = FileState(_root);

        (bool recordOn, string tip, string line, bool editorOpened) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            var section = (SubmissionsSection)window.Page.SelectedSection!;
            Button record = window.Part<Button>("RecordButton");
            section.RecordCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.Page.SaveAsync().GetAwaiter().GetResult();
            return (
                record.IsEffectivelyEnabled,
                ToolTip.GetTip(record) as string ?? string.Empty,
                window.Part<TextBlock>("ReadOnlyLine").Text ?? string.Empty,
                section.Editor is not null);
        });

        Assert.IsFalse(recordOn, "Record Submission... is on over a snapshot.");
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, tip);
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, line);
        Assert.IsFalse(editorOpened, "The editor opened over a snapshot.");
        Assert.IsEmpty(Changed(before, FileState(_root)), "The page over a snapshot wrote a file.");
    }

    private static PageWindow Show(ILibrarySession session, Manuscript paper)
    {
        PageWindow window = PageWindow.Show(session);
        window.Go(new PageRequest(PageKey.Manuscript, paper.Id, SubmissionsSection.SectionKey));
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Manuscript WithSubmissions(ILibrarySession session) =>
        session.Manuscripts.FirstOrDefault(item => item.Location == ManuscriptLocation.Pipeline && item.Submissions.Count > 0)
        ?? throw new AssertFailedException("The example has no Pipeline manuscript with a submission.");

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    private DiskLibrarySession OpenOwn()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Own, LargeLibraryFixture.Today, prepare: null, snapshot: null);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.IsFalse(session.IsReadOnly, "The own library cannot be saved.");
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
