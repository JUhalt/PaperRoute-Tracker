using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ManuscriptPage.Submissions.Correspondence;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Correspondence;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.LibrarySaveTests;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Correspondence;

// Build 12 (#427, CORRESPONDENCE) in the window: the Correspondence & Files
// tab under the selected submission, shown by the app's own shell over the
// example library, written to a folder of the test's own and read through
// the session (DiskLibrarySession). Its parts and names; an item added in
// the editor with a file chosen through the window's picker, saved and read
// back from the disk with its file; a file marked for the PaperRoute Library
// copied by the page's Save only, to the Library's folder, and read back
// there; Discard, Cancel and a save that fails leaving no copy; a removed
// item's Library copy; Edit kept with Enter and dropped with Esc; Open File
// and Open Source through the page's ways of opening, which a test replaces
// (nothing is started); and files dropped on the list, asked about in the
// question window. A save writes that folder only, under the assembly's
// storage guard.
[TestClass]
public sealed class CorrespondenceViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    private string LibraryDirectory => Path.Combine(_root, "library");

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialCorrespondenceView-" + Guid.NewGuid().ToString("N"));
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

    // The tab is on and shows today's help line, the list's hint, the
    // details' line and the three buttons that add, by their names; the
    // buttons for a selected item wait for one; the Editorial History is
    // not shown under this tab.
    [TestMethod]
    public void TheExampleShowsItsCorrespondenceAndFiles()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = CorrespondenceSurfaces.WithSubmission(session);

        (bool tabOn, string help, bool hintShown, string hint, string details, string detailsName, string listName, string[] shown, string[] names, bool decisionsShown, bool editorShown) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            bool on = window.Part<TabStripItem>("CorrespondenceTab").IsEffectivelyEnabled;
            ShowTab(window);
            string[] buttons = ["OpenCorrespondenceFileButton", "OpenCorrespondenceSourceButton", "EditCorrespondenceButton", "RemoveCorrespondenceButton", "LinkCorrespondenceFilesButton", "CopyCorrespondenceFilesButton", "AddCorrespondenceButton"];
            return (
                on,
                window.Part<TextBlock>("CorrespondenceHelp").Text ?? string.Empty,
                window.Part<TextBlock>("CorrespondenceHint").IsEffectivelyVisible,
                window.Part<TextBlock>("CorrespondenceHint").Text ?? string.Empty,
                window.Part<TextBox>("CorrespondenceDetails").Text ?? string.Empty,
                AutomationProperties.GetName(window.Part<TextBox>("CorrespondenceDetails")) ?? string.Empty,
                AutomationProperties.GetName(window.Part<ListBox>("CorrespondenceListBox")) ?? string.Empty,
                buttons.Where(name => window.Part<Button>(name).IsEffectivelyVisible && window.Part<Button>(name).IsEffectivelyEnabled).ToArray(),
                buttons.Select(name => AutomationProperties.GetName(window.Part<Button>(name)) ?? (window.Part<Button>(name).Content as string) ?? string.Empty).ToArray(),
                window.Part<Control>("DecisionsPanel").IsEffectivelyVisible,
                window.Part<Border>("CorrespondenceEditorHost").IsEffectivelyVisible);
        });

        Assert.IsTrue(tabOn, "The Correspondence & Files tab is still off.");
        Assert.AreEqual("Drag files here, link files, or add a detailed item.", help);
        Assert.IsTrue(hintShown, "The empty list shows no hint.");
        Assert.AreEqual(CorrespondenceTexts.EmptyHint, hint);
        Assert.AreEqual("Dropped and quick-linked files stay in their original location.", details);
        Assert.AreEqual("Selected item details", detailsName);
        Assert.AreEqual("Correspondence and files", listName);
        CollectionAssert.AreEqual(new[] { "LinkCorrespondenceFilesButton", "CopyCorrespondenceFilesButton", "AddCorrespondenceButton" }, shown, "The buttons shown with nothing selected are not today's.");
        CollectionAssert.AreEqual(
            new[] { "Open File", "Open Source", "Edit the selected correspondence item", "Remove the selected correspondence item", "Link Files...", "Copy to Library...", "Add a correspondence item or file" },
            names);
        Assert.IsFalse(decisionsShown, "The Editorial History shows under the Correspondence & Files tab.");
        Assert.IsFalse(editorShown);
    }

    // + Add Item, its fields set, the file chosen through the window's
    // picker, kept with Add Item, then the page's Save: a new session reads
    // the item back from the disk, and its file is where it was with the
    // text it had. A linked file is never copied.
    [TestMethod]
    public void AnAddedItemAndItsFileAreReadBackFromTheDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = CorrespondenceSurfaces.WithSubmission(session);
        JournalSubmission latest = CorrespondenceSurfaces.Latest(paper);
        string file = Write("decision of march.txt", "We ask for a major revision.");
        IReadOnlyDictionary<string, string> libraryBefore = FileState(LibraryDirectory);

        (bool editorShown, bool listShown, bool tabsOn, string heading, string saveText, string chosen, string titleTaken, bool kept, string row) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Board.Shell.WindowDialogs = new Pickers(window.Board.Shell.WindowDialogs!) { File = file };
            ShowTab(window);
            ClickInView(window, window.Part<Button>("AddCorrespondenceButton"));
            Dispatcher.UIThread.RunJobs();
            bool shown = window.Part<Border>("CorrespondenceEditorHost").IsEffectivelyVisible;
            bool list = window.Part<Control>("CorrespondenceItems").IsEffectivelyVisible;
            bool tabs = window.Part<TabStrip>("DetailTabs").IsEffectivelyEnabled;
            string title = window.Part<TextBlock>("CorrespondenceHeading").Text ?? string.Empty;
            string save = window.Part<Button>("CorrespondenceSave").Content as string ?? string.Empty;
            window.Part<ComboBox>("CorrespondenceTypeBox").SelectedIndex = 1;
            window.Part<CalendarDatePicker>("CorrespondenceDateBox").SelectedDate = new DateTime(2026, 3, 14);
            ClickInView(window, window.Part<Button>("CorrespondenceBrowse"));
            Dispatcher.UIThread.RunJobs();
            string path = window.Part<TextBox>("CorrespondenceFileBox").Text ?? string.Empty;
            string named = window.Part<TextBox>("CorrespondenceTitleBox").Text ?? string.Empty;
            window.Part<TextBox>("CorrespondenceTitleBox").Text = "The reviews of March";
            window.Part<TextBox>("CorrespondenceSourceBox").Text = "https://journal.example.org/reviews/14";
            window.Part<TextBox>("CorrespondenceNotesBox").Text = "Two reviewers." + Environment.NewLine + "Both ask for more data.";
            Dispatcher.UIThread.RunJobs();
            ClickInView(window, window.Part<Button>("CorrespondenceSave"));
            Dispatcher.UIThread.RunJobs();
            bool closed = Section(window).Correspondence.Editor is null;
            string text = Section(window).Correspondence.SelectedRow?.Text ?? string.Empty;
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (shown, list, tabs, title, save, path, named, closed, text);
        });

        Assert.IsTrue(editorShown, "+ Add Item did not show the editor.");
        Assert.IsFalse(listShown, "The list stayed beside the editor.");
        Assert.IsFalse(tabsOn, "The tabs stayed on while the editor is open.");
        Assert.AreEqual("Add Correspondence or File", heading);
        Assert.AreEqual("Add Item", saveText);
        Assert.AreEqual(file, chosen, "Browse... did not show the file chosen.");
        Assert.AreEqual("decision of march.txt", titleTaken, "Browse... did not name the untitled item after its file.");
        Assert.IsTrue(kept, "Add Item did not keep the item.");
        Assert.EndsWith(" - Reviewer Comments - The reviews of March - LINKED", row);
        CorrespondenceItem added = ReadBack(paper.Id).Submissions.Single(item => item.Id == latest.Id).Correspondence.Single();
        Assert.AreEqual(CorrespondenceType.ReviewerComments, added.Type);
        Assert.AreEqual(new DateTime(2026, 3, 14), added.ItemDate);
        Assert.AreEqual("The reviews of March", added.Title);
        Assert.AreEqual("https://journal.example.org/reviews/14", added.SourceUrl);
        Assert.AreEqual("Two reviewers." + Environment.NewLine + "Both ask for more data.", added.Notes);
        Assert.IsFalse(added.IsManagedCopy);
        Assert.AreEqual(file, added.LocalFilePath, "The linked file's path changed on the way to the disk.");
        Assert.AreEqual("We ask for a major revision.", File.ReadAllText(added.LocalFilePath));
        CollectionAssert.AreEqual(Array.Empty<string>(), Changed(libraryBefore, FileState(LibraryDirectory)), "A linked file was copied into the Library.");
    }

    // Copy to Library... marks the file and copies nothing; the page's Save
    // copies it into the Library's folder for the item, under the file's
    // name with eight characters added, and the library file names the
    // copy: a new session reads the item and the copy's text back. The file
    // chosen stays where it was. A second save copies nothing more.
    [TestMethod]
    public void AFileForTheLibraryIsCopiedByThePagesSaveAndReadBack()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = CorrespondenceSurfaces.WithSubmission(session);
        JournalSubmission latest = CorrespondenceSurfaces.Latest(paper);
        string file = Write("response to reviewers.txt", "We thank both reviewers.");
        IReadOnlyDictionary<string, string> libraryBefore = FileState(LibraryDirectory);

        (string pendingRow, string[] copiedBeforeSave, string savedRow, string savedDetails, string[] copiedBySecondSave) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Board.Shell.WindowDialogs = new Pickers(window.Board.Shell.WindowDialogs!) { Files = [file] };
            ShowTab(window);
            ClickInView(window, window.Part<Button>("CopyCorrespondenceFilesButton"));
            Dispatcher.UIThread.RunJobs();
            CorrespondenceList list = Section(window).Correspondence;
            string pending = list.SelectedRow?.Text ?? string.Empty;
            string[] early = Changed(libraryBefore, FileState(LibraryDirectory));
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            string saved = list.Rows.Single().Text;
            list.SelectedRow = list.Rows.Single();
            Dispatcher.UIThread.RunJobs();
            string details = window.Part<TextBox>("CorrespondenceDetails").Text ?? string.Empty;

            IReadOnlyDictionary<string, string> afterFirst = FileState(LibraryDirectory);
            ClickInView(window, window.Part<Button>("EditCorrespondenceButton"));
            Dispatcher.UIThread.RunJobs();
            window.Part<TextBox>("CorrespondenceNotesBox").Text = "Sent with the revision.";
            Dispatcher.UIThread.RunJobs();
            ClickInView(window, window.Part<Button>("CorrespondenceSave"));
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (pending, early, saved, details, Changed(afterFirst, FileState(LibraryDirectory)));
        });

        Assert.EndsWith(" - Other - response to reviewers.txt - LIBRARY COPY PENDING", pendingRow);
        CollectionAssert.AreEqual(Array.Empty<string>(), copiedBeforeSave, "Copy to Library... copied a file before the page's Save.");
        Assert.EndsWith(" - Other - response to reviewers.txt - LIBRARY", savedRow, "After the save the row does not show the Library copy.");
        Assert.Contains("Storage: PaperRoute Library", savedDetails);
        CollectionAssert.AreEqual(Array.Empty<string>(), copiedBySecondSave, "A second save copied the file again.");

        CorrespondenceItem read = ReadBack(paper.Id).Submissions.Single(item => item.Id == latest.Id).Correspondence.Single();
        Assert.IsTrue(read.IsManagedCopy);
        Assert.AreEqual("Sent with the revision.", read.Notes);
        string folder = Path.Combine(LibraryDirectory, paper.Id.ToString("N"), latest.Id.ToString("N"), read.Id.ToString("N"));
        Assert.AreEqual(folder, Path.GetDirectoryName(read.LocalFilePath), "The copy is not in the Library's folder for the item.");
        Assert.MatchesRegex(new Regex("^response to reviewers_[0-9a-f]{8}\\.txt$"), Path.GetFileName(read.LocalFilePath));
        Assert.AreEqual("We thank both reviewers.", File.ReadAllText(read.LocalFilePath), "The copy does not hold the file's text.");
        Assert.AreEqual("We thank both reviewers.", File.ReadAllText(file), "The file chosen changed or is gone.");
        string relative = Path.GetRelativePath(LibraryDirectory, read.LocalFilePath).Replace(Path.DirectorySeparatorChar, '/');
        CollectionAssert.AreEqual(new[] { relative }, Changed(libraryBefore, FileState(LibraryDirectory)), "The save changed other files of the Library than the one copy.");
    }

    // Files marked for the Library and an item typed in the editor, then
    // the editor's Cancel and the page's Discard: nothing of them is left,
    // in the window or on the disk, where every file is byte for byte what
    // it was.
    [TestMethod]
    public void CancelAndDiscardLeaveNoCopyOnTheDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = CorrespondenceSurfaces.WithSubmission(session);
        JournalSubmission latest = CorrespondenceSurfaces.Latest(paper);
        string file = Write("never kept.txt", "Dropped before any save.");
        IReadOnlyDictionary<string, string> before = FileState(_root);

        (int marked, bool cancelled, int afterCancel, int afterDiscard, bool unsaved) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Board.Shell.WindowDialogs = new Pickers(window.Board.Shell.WindowDialogs!) { File = file, Files = [file] };
            ShowTab(window);
            CorrespondenceList list = Section(window).Correspondence;
            ClickInView(window, window.Part<Button>("CopyCorrespondenceFilesButton"));
            Dispatcher.UIThread.RunJobs();
            int count = list.Rows.Count;

            ClickInView(window, window.Part<Button>("AddCorrespondenceButton"));
            Dispatcher.UIThread.RunJobs();
            ClickInView(window, window.Part<Button>("CorrespondenceBrowse"));
            Dispatcher.UIThread.RunJobs();
            ClickInView(window, window.Part<Button>("CorrespondenceCancel"));
            Dispatcher.UIThread.RunJobs();
            bool closed = list.Editor is null;
            int kept = list.Rows.Count;

            window.Click(window.Part<Button>("Discard"));
            Dispatcher.UIThread.RunJobs();
            return (count, closed, kept, list.Rows.Count, window.Page.HasUnsavedWork);
        });

        Assert.AreEqual(1, marked, "Copy to Library... did not add the file.");
        Assert.IsTrue(cancelled, "Cancel did not close the editor.");
        Assert.AreEqual(1, afterCancel, "Cancel kept the item typed.");
        Assert.AreEqual(0, afterDiscard, "Discard kept the file marked for the Library.");
        Assert.IsFalse(unsaved);
        CollectionAssert.AreEqual(Array.Empty<string>(), Changed(before, FileState(_root)), "Cancel or Discard left, changed or took away a file.");
        Assert.HasCount(0, ReadBack(paper.Id).Submissions.Single(item => item.Id == latest.Id).Correspondence);
    }

    // A save that fails (the library file cannot be written): the item
    // stays in the window as unsaved work, still waiting for its copy, the
    // Library holds no copy, and the file chosen is as it was. The next
    // Save, once the disk takes it, makes the copy and writes the item.
    [TestMethod]
    public void AFailedSaveKeepsTheItemAndLeavesNoCopy()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = CorrespondenceSurfaces.WithSubmission(session);
        JournalSubmission latest = CorrespondenceSurfaces.Latest(paper);
        string file = Write("kept through a failure.txt", "Still here.");
        IReadOnlyDictionary<string, string> before = FileState(_root);
        string blocker = Path.Combine(_root, "data", PageSaveOnDiskTests.LibraryTemporaryFile);

        (bool unsaved, string row, string path, bool pending, string[] changedByFailure) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Board.Shell.WindowDialogs = new Pickers(window.Board.Shell.WindowDialogs!) { Files = [file] };
            ShowTab(window);
            CorrespondenceList list = Section(window).Correspondence;
            ClickInView(window, window.Part<Button>("CopyCorrespondenceFilesButton"));
            Dispatcher.UIThread.RunJobs();

            Directory.CreateDirectory(blocker);
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            CorrespondenceItem item = window.Page.Copy.Working.Submissions.Single(found => found.Id == latest.Id).Correspondence.Single();
            (bool, string, string, bool, string[]) failed = (window.Page.HasUnsavedWork, list.Rows.Single().Text, item.LocalFilePath, item.IsManagedCopy, Changed(before, FileState(_root)));

            Directory.Delete(blocker);
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return failed;
        });

        Assert.IsTrue(unsaved, "The failed save dropped the unsaved work.");
        Assert.EndsWith(" - Other - kept through a failure.txt - LIBRARY COPY PENDING", row);
        Assert.AreEqual(file, path, "After the failed save the item names another file than the one chosen.");
        Assert.IsTrue(pending);
        CollectionAssert.AreEqual(Array.Empty<string>(), changedByFailure, "The failed save left, changed or took away a file.");

        CorrespondenceItem read = ReadBack(paper.Id).Submissions.Single(item => item.Id == latest.Id).Correspondence.Single();
        Assert.StartsWith(Path.Combine(LibraryDirectory, paper.Id.ToString("N"), latest.Id.ToString("N"), read.Id.ToString("N")), read.LocalFilePath, "The save after the failure did not make the Library copy.");
        Assert.AreEqual("Still here.", File.ReadAllText(read.LocalFilePath));
        Assert.AreEqual("Still here.", File.ReadAllText(file));
    }

    // Remove asks in the question window: No keeps the item, Yes takes the
    // record out, and the page's Save writes that. The item's Library copy
    // is not deleted, as today's question says, and the file it was copied
    // from is as it was.
    [TestMethod]
    public void ARemovedItemsFilesStayOnTheDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = CorrespondenceSurfaces.WithSubmission(session);
        JournalSubmission latest = CorrespondenceSurfaces.Latest(paper);
        string file = Write("acceptance.txt", "We are pleased to accept.");

        (string copy, string question, int afterNo, int afterYes, bool selected, bool copyThereBeforeSave) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Board.Shell.WindowDialogs = new Pickers(window.Board.Shell.WindowDialogs!) { Files = [file] };
            ShowTab(window);
            CorrespondenceList list = Section(window).Correspondence;
            ClickInView(window, window.Part<Button>("CopyCorrespondenceFilesButton"));
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            string made = window.Page.Copy.Working.Submissions.Single(found => found.Id == latest.Id).Correspondence.Single().LocalFilePath;

            list.SelectedRow = list.Rows.Single();
            Dispatcher.UIThread.RunJobs();
            ClickInView(window, window.Part<Button>("RemoveCorrespondenceButton"));
            Window asked = window.WaitForQuestion() ?? throw new AssertFailedException("Remove did not ask.");
            string text = string.Join("|", asked.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).Where(found => !string.IsNullOrEmpty(found)));
            window.Answer(Key.N);
            int no = list.Rows.Count;
            ClickInView(window, window.Part<Button>("RemoveCorrespondenceButton"));
            window.Answer(Key.Y);
            int yes = list.Rows.Count;
            bool row = list.SelectedRow is not null;
            bool there = File.Exists(made);
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (made, text, no, yes, row, there);
        });

        Assert.Contains("Remove 'acceptance.txt' from this submission?", question);
        Assert.Contains("The original file will not be deleted.", question);
        Assert.AreEqual(1, afterNo, "No removed the item.");
        Assert.AreEqual(0, afterYes, "Yes did not remove the item.");
        Assert.IsFalse(selected, "A row is selected after Remove.");
        Assert.IsTrue(copyThereBeforeSave, "Remove deleted the Library copy before the page was saved.");
        Assert.HasCount(0, ReadBack(paper.Id).Submissions.Single(item => item.Id == latest.Id).Correspondence, "The item removed is still on the disk.");
        Assert.StartsWith(LibraryDirectory, copy);
        Assert.AreEqual("We are pleased to accept.", File.ReadAllText(copy), "The save after Remove deleted or changed the Library copy.");
        Assert.AreEqual("We are pleased to accept.", File.ReadAllText(file), "Remove deleted or changed the file chosen.");
    }

    // Edit opens the selected item in place; Enter in a one-line field
    // keeps it (Save Changes), Esc cancels a second edit; the page's Save
    // writes what was kept, read back from the disk.
    [TestMethod]
    public void EnterKeepsAnEditAndEscCancelsOne()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = CorrespondenceSurfaces.WithSubmission(session);
        JournalSubmission latest = CorrespondenceSurfaces.Latest(paper);
        string file = Write("portal.html", "<p>Under review</p>");

        (string heading, string saveText, bool keptByEnter, bool closedByEsc, bool listBack, bool tabsOn, string titleAfterEsc) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Board.Shell.WindowDialogs = new Pickers(window.Board.Shell.WindowDialogs!) { Files = [file] };
            ShowTab(window);
            CorrespondenceList list = Section(window).Correspondence;
            ClickInView(window, window.Part<Button>("LinkCorrespondenceFilesButton"));
            Dispatcher.UIThread.RunJobs();
            ClickInView(window, window.Part<Button>("EditCorrespondenceButton"));
            Dispatcher.UIThread.RunJobs();
            string title = window.Part<TextBlock>("CorrespondenceHeading").Text ?? string.Empty;
            string save = window.Part<Button>("CorrespondenceSave").Content as string ?? string.Empty;
            window.Part<ComboBox>("CorrespondenceTypeBox").SelectedIndex = 7;
            TextBox box = window.Part<TextBox>("CorrespondenceTitleBox");
            box.Focus(NavigationMethod.Tab);
            box.Text = "The portal in May";
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            bool kept = list.Editor is null;

            ClickInView(window, window.Part<Button>("EditCorrespondenceButton"));
            Dispatcher.UIThread.RunJobs();
            box = window.Part<TextBox>("CorrespondenceTitleBox");
            box.Focus(NavigationMethod.Tab);
            box.Text = "Typed and dropped";
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            bool closed = list.Editor is null;
            bool back = window.Part<ListBox>("CorrespondenceListBox").IsEffectivelyVisible;
            bool tabs = window.Part<TabStrip>("DetailTabs").IsEffectivelyEnabled;
            string after = window.Page.Copy.Working.Submissions.Single(found => found.Id == latest.Id).Correspondence.Single().Title;
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (title, save, kept, closed, back, tabs, after);
        });

        Assert.AreEqual("Edit Correspondence or File", heading);
        Assert.AreEqual("Save Changes", saveText);
        Assert.IsTrue(keptByEnter, "Enter did not keep the item.");
        Assert.IsTrue(closedByEsc, "Esc did not cancel the editor.");
        Assert.IsTrue(listBack, "The list did not come back.");
        Assert.IsTrue(tabsOn, "The tabs stayed off.");
        Assert.AreEqual("The portal in May", titleAfterEsc, "Esc kept what was typed.");
        CorrespondenceItem read = ReadBack(paper.Id).Submissions.Single(item => item.Id == latest.Id).Correspondence.Single();
        Assert.AreEqual("The portal in May", read.Title);
        Assert.AreEqual(CorrespondenceType.PortalSnapshot, read.Type);
        Assert.AreEqual(file, read.LocalFilePath);
        Assert.AreEqual("<p>Under review</p>", File.ReadAllText(read.LocalFilePath));
    }

    // A date typed in the date box, with the keyboard still in it, then the
    // page's Ctrl+S: the box takes a typed date only when the keyboard
    // leaves it, so the save must stop on the editor rather than close it
    // and lose the date. The date is there afterwards, and Save Changes and
    // Save write it, read back from the disk.
    [TestMethod]
    public void ADateTypedBeforeCtrlSIsNotLost()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = CorrespondenceSurfaces.WithSubmission(session);
        JournalSubmission latest = CorrespondenceSurfaces.Latest(paper);
        string file = Write("dated letter.txt", "Dated.");
        var typed = new DateTime(2026, 12, 1);

        (bool pendingAtFirst, bool pendingTyped, bool stillOpen, string line, DateTime? taken) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Board.Shell.WindowDialogs = new Pickers(window.Board.Shell.WindowDialogs!) { Files = [file] };
            ShowTab(window);
            CorrespondenceList list = Section(window).Correspondence;
            ClickInView(window, window.Part<Button>("LinkCorrespondenceFilesButton"));
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            list.SelectedRow = list.Rows.Single();
            Dispatcher.UIThread.RunJobs();
            ClickInView(window, window.Part<Button>("EditCorrespondenceButton"));
            Dispatcher.UIThread.RunJobs();
            TextBox field = window.Part<CalendarDatePicker>("CorrespondenceDateBox").GetVisualDescendants().OfType<TextBox>().First();
            Assert.IsTrue(field.Focus(NavigationMethod.Tab), "The date box did not take the keyboard.");
            Dispatcher.UIThread.RunJobs();
            bool before = window.Page.HasUnsavedWork;
            field.Text = typed.ToString("d", System.Globalization.CultureInfo.CurrentCulture);
            Dispatcher.UIThread.RunJobs();
            bool after = window.Page.HasUnsavedWork;
            window.Press(Key.S, RawInputModifiers.Control);
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            CorrespondenceEditor? editor = list.Editor;
            (bool, bool, bool, string, DateTime?) result = (before, after, editor is not null, editor?.UnfinishedProblem ?? string.Empty, editor?.ItemDate);
            if (editor is not null)
            {
                ClickInView(window, window.Part<Button>("CorrespondenceSave"));
                Dispatcher.UIThread.RunJobs();
                window.Click(window.Part<Button>("Save"));
                window.WaitForSave();
                Dispatcher.UIThread.RunJobs();
            }

            return result;
        });

        Assert.IsFalse(pendingAtFirst, "An editor with nothing typed is unsaved work.");
        Assert.IsTrue(stillOpen, "Ctrl+S closed the editor and lost the date typed.");
        Assert.IsTrue(pendingTyped, "A date typed is not unsaved work until the keyboard leaves the box.");
        Assert.AreEqual("Choose Save Changes to keep these changes, or Cancel.", line);
        Assert.AreEqual(typed, taken, "The date typed was not taken.");
        Assert.AreEqual(typed, ReadBack(paper.Id).Submissions.Single(item => item.Id == latest.Id).Correspondence.Single().ItemDate);
    }

    // Today's check shows under its field, in the window, and the keyboard
    // goes to that field; the editor stays open.
    [TestMethod]
    public void ACheckShowsUnderItsFieldAndTakesTheKeyboard()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = CorrespondenceSurfaces.WithSubmission(session);

        (bool titleShown, string title, string focused, bool sourceShown, string source, string focusedNext, bool open) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            ShowTab(window);
            ClickInView(window, window.Part<Button>("AddCorrespondenceButton"));
            Dispatcher.UIThread.RunJobs();
            ClickInView(window, window.Part<Button>("CorrespondenceSave"));
            Dispatcher.UIThread.RunJobs();
            TextBlock problem = window.Part<TextBlock>("CorrespondenceTitleProblem");
            (bool, string, string) first = (problem.IsEffectivelyVisible, problem.Text ?? string.Empty, window.FocusedId);

            window.Part<TextBox>("CorrespondenceSourceBox").Text = "portal.example.org";
            Dispatcher.UIThread.RunJobs();
            ClickInView(window, window.Part<Button>("CorrespondenceSave"));
            Dispatcher.UIThread.RunJobs();
            TextBlock second = window.Part<TextBlock>("CorrespondenceSourceProblem");
            return (first.Item1, first.Item2, first.Item3, second.IsEffectivelyVisible, second.Text ?? string.Empty, window.FocusedId, Section(window).Correspondence.IsEditing);
        });

        Assert.IsTrue(titleShown, "The title's check does not show.");
        Assert.AreEqual("Please enter a title for this item.", title);
        Assert.AreEqual("Manuscript.Correspondence.Title", focused, "The keyboard did not go to the title.");
        Assert.IsTrue(sourceShown, "The source's check does not show.");
        Assert.AreEqual("The source URL must be a valid http:// or https:// address. You may also leave this field blank.", source);
        Assert.AreEqual("Manuscript.Correspondence.Source", focusedNext, "The keyboard did not go to the source.");
        Assert.IsTrue(open, "A check closed the editor.");
    }

    // Open File and Open Source show for a selected item that has a file or
    // a source, and go through the page's ways of opening, which this test
    // replaces: nothing is started. A double-click on a row opens its file.
    [TestMethod]
    public void OpenFileAndOpenSourceGoThroughThePagesWaysOfOpening()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = CorrespondenceSurfaces.WithSubmission(session);
        string file = Write("letter to open.txt", "Opened by nobody.");

        (bool fileButton, bool sourceButton, bool noneAtFirst, string[] files, string[] links) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            var opens = new RecordedOpens();
            window.Page.PageInteractions = opens;
            window.Board.Shell.WindowDialogs = new Pickers(window.Board.Shell.WindowDialogs!) { File = file };
            ShowTab(window);
            CorrespondenceList list = Section(window).Correspondence;
            bool none = !window.Part<Button>("OpenCorrespondenceFileButton").IsEffectivelyVisible && !window.Part<Button>("OpenCorrespondenceSourceButton").IsEffectivelyVisible;
            ClickInView(window, window.Part<Button>("AddCorrespondenceButton"));
            Dispatcher.UIThread.RunJobs();
            ClickInView(window, window.Part<Button>("CorrespondenceBrowse"));
            Dispatcher.UIThread.RunJobs();
            window.Part<TextBox>("CorrespondenceSourceBox").Text = "https://journal.example.org/letters/9";
            Dispatcher.UIThread.RunJobs();
            ClickInView(window, window.Part<Button>("CorrespondenceSave"));
            Dispatcher.UIThread.RunJobs();

            Button openFile = window.Part<Button>("OpenCorrespondenceFileButton");
            Button openSource = window.Part<Button>("OpenCorrespondenceSourceButton");
            (bool, bool) shown = (openFile.IsEffectivelyVisible && openFile.IsEffectivelyEnabled, openSource.IsEffectivelyVisible && openSource.IsEffectivelyEnabled);
            ClickInView(window, openFile);
            Dispatcher.UIThread.RunJobs();
            ClickInView(window, openSource);
            Dispatcher.UIThread.RunJobs();

            ListBox box = window.Part<ListBox>("CorrespondenceListBox");
            box.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            ListBoxItem row = box.GetVisualDescendants().OfType<ListBoxItem>().Single();
            window.Click(row);
            Dispatcher.UIThread.RunJobs();
            window.Click(row);
            Dispatcher.UIThread.RunJobs();
            return (shown.Item1, shown.Item2, none, opens.Files.ToArray(), opens.Links.Select(link => link.AbsoluteUri).ToArray());
        });

        Assert.IsTrue(noneAtFirst, "Open File or Open Source shows with nothing selected.");
        Assert.IsTrue(fileButton, "Open File does not show for an item with a file.");
        Assert.IsTrue(sourceButton, "Open Source does not show for an item with a source.");
        CollectionAssert.AreEqual(new[] { file, file }, files, "Open File and the double-click did not each open the item's file once.");
        CollectionAssert.AreEqual(new[] { "https://journal.example.org/letters/9" }, links);
    }

    // Files dropped on the list are asked about in the question window: No
    // links them where they are, Yes marks them for the Library, and Esc
    // (Cancel) adds nothing.
    [TestMethod]
    public void DroppedFilesAreAskedAboutInTheQuestionWindow()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = CorrespondenceSurfaces.WithSubmission(session);
        JournalSubmission latest = CorrespondenceSurfaces.Latest(paper);
        string first = Write("dropped one.txt", "One.");
        string second = Write("dropped two.txt", "Two.");

        (string[] paths, string question, int afterCancel, string[] rows) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            ShowTab(window);
            CorrespondenceList list = Section(window).Correspondence;
            CorrespondenceView view = window.View.GetVisualDescendants().OfType<CorrespondenceView>().Single();
            IDataTransfer one = Dropped(window, first);
            string[] local = [.. CorrespondenceView.LocalPaths(one)];

            Task cancelled = view.DropAsync(one);
            Window asked = window.WaitForQuestion() ?? throw new AssertFailedException("The drop did not ask.");
            string text = string.Join("|", asked.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).Where(found => !string.IsNullOrEmpty(found)));
            window.Answer(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            int none = list.Rows.Count;

            Task linked = view.DropAsync(one);
            window.Answer(Key.N);
            Dispatcher.UIThread.RunJobs();
            Task copied = view.DropAsync(Dropped(window, second));
            window.Answer(Key.Y);
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(cancelled.IsCompleted && linked.IsCompleted && copied.IsCompleted, "A drop did not end.");
            string[] texts = [.. list.Rows.Select(row => row.Text)];
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (local, text, none, texts);
        });

        CollectionAssert.AreEqual(new[] { first }, paths, "The view did not read the dropped file's local path.");
        Assert.Contains("How should PaperRoute handle the dropped file?", question);
        Assert.AreEqual(0, afterCancel, "Esc added the dropped file.");
        Assert.HasCount(2, rows);
        Assert.EndsWith(" - Other - dropped one.txt - LINKED", rows[0]);
        Assert.EndsWith(" - Other - dropped two.txt - LIBRARY COPY PENDING", rows[1]);
        List<CorrespondenceItem> read = ReadBack(paper.Id).Submissions.Single(item => item.Id == latest.Id).Correspondence;
        Assert.AreEqual(first, read[0].LocalFilePath);
        Assert.IsFalse(read[0].IsManagedCopy);
        Assert.IsTrue(read[1].IsManagedCopy);
        Assert.StartsWith(Path.Combine(LibraryDirectory, paper.Id.ToString("N"), latest.Id.ToString("N"), read[1].Id.ToString("N")), read[1].LocalFilePath);
        Assert.AreEqual("Two.", File.ReadAllText(read[1].LocalFilePath));
    }

    private static PageWindow Show(ILibrarySession session, Manuscript paper)
    {
        PageWindow window = PageWindow.Show(session);
        window.Go(new PageRequest(PageKey.Manuscript, paper.Id, SubmissionsSection.SectionKey));
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // Clicks the Correspondence & Files tab, as a person does.
    private static void ShowTab(PageWindow window)
    {
        TabStripItem tab = window.Part<TabStripItem>("CorrespondenceTab");
        tab.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        window.Click(tab);
        Dispatcher.UIThread.RunJobs();
        Assert.AreEqual(SubmissionsSection.CorrespondenceTab, Section(window).DetailTab, "The click did not show the Correspondence & Files tab.");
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

    // What a drag of the file carries, made by the window's own storage.
    private static IDataTransfer Dropped(PageWindow window, string path)
    {
        IStorageFile file = window.Window.StorageProvider.TryGetFileFromPathAsync(path).GetAwaiter().GetResult()
            ?? throw new AssertFailedException("The window's storage gave no file for the path.");
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(file));
        return data;
    }

    // A file of the test's own, outside the library's folders.
    private string Write(string name, string text)
    {
        string folder = Path.Combine(_root, "my files");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        Directory.CreateDirectory(LibraryDirectory);
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), LibraryDirectory, _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // The record as a new session reads it from the disk.
    private Manuscript ReadBack(Guid id)
    {
        using var again = new DiskLibrarySession(Path.Combine(_root, "data"), LibraryDirectory, _root, LibraryKind.Example, LargeLibraryFixture.Today);
        again.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return again.Manuscripts.Single(manuscript => manuscript.Id == id);
    }

    // The window's dialogs with this test's pickers: the question window
    // stays the window's own, and the pickers give the file and files set.
    private sealed class Pickers(IWindowDialogs window) : IWindowDialogs
    {
        public string? File { get; set; }

        public IReadOnlyList<string> Files { get; set; } = [];

        public Task<int> AskAsync(WindowQuestion question) => window.AskAsync(question);

        public Task<string?> ChooseCorrespondenceFileAsync() => Task.FromResult(File);

        public Task<IReadOnlyList<string>> ChooseCorrespondenceFilesAsync(string title) => Task.FromResult(Files);
    }

    // The page's ways of opening a file and a link, recorded: nothing is
    // started.
    private sealed class RecordedOpens : IPageInteractions
    {
        public List<string> Files { get; } = [];

        public List<Uri> Links { get; } = [];

        public Task<SaveChoice> AskToSaveAsync(string title, string hint) => Task.FromResult(SaveChoice.Cancel);

        public Task<bool> OpenLinkAsync(Uri address)
        {
            Links.Add(address);
            return Task.FromResult(true);
        }

        public Task<bool> OpenVersionFileAsync(string path)
        {
            Files.Add(path);
            return Task.FromResult(true);
        }
    }
}
