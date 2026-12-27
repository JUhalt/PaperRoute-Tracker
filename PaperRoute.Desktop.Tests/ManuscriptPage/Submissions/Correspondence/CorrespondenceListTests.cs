using System.Globalization;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Correspondence;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Correspondence;

// Build 12 (#427, CORRESPONDENCE) with no window: the selected submission's
// Correspondence & Files as the shell makes them, over a library in memory
// that saves through the store in memory. The rows and the details in
// today's words; + Add Item and Edit in place with today's defaults, every
// type and today's three checks in today's order; Browse..., Link Files...,
// Copy to Library... and dropped files through the window's pickers and
// question; Remove's question; Open File and Open Source through the page's
// ways of opening; Cancel, Discard, the page's Save and a save that fails;
// the editors locking each other; and the read-only and busy rules. The
// files a test attaches are its own, in a folder of its own, and each test
// that attaches one checks that folder holds what it held: nothing is copied
// before the page is saved (the copy on save is CorrespondenceViewTests').
[TestClass]
public sealed class CorrespondenceListTests : StorageCheckedTests
{
    private const string Journal = "Journal of Careful Tests";

    private static readonly Guid SubmissionId = Guid.Parse("c0e00000-0000-4000-8000-000000000011");
    private static readonly Guid EarlierSubmissionId = Guid.Parse("c0e00000-0000-4000-8000-000000000012");
    private static readonly Guid LetterId = Guid.Parse("c0e00000-0000-4000-8000-000000000021");
    private static readonly Guid PendingId = Guid.Parse("c0e00000-0000-4000-8000-000000000022");
    private static readonly Guid SnapshotId = Guid.Parse("c0e00000-0000-4000-8000-000000000023");
    private static readonly Guid MissingId = Guid.Parse("c0e00000-0000-4000-8000-000000000024");
    private static readonly Guid LibraryId = Guid.Parse("c0e00000-0000-4000-8000-000000000025");

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialCorrespondence-" + Guid.NewGuid().ToString("N"));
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

    // The rows in the stored order, each as today's list line with how its
    // file is kept; nothing selected at first, with today's line in the
    // details; a selected item's details in today's words; and the buttons
    // that show for it.
    [TestMethod]
    public async Task TheListReadsAsToday()
    {
        Manuscript paper = Paper();
        CorrespondencePage page = await CorrespondencePage.Open(paper);
        CorrespondenceList list = page.List;
        string letter = File(paper, LetterId);
        string pending = File(paper, PendingId);
        string missing = File(paper, MissingId);
        string library = File(paper, LibraryId);

        CollectionAssert.AreEqual(new[] { LetterId, PendingId, SnapshotId, MissingId, LibraryId }, list.Rows.Select(row => row.Id).ToArray());
        CollectionAssert.AreEqual(
            new[]
            {
                Short(2026, 4, 9) + " - Decision Letter - Decision of April - LINKED",
                Short(2026, 4, 20) + " - Response to Reviewers - Our response - LIBRARY COPY PENDING",
                Short(2026, 3, 2) + " - Portal Snapshot - The portal on the day",
                Short(2026, 5, 1) + " - Reviewer Comments - The second review - LINKED - FILE MISSING",
                Short(2026, 6, 1) + " - Acceptance Letter - Accepted - LIBRARY",
            },
            list.Rows.Select(row => row.Text).ToArray());
        Assert.AreEqual("Select an item to open, edit, or remove it.", list.HelpText);
        Assert.IsFalse(list.ShowsEmptyHint);
        Assert.IsNull(list.SelectedRow, "A row is selected before a person chose one.");
        Assert.AreEqual("Select an item to view its details.", list.DetailsText);
        Assert.IsFalse(list.HasSelection);
        Assert.IsFalse(list.HasFile);
        Assert.IsFalse(list.HasSource);
        Assert.IsFalse(list.EditCommand.CanExecute(null));
        Assert.IsFalse(list.RemoveCommand.CanExecute(null));
        Assert.IsFalse(list.OpenFileCommand.CanExecute(null));
        Assert.IsFalse(list.OpenSourceCommand.CanExecute(null));
        Assert.IsTrue(list.AddCommand.CanExecute(null));
        Assert.IsTrue(list.LinkFilesCommand.CanExecute(null));
        Assert.IsTrue(list.CopyFilesCommand.CanExecute(null));

        list.SelectedRow = list.Rows[0];
        Assert.AreEqual(
            Lines("Type: Decision Letter", "Date: " + Long(2026, 4, 9), "Title: Decision of April", "Storage: Linked to original file", "File: " + letter, string.Empty, "Notes:", "Major revision asked."),
            list.DetailsText);
        Assert.IsTrue(list.HasSelection);
        Assert.IsTrue(list.HasFile);
        Assert.IsFalse(list.HasSource);
        Assert.IsTrue(list.EditCommand.CanExecute(null));
        Assert.IsTrue(list.RemoveCommand.CanExecute(null));

        list.SelectedRow = list.Rows[1];
        Assert.AreEqual(
            Lines("Type: Response to Reviewers", "Date: " + Long(2026, 4, 20), "Title: Our response", "Storage: Will copy to PaperRoute Library when saved", "File: " + pending, string.Empty, "Notes:", "No notes were recorded."),
            list.DetailsText);

        list.SelectedRow = list.Rows[2];
        Assert.AreEqual(
            Lines("Type: Portal Snapshot", "Date: " + Long(2026, 3, 2), "Title: The portal on the day", "Source: https://portal.example.org/status/42", string.Empty, "Notes:", "No notes were recorded."),
            list.DetailsText);
        Assert.IsFalse(list.HasFile);
        Assert.IsTrue(list.HasSource);

        list.SelectedRow = list.Rows[3];
        Assert.AreEqual(
            Lines("Type: Reviewer Comments", "Date: " + Long(2026, 5, 1), "Title: The second review", "Storage: Linked to original file", "File: " + missing + "  [FILE NOT FOUND]", string.Empty, "Notes:", "No notes were recorded."),
            list.DetailsText);

        list.SelectedRow = list.Rows[4];
        Assert.AreEqual(
            Lines("Type: Acceptance Letter", "Date: " + Long(2026, 6, 1), "Title: Accepted", "Storage: PaperRoute Library", "File: " + library, string.Empty, "Notes:", "No notes were recorded."),
            list.DetailsText);
    }

    // A submission with no items: today's help line, the list's hint and
    // the details' line about files that stay where they are.
    [TestMethod]
    public async Task AnEmptyListSaysWhatToDo()
    {
        CorrespondencePage page = await CorrespondencePage.Open(Empty());
        CorrespondenceList list = page.List;

        Assert.HasCount(0, list.Rows);
        Assert.IsFalse(list.HasRows);
        Assert.IsTrue(list.ShowsEmptyHint);
        Assert.AreEqual("Drag files here, link files, or add a detailed item.", list.HelpText);
        Assert.AreEqual("Dropped and quick-linked files stay in their original location.", list.DetailsText);
        Assert.AreEqual(
            "No letters or files yet. Keep the journal's letters, the reviews, and your revised files with this submission: + Add Item, Link Files..., or drag files here.",
            CorrespondenceTexts.EmptyHint);
    }

    // + Add Item opens the editor in place of the list with today's
    // defaults (Decision Letter, today, nothing typed); Add Item keeps the
    // item at the end of the list, linked, and selects it; the page's Save
    // writes it.
    [TestMethod]
    public async Task AddItemOpensInPlaceAndKeepsTheItem()
    {
        CorrespondencePage page = await CorrespondencePage.Open(Paper());
        CorrespondenceList list = page.List;
        string file = Write("the-cover-letter.pdf");
        string[] before = Files();

        list.AddCommand.Execute(null);
        CorrespondenceEditor editor = list.Editor ?? throw new AssertFailedException("+ Add Item did not open the editor.");
        Assert.IsTrue(list.IsEditing);
        Assert.IsFalse(list.ShowsList, "The list stayed beside the editor.");
        Assert.IsFalse(page.Section.IsListEnabled, "The submissions list and the tabs stayed on while the editor is open.");
        Assert.AreEqual("Add Correspondence or File", editor.Heading);
        Assert.AreEqual("Add Item", editor.SaveText);
        Assert.AreEqual(CorrespondenceType.DecisionLetter, editor.SelectedType.Type);
        Assert.AreEqual(CoreClock.Now.Date, editor.ItemDate);
        Assert.AreEqual(string.Empty, editor.Title);
        Assert.AreEqual(string.Empty, editor.LocalFile);
        Assert.AreEqual(string.Empty, editor.SourceUrl);
        Assert.AreEqual(string.Empty, editor.Notes);
        Assert.IsFalse(editor.HasInput);
        Assert.IsFalse(page.Frame.HasUnsavedWork, "An editor with nothing typed is unsaved work.");

        editor.SelectedType = editor.Types.Single(choice => choice.Type == CorrespondenceType.CoverLetter);
        editor.ItemDate = new DateTime(2026, 3, 1, 14, 30, 0);
        editor.Title = "  The cover letter  ";
        editor.LocalFile = file;
        editor.SourceUrl = "  https://journal.example.org/submissions/7  ";
        editor.Notes = "  As sent.  ";
        Assert.IsTrue(editor.HasInput);
        Assert.IsTrue(page.Frame.HasUnsavedWork, "Typed values are not pending.");
        editor.SaveCommand.Execute(null);

        Assert.IsNull(list.Editor, "Add Item did not close the editor.");
        Assert.IsTrue(list.ShowsList);
        Assert.IsTrue(page.Section.IsListEnabled);
        CorrespondenceItem added = page.Items[^1];
        Assert.HasCount(6, page.Items);
        Assert.AreEqual(CorrespondenceType.CoverLetter, added.Type);
        Assert.AreEqual(new DateTime(2026, 3, 1), added.ItemDate);
        Assert.AreEqual("The cover letter", added.Title);
        Assert.AreEqual(file, added.LocalFilePath);
        Assert.AreEqual("https://journal.example.org/submissions/7", added.SourceUrl);
        Assert.AreEqual("As sent.", added.Notes);
        Assert.IsFalse(added.IsManagedCopy, "A new item's file is not linked where it is.");
        Assert.IsNotNull(added.RecordedAtUtc, "The new item has no recorded time.");
        Assert.AreEqual(added.Id, list.SelectedRow?.Id, "The new item is not selected.");
        Assert.AreEqual(Short(2026, 3, 1) + " - Cover Letter - The cover letter - LINKED", list.Rows[^1].Text);
        Assert.AreEqual(0, page.Store.Writes, "Add Item wrote the library before the page's Save.");

        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(1, page.Store.Writes);
        Assert.AreEqual("The cover letter", page.Saved.Submissions.Single(item => item.Id == SubmissionId).Correspondence[^1].Title);
        CollectionAssert.AreEqual(before, Files(), "Attaching a file made or took away a file.");
    }

    // Every type of today's list, in today's order and words, is kept and
    // shown in its row.
    [TestMethod]
    public async Task EveryTypeIsKeptInTodaysWords()
    {
        CorrespondencePage page = await CorrespondencePage.Open(Empty());
        CorrespondenceList list = page.List;
        (CorrespondenceType Type, string Label)[] expected =
        [
            (CorrespondenceType.DecisionLetter, "Decision Letter"),
            (CorrespondenceType.ReviewerComments, "Reviewer Comments"),
            (CorrespondenceType.EditorEmail, "Editor Email"),
            (CorrespondenceType.CoverLetter, "Cover Letter"),
            (CorrespondenceType.ResponseToReviewers, "Response to Reviewers"),
            (CorrespondenceType.RevisedManuscript, "Revised Manuscript"),
            (CorrespondenceType.AcceptanceLetter, "Acceptance Letter"),
            (CorrespondenceType.PortalSnapshot, "Portal Snapshot"),
            (CorrespondenceType.Other, "Other"),
        ];

        CollectionAssert.AreEqual(Enum.GetValues<CorrespondenceType>().Order().ToArray(), expected.Select(item => item.Type).Order().ToArray(), "A type of the core is not in the list.");
        foreach ((CorrespondenceType type, string label) in expected)
        {
            list.AddCommand.Execute(null);
            CorrespondenceEditor editor = list.Editor!;
            CollectionAssert.AreEqual(expected.Select(item => item.Label).ToArray(), editor.Types.Select(choice => choice.Label).ToArray());
            editor.SelectedType = editor.Types.Single(choice => choice.Type == type);
            editor.ItemDate = new DateTime(2026, 2, 3);
            editor.Title = "An item";
            editor.SaveCommand.Execute(null);

            Assert.AreEqual(type, page.Items[^1].Type);
            Assert.AreEqual(Short(2026, 2, 3) + " - " + label + " - An item", list.Rows[^1].Text);
            Assert.StartsWith("Type: " + label + Environment.NewLine, list.DetailsText);
        }

        Assert.HasCount(expected.Length, page.Items);
    }

    // Today's checks in today's order, each under its field and one at a
    // time: a chosen file that is not there, a source that is no web
    // address, and a title; a title left empty takes the file's name. A
    // field changed clears its own check.
    [TestMethod]
    public async Task TheChecksStandUnderTheirFieldsInTodaysOrder()
    {
        CorrespondencePage page = await CorrespondencePage.Open(Empty());
        CorrespondenceList list = page.List;
        string file = Write("review-2.txt");

        list.AddCommand.Execute(null);
        CorrespondenceEditor editor = list.Editor!;
        editor.LocalFile = Path.Combine(_root, "not-there.pdf");
        editor.SourceUrl = "ftp://files.example.org/letter";
        editor.SaveCommand.Execute(null);
        Assert.AreEqual("The selected local file could not be found. Choose another file or clear the file field.", editor.FileProblem);
        Assert.AreEqual(string.Empty, editor.SourceProblem, "Two checks showed at once.");
        Assert.AreEqual(string.Empty, editor.TitleProblem, "Two checks showed at once.");
        Assert.AreEqual(CorrespondenceEditorFocus.File, editor.TakeFocusWanted());
        Assert.HasCount(0, page.Items);

        editor.ClearFileCommand.Execute(null);
        Assert.AreEqual(string.Empty, editor.FileProblem, "Clearing the file kept its check.");
        editor.SaveCommand.Execute(null);
        Assert.AreEqual("The source URL must be a valid http:// or https:// address. You may also leave this field blank.", editor.SourceProblem);
        Assert.AreEqual(string.Empty, editor.TitleProblem);
        Assert.AreEqual(CorrespondenceEditorFocus.Source, editor.TakeFocusWanted());

        editor.SourceUrl = "not an address";
        Assert.AreEqual(string.Empty, editor.SourceProblem, "Typing a source kept its check.");
        editor.SaveCommand.Execute(null);
        Assert.IsTrue(editor.HasSourceProblem);

        editor.SourceUrl = "http://journal.example.org/letter";
        editor.SaveCommand.Execute(null);
        Assert.AreEqual("Please enter a title for this item.", editor.TitleProblem);
        Assert.AreEqual(CorrespondenceEditorFocus.Title, editor.TakeFocusWanted());
        Assert.HasCount(0, page.Items);
        Assert.IsNotNull(list.Editor, "A check closed the editor.");

        editor.Title = "   ";
        Assert.AreEqual(string.Empty, editor.TitleProblem);
        editor.LocalFile = file;
        editor.SaveCommand.Execute(null);
        Assert.IsNull(list.Editor);
        Assert.AreEqual("review-2.txt", page.Items.Single().Title, "An empty title did not take the file's name.");
        Assert.AreEqual("http://journal.example.org/letter", page.Items.Single().SourceUrl);
    }

    // Browse... asks the window's picker: the file chosen, and its name as
    // the title when none is typed; a typed title stays; Cancel in the
    // picker changes nothing; Clear takes the file away.
    [TestMethod]
    public async Task BrowseTakesTheFileAndNamesAnUntitledItem()
    {
        var dialogs = new ScriptedDialogs();
        CorrespondencePage page = await CorrespondencePage.Open(Empty(), dialogs);
        string first = Write("decision.pdf");
        string second = Write("decision-signed.pdf");

        page.List.AddCommand.Execute(null);
        CorrespondenceEditor editor = page.List.Editor!;
        await editor.BrowseCommand.ExecuteAsync(null);
        Assert.AreEqual(string.Empty, editor.LocalFile, "A cancelled picker set a file.");
        Assert.AreEqual(1, dialogs.BrowseCalls);

        dialogs.BrowseFile = first;
        await editor.BrowseCommand.ExecuteAsync(null);
        Assert.AreEqual(first, editor.LocalFile);
        Assert.AreEqual("decision.pdf", editor.Title);

        dialogs.BrowseFile = second;
        await editor.BrowseCommand.ExecuteAsync(null);
        Assert.AreEqual(second, editor.LocalFile);
        Assert.AreEqual("decision.pdf", editor.Title, "Browse... replaced a title already there.");

        editor.ClearFileCommand.Execute(null);
        Assert.AreEqual(string.Empty, editor.LocalFile);
        Assert.AreEqual("Select correspondence or manuscript file", CorrespondenceTexts.BrowsePickerTitle);
        Assert.AreEqual("Common documents", CorrespondenceTexts.CommonDocuments);
        CollectionAssert.AreEqual(new[] { "*.pdf", "*.doc", "*.docx", "*.rtf", "*.txt", "*.html", "*.htm", "*.eml", "*.msg" }, CorrespondenceTexts.CommonPatterns.ToArray());
    }

    // Edit opens the item as it stands; Save Changes puts the new values in
    // its place: the same id, the same place in the list, the same recorded
    // time and the same way of keeping its file (a Library item given
    // another file is copied again on save, as today).
    [TestMethod]
    public async Task EditKeepsTheItemsPlaceAndHowItsFileIsKept()
    {
        Manuscript paper = Paper();
        CorrespondencePage page = await CorrespondencePage.Open(paper);
        CorrespondenceList list = page.List;
        string another = Write("our-response-v2.docx");
        DateTime? recorded = page.Items[1].RecordedAtUtc;

        list.SelectedRow = list.Rows[1];
        list.EditCommand.Execute(null);
        CorrespondenceEditor editor = list.Editor ?? throw new AssertFailedException("Edit did not open the editor.");
        Assert.AreEqual("Edit Correspondence or File", editor.Heading);
        Assert.AreEqual("Save Changes", editor.SaveText);
        Assert.AreEqual(CorrespondenceType.ResponseToReviewers, editor.SelectedType.Type);
        Assert.AreEqual(new DateTime(2026, 4, 20), editor.ItemDate);
        Assert.AreEqual("Our response", editor.Title);
        Assert.AreEqual(File(paper, PendingId), editor.LocalFile);
        Assert.IsFalse(editor.HasInput);

        editor.SelectedType = editor.Types.Single(choice => choice.Type == CorrespondenceType.RevisedManuscript);
        editor.ItemDate = new DateTime(2026, 4, 22);
        editor.Title = "Our response, second draft";
        editor.LocalFile = another;
        editor.Notes = "Sent on the 22nd.";
        editor.SaveCommand.Execute(null);

        Assert.IsNull(list.Editor);
        CollectionAssert.AreEqual(new[] { LetterId, PendingId, SnapshotId, MissingId, LibraryId }, page.Items.Select(item => item.Id).ToArray(), "The edit moved or re-made the item.");
        CorrespondenceItem edited = page.Items[1];
        Assert.AreEqual(CorrespondenceType.RevisedManuscript, edited.Type);
        Assert.AreEqual(new DateTime(2026, 4, 22), edited.ItemDate);
        Assert.AreEqual("Our response, second draft", edited.Title);
        Assert.AreEqual(another, edited.LocalFilePath);
        Assert.AreEqual("Sent on the 22nd.", edited.Notes);
        Assert.IsTrue(edited.IsManagedCopy, "The edit changed how the item's file is kept.");
        Assert.AreEqual(recorded, edited.RecordedAtUtc, "The edit changed when the item was recorded.");
        Assert.IsNotNull(edited.LastModifiedAtUtc, "The edit left no changed time.");
        Assert.AreEqual(PendingId, list.SelectedRow?.Id);
        Assert.AreEqual(Short(2026, 4, 22) + " - Revised Manuscript - Our response, second draft - LIBRARY COPY PENDING", list.Rows[1].Text);
    }

    // Clear on an item marked for the Library leaves an item with no file,
    // and so none to copy: its row has no mark, and nothing in the library
    // names a Library copy that has no path, which a restore refuses
    // (PortableRestoreService.ValidateManagedFiles), so that a backup of
    // the library would not pass its own check.
    [TestMethod]
    public async Task ClearingALibraryItemsFileLeavesNoLibraryMark()
    {
        Manuscript paper = Paper();
        CorrespondencePage page = await CorrespondencePage.Open(paper);
        CorrespondenceList list = page.List;
        string copy = File(paper, LibraryId);

        list.SelectedRow = list.Rows.Single(row => row.Id == LibraryId);
        list.EditCommand.Execute(null);
        list.Editor!.ClearFileCommand.Execute(null);
        list.Editor.SaveCommand.Execute(null);

        CorrespondenceItem cleared = page.Items.Single(item => item.Id == LibraryId);
        Assert.AreEqual(string.Empty, cleared.LocalFilePath);
        Assert.IsFalse(cleared.IsManagedCopy, "An item with no file is still marked as a Library copy.");
        Assert.AreEqual(Short(2026, 6, 1) + " - Acceptance Letter - Accepted", list.SelectedRow?.Text);
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.IsTrue(System.IO.File.Exists(copy), "Clear, or the save after it, deleted the Library copy.");
    }

    // Remove asks today's question, No its default: No keeps the item, Yes
    // takes the record out, selects nothing and deletes no file.
    [TestMethod]
    public async Task RemoveAsksTodaysQuestionAndDeletesNoFile()
    {
        var dialogs = new ScriptedDialogs();
        Manuscript paper = Paper();
        CorrespondencePage page = await CorrespondencePage.Open(paper, dialogs);
        CorrespondenceList list = page.List;
        string letter = File(paper, LetterId);
        string[] before = Files();

        list.SelectedRow = list.Rows[0];
        dialogs.Answers.Enqueue(1);
        await list.RemoveCommand.ExecuteAsync(null);
        WindowQuestion asked = dialogs.Asked.Single();
        Assert.AreEqual("Remove Correspondence", asked.Caption);
        Assert.AreEqual(
            "Remove 'Decision of April' from this submission?" + Environment.NewLine + Environment.NewLine +
            "The correspondence record will be removed. The original file will not be deleted.",
            asked.Text);
        CollectionAssert.AreEqual(new[] { "_Yes", "_No" }, asked.Choices.ToArray());
        Assert.AreEqual(1, asked.DefaultChoice, "Remove's default is not No.");
        Assert.AreEqual(1, asked.CancelChoice);
        Assert.HasCount(5, page.Items, "No removed the item.");
        Assert.AreEqual(LetterId, list.SelectedRow?.Id);

        dialogs.Answers.Enqueue(0);
        await list.RemoveCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { PendingId, SnapshotId, MissingId, LibraryId }, page.Items.Select(item => item.Id).ToArray());
        Assert.IsNull(list.SelectedRow, "A row is selected after Remove.");
        Assert.AreEqual("Select an item to view its details.", list.DetailsText);
        Assert.IsTrue(page.Frame.HasUnsavedWork);

        Assert.IsTrue(await page.Frame.SaveAsync());
        CollectionAssert.AreEqual(before, Files(), "Remove, or the save after it, deleted or made a file.");
        Assert.IsTrue(System.IO.File.Exists(letter), "Remove deleted the item's file.");
    }

    // A removed item whose file is its Library copy: the record goes, and
    // the copy stays where it is through the page's Save, as today (only a
    // deleted manuscript's copies are moved, by the core's save).
    [TestMethod]
    public async Task ARemovedLibraryItemsCopyStays()
    {
        var dialogs = new ScriptedDialogs();
        Manuscript paper = Paper();
        CorrespondencePage page = await CorrespondencePage.Open(paper, dialogs);
        CorrespondenceList list = page.List;
        string copy = File(paper, LibraryId);

        list.SelectedRow = list.Rows.Single(row => row.Id == LibraryId);
        dialogs.Answers.Enqueue(0);
        await list.RemoveCommand.ExecuteAsync(null);
        Assert.IsFalse(page.Items.Any(item => item.Id == LibraryId));
        Assert.IsTrue(System.IO.File.Exists(copy), "Remove deleted the Library copy before the page was saved.");

        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.IsTrue(System.IO.File.Exists(copy), "The save after Remove deleted the Library copy.");

        Manuscript second = Paper();
        CorrespondencePage discarded = await CorrespondencePage.Open(second, dialogs);
        discarded.List.SelectedRow = discarded.List.Rows.Single(row => row.Id == LibraryId);
        dialogs.Answers.Enqueue(0);
        await discarded.List.RemoveCommand.ExecuteAsync(null);
        Assert.IsFalse(discarded.Items.Any(item => item.Id == LibraryId));
        discarded.Frame.Discard();
        Assert.IsTrue(discarded.Items.Any(item => item.Id == LibraryId), "Discard did not bring the removed item back.");
        Assert.IsTrue(System.IO.File.Exists(File(second, LibraryId)), "A saved item's file is gone after Discard.");
    }

    // Link Files... and Copy to Library... ask the window's picker under
    // today's titles and add a file for each path: dated today, Other, under
    // the file's name; a file that is not there or already attached is
    // skipped, and today's notice says so. Link keeps the files where they
    // are; Copy marks them for the Library, and nothing is copied yet.
    [TestMethod]
    public async Task LinkFilesAndCopyToLibraryAddFilesAsToday()
    {
        var dialogs = new ScriptedDialogs();
        CorrespondencePage page = await CorrespondencePage.Open(Empty(), dialogs);
        CorrespondenceList list = page.List;
        string first = Write("review-1.pdf");
        string second = Write("review-2.pdf");
        string third = Write("revised.docx");
        string gone = Path.Combine(_root, "gone.pdf");
        string[] before = Files();

        await list.LinkFilesCommand.ExecuteAsync(null);
        Assert.HasCount(0, page.Items, "A cancelled picker added a file.");
        Assert.AreEqual(string.Empty, list.Message);

        dialogs.Files = [first, second];
        await list.LinkFilesCommand.ExecuteAsync(null);
        Assert.AreEqual("Link files to this submission", dialogs.Titles[^1]);
        CollectionAssert.AreEqual(new[] { first, second }, page.Items.Select(item => item.LocalFilePath).ToArray());
        Assert.IsTrue(page.Items.All(item => item.Type == CorrespondenceType.Other && item.ItemDate == CoreClock.Now.Date && !item.IsManagedCopy && item.Notes == string.Empty && item.SourceUrl == string.Empty));
        CollectionAssert.AreEqual(new[] { "review-1.pdf", "review-2.pdf" }, page.Items.Select(item => item.Title).ToArray());
        Assert.AreEqual(page.Items[^1].Id, list.SelectedRow?.Id, "The last file added is not selected.");
        Assert.AreEqual(string.Empty, list.Message, "A notice showed though nothing was skipped.");
        Assert.EndsWith(" - Other - review-2.pdf - LINKED", list.Rows[^1].Text);

        dialogs.Files = [first, third, gone, third];
        await list.CopyFilesCommand.ExecuteAsync(null);
        Assert.AreEqual("Copy files into the PaperRoute Library", dialogs.Titles[^1]);
        Assert.HasCount(3, page.Items);
        CorrespondenceItem copied = page.Items[^1];
        Assert.AreEqual(third, copied.LocalFilePath, "The file marked for the Library does not keep the path chosen until the save.");
        Assert.IsTrue(copied.IsManagedCopy);
        Assert.AreEqual("1 file added. 3 files were skipped.", list.Message);
        Assert.EndsWith(" - Other - revised.docx - LIBRARY COPY PENDING", list.Rows[^1].Text);
        Assert.Contains("Storage: Will copy to PaperRoute Library when saved", list.DetailsText);

        dialogs.Files = [first, gone];
        await list.LinkFilesCommand.ExecuteAsync(null);
        Assert.HasCount(3, page.Items);
        Assert.AreEqual("No new files were added. The selected files were either unavailable or already attached.", list.Message);

        Assert.AreEqual("2 files added. 1 file was skipped.", CorrespondenceTexts.FilesAdded(2, 1));
        Assert.AreEqual(0, page.Store.Writes, "Adding files wrote the library before the page's Save.");
        CollectionAssert.AreEqual(before, Files(), "Adding files copied, made or took away a file before the page's Save.");
    }

    // Files dropped on the list ask today's question, Yes its default and
    // Cancel its Esc: Cancel adds nothing, No links the files where they
    // are, Yes marks them for the Library.
    [TestMethod]
    public async Task DroppedFilesAskHowToKeepThem()
    {
        var dialogs = new ScriptedDialogs();
        CorrespondencePage page = await CorrespondencePage.Open(Empty(), dialogs);
        CorrespondenceList list = page.List;
        string first = Write("dropped-1.pdf");
        string second = Write("dropped-2.pdf");
        string[] before = Files();

        dialogs.Answers.Enqueue(2);
        await list.DropFilesAsync([first]);
        WindowQuestion one = dialogs.Asked.Single();
        Assert.AreEqual("Add Files", one.Caption);
        Assert.AreEqual(
            Lines(
                "How should PaperRoute handle the dropped file?",
                string.Empty,
                "YES  \u2014 Copy into the PaperRoute Library when you save this manuscript",
                "NO   \u2014 Link to the file in its current location",
                "CANCEL \u2014 Do nothing"),
            one.Text);
        CollectionAssert.AreEqual(new[] { "_Yes", "_No", "_Cancel" }, one.Choices.ToArray());
        Assert.AreEqual(0, one.DefaultChoice);
        Assert.AreEqual(2, one.CancelChoice);
        Assert.HasCount(0, page.Items, "Cancel added the dropped file.");

        dialogs.Answers.Enqueue(1);
        await list.DropFilesAsync([first, second]);
        Assert.AreEqual(
            Lines(
                "How should PaperRoute handle the dropped files?",
                string.Empty,
                "YES  \u2014 Copy into the PaperRoute Library when you save this manuscript",
                "NO   \u2014 Link to the files in their current location",
                "CANCEL \u2014 Do nothing"),
            dialogs.Asked[^1].Text);
        Assert.HasCount(2, page.Items);
        Assert.IsFalse(page.Items.Any(item => item.IsManagedCopy), "No marked the files for the Library.");

        string third = Write("dropped-3.pdf");
        before = Files();
        dialogs.Answers.Enqueue(0);
        await list.DropFilesAsync([third, first]);
        Assert.HasCount(3, page.Items);
        Assert.IsTrue(page.Items[^1].IsManagedCopy, "Yes did not mark the file for the Library.");
        Assert.AreEqual(third, page.Items[^1].LocalFilePath);
        Assert.AreEqual("1 file added. 1 file was skipped.", list.Message);

        await list.DropFilesAsync([]);
        Assert.HasCount(3, dialogs.Asked, "A drop with no file asked.");
        CollectionAssert.AreEqual(before, Files(), "A drop copied, made or took away a file before the page's Save.");
    }

    // Open File goes through the page's way of opening a file: a file that
    // is not there says so in today's words and opens nothing; a program or
    // script opens only after a Yes; a file that does not open says so. A
    // double-click opens a row's file, and edits a row that has none.
    [TestMethod]
    public async Task OpenFileUsesThePagesWayAndSaysWhatWentWrong()
    {
        Manuscript paper = Paper();
        string script = Write("run-me.cmd");
        paper.Submissions.Single(item => item.Id == SubmissionId).Correspondence.Add(
            new CorrespondenceItem { ItemDate = new DateTime(2026, 6, 2), Type = CorrespondenceType.Other, Title = "A script", LocalFilePath = script });
        CorrespondencePage page = await CorrespondencePage.Open(paper);
        CorrespondenceList list = page.List;
        string letter = File(paper, LetterId);
        string missing = File(paper, MissingId);

        list.SelectedRow = list.Rows[0];
        await list.OpenFileCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { letter }, page.Opens.Files);
        Assert.AreEqual(string.Empty, list.Message);

        page.Opens.FileOpens = false;
        await list.OpenFileCommand.ExecuteAsync(null);
        Assert.AreEqual("The file could not be opened.", list.Message);
        page.Opens.FileOpens = true;

        list.SelectedRow = list.Rows.Single(row => row.Id == MissingId);
        Assert.AreEqual(string.Empty, list.Message, "Another row kept the last row's message.");
        await list.OpenFileCommand.ExecuteAsync(null);
        Assert.AreEqual(
            Lines("The linked file could not be found.", string.Empty, missing, string.Empty, "Use Edit to point this record to the file's new location."),
            list.Message);
        Assert.HasCount(2, page.Opens.Files, "A file that is not there was opened.");

        list.SelectedRow = list.Rows[^1];
        await list.OpenFileCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { script }, page.Opens.ProgramQuestions);
        Assert.HasCount(2, page.Opens.Files, "A script opened after a No.");
        page.Opens.ProgramAnswer = true;
        await list.OpenFileCommand.ExecuteAsync(null);
        Assert.AreEqual(script, page.Opens.Files[^1]);

        list.SelectedRow = list.Rows[0];
        list.Activate();
        Assert.AreEqual(letter, page.Opens.Files[^1], "A double-click did not open the row's file.");
        Assert.IsNull(list.Editor);
        list.SelectedRow = list.Rows.Single(row => row.Id == SnapshotId);
        list.Activate();
        Assert.AreEqual(SnapshotId, list.Editor?.ItemId, "A double-click on a row with no file did not open the editor.");
    }

    // Open Source goes through the page's way of opening a link, for a web
    // address only; one that does not open, or is no web address, says so.
    [TestMethod]
    public async Task OpenSourceOpensAWebAddressOnly()
    {
        Manuscript paper = Paper();
        paper.Submissions.Single(item => item.Id == SubmissionId).Correspondence.Add(
            new CorrespondenceItem { ItemDate = new DateTime(2026, 6, 2), Type = CorrespondenceType.Other, Title = "Not the web", SourceUrl = "file:///etc/hosts" });
        CorrespondencePage page = await CorrespondencePage.Open(paper);
        CorrespondenceList list = page.List;

        list.SelectedRow = list.Rows.Single(row => row.Id == SnapshotId);
        await list.OpenSourceCommand.ExecuteAsync(null);
        Assert.AreEqual("https://portal.example.org/status/42", page.Opens.Links.Single().AbsoluteUri);
        Assert.AreEqual(string.Empty, list.Message);

        page.Opens.LinkOpens = false;
        await list.OpenSourceCommand.ExecuteAsync(null);
        Assert.AreEqual("The source URL could not be opened.", list.Message);
        page.Opens.LinkOpens = true;

        list.SelectedRow = list.Rows[^1];
        Assert.IsTrue(list.OpenSourceCommand.CanExecute(null));
        await list.OpenSourceCommand.ExecuteAsync(null);
        Assert.HasCount(2, page.Opens.Links, "An address that is no web address was opened.");
        Assert.AreEqual("The source URL could not be opened.", list.Message);
    }

    // Cancel drops what was typed; the page's Save with typed values stops
    // and says so under the editor's button; Discard drops an item kept.
    // The file attached is neither copied nor deleted by any of them.
    [TestMethod]
    public async Task CancelAndDiscardDropTheItemAndLeaveNoFile()
    {
        var dialogs = new ScriptedDialogs();
        CorrespondencePage page = await CorrespondencePage.Open(Paper(), dialogs);
        CorrespondenceList list = page.List;
        string file = Write("typed-and-dropped.pdf");
        string[] before = Files();

        list.AddCommand.Execute(null);
        list.Editor!.Title = "Typed.";
        list.Editor.LocalFile = file;
        Assert.IsTrue(page.Frame.HasUnsavedWork, "Typed values are not pending.");
        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreEqual(CorrespondenceList.EditorField, page.Frame.Problems.Single().Field);
        Assert.AreEqual("Choose Add Item to keep this item, or Cancel.", list.Editor.UnfinishedProblem);

        list.Editor.CancelCommand.Execute(null);
        Assert.IsNull(list.Editor);
        Assert.HasCount(5, page.Items);
        Assert.IsFalse(page.Frame.HasUnsavedWork);

        list.SelectedRow = list.Rows[0];
        list.EditCommand.Execute(null);
        list.Editor!.Notes = "Changed and not kept.";
        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.AreEqual("Choose Save Changes to keep these changes, or Cancel.", list.Editor.UnfinishedProblem);
        list.Editor.CancelCommand.Execute(null);
        Assert.AreEqual("Major revision asked.", page.Items[0].Notes);

        dialogs.Files = [file];
        await list.CopyFilesCommand.ExecuteAsync(null);
        list.AddCommand.Execute(null);
        list.Editor!.Title = "Kept, then discarded.";
        list.Editor.LocalFile = file;
        list.Editor.SaveCommand.Execute(null);
        Assert.HasCount(7, page.Items);

        page.Frame.Discard();
        Assert.HasCount(5, page.Items, "Discard kept an item.");
        Assert.IsNull(list.Editor);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.AreEqual(0, page.Store.Writes);
        CollectionAssert.AreEqual(before, Files(), "Cancel or Discard copied, made or took away a file.");

        list.AddCommand.Execute(null);
        Assert.IsTrue(await page.Frame.SaveAsync(), "An editor with nothing typed stopped the save.");
        Assert.IsNull(list.Editor, "The save left an untouched editor open.");
    }

    // A save that fails keeps the items added and edited, as unsaved work,
    // and the files they name; the next Save writes them.
    [TestMethod]
    public async Task AFailedSaveKeepsTheEditAndTheFiles()
    {
        var dialogs = new ScriptedDialogs();
        Manuscript paper = Paper();
        CorrespondencePage page = await CorrespondencePage.Open(paper, dialogs);
        CorrespondenceList list = page.List;
        string file = Write("kept-through-a-failure.pdf");
        string[] before = Files();

        dialogs.Files = [file];
        await list.CopyFilesCommand.ExecuteAsync(null);
        list.SelectedRow = list.Rows[0];
        list.EditCommand.Execute(null);
        list.Editor!.Title = "Decision of April, corrected";
        list.Editor.SaveCommand.Execute(null);

        page.Store.Results.Enqueue(ManuscriptSaveResult.Failed("The disk is full.", authorLibraryWritten: false));
        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.IsTrue(page.Frame.HasUnsavedWork, "The failed save dropped the unsaved work.");
        Assert.HasCount(6, page.Items);
        Assert.AreEqual("Decision of April, corrected", page.Items[0].Title);
        Assert.AreEqual(file, page.Items[^1].LocalFilePath);
        Assert.IsTrue(page.Items[^1].IsManagedCopy);
        Assert.AreEqual("Decision of April", page.Saved.Submissions.Single(item => item.Id == SubmissionId).Correspondence[0].Title);
        CollectionAssert.AreEqual(before, Files(), "The failed save copied, made or took away a file.");

        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.HasCount(6, page.Saved.Submissions.Single(item => item.Id == SubmissionId).Correspondence);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // The item editor and the section's other editors lock each other:
    // while one is open, the others' buttons are off, and a drop asks
    // nothing.
    [TestMethod]
    public async Task TheItemEditorAndTheOtherEditorsLockEachOther()
    {
        var dialogs = new ScriptedDialogs();
        CorrespondencePage page = await CorrespondencePage.Open(Paper(), dialogs);
        CorrespondenceList list = page.List;
        string file = Write("dropped-while-editing.pdf");

        list.SelectedRow = list.Rows[0];
        list.AddCommand.Execute(null);
        Assert.IsFalse(page.Section.Decisions.AddCommand.CanExecute(null), "Add Decision is on while the item editor is open.");
        Assert.IsFalse(page.Section.Responses.AddCommand.CanExecute(null), "Add Comment... is on while the item editor is open.");
        Assert.IsFalse(page.Section.RecordCommand.CanExecute(null), "Record Submission... is on while the item editor is open.");
        Assert.IsFalse(page.Section.IsListEnabled, "The submissions list and the tabs stayed on while the item editor is open.");
        Assert.IsFalse(page.Overview.RevisionDeadline.OpenCommand.CanExecute(null), "The Overview's Set / Edit... is on while the item editor is open.");
        Assert.IsFalse(list.LinkFilesCommand.CanExecute(null));
        Assert.IsFalse(list.CopyFilesCommand.CanExecute(null));
        Assert.IsFalse(list.EditCommand.CanExecute(null));
        Assert.IsFalse(list.RemoveCommand.CanExecute(null));
        await list.DropFilesAsync([file]);
        Assert.HasCount(0, dialogs.Asked, "A drop asked while the item editor is open.");
        list.Editor!.CancelCommand.Execute(null);
        Assert.IsTrue(page.Section.Decisions.AddCommand.CanExecute(null));

        page.Section.Decisions.AddCommand.Execute(null);
        Assert.IsNotNull(page.Section.Decisions.Editor);
        Assert.IsFalse(list.AddCommand.CanExecute(null), "+ Add Item is on while the decision editor is open.");
        Assert.IsFalse(list.EditCommand.CanExecute(null), "Edit is on while the decision editor is open.");
        Assert.IsFalse(list.RemoveCommand.CanExecute(null));
        Assert.IsFalse(list.LinkFilesCommand.CanExecute(null));
        Assert.IsTrue(list.OpenFileCommand.CanExecute(null), "Open File is off though it writes nothing.");
        await list.DropFilesAsync([file]);
        Assert.HasCount(0, dialogs.Asked, "A drop asked while the decision editor is open.");
        page.Section.Decisions.Editor!.CancelCommand.Execute(null);

        page.Section.Responses.AddCommand.Execute(null);
        Assert.IsFalse(list.AddCommand.CanExecute(null), "+ Add Item is on while the comment editor is open.");
        page.Section.Responses.Editor!.CancelCommand.Execute(null);

        page.Section.EditCommand.Execute(null);
        Assert.IsTrue(page.Section.IsEditing);
        Assert.IsFalse(list.AddCommand.CanExecute(null), "+ Add Item is on while the submission editor is open.");
        Assert.HasCount(5, page.Items);
    }

    // A read-only library: nothing that writes is on, each says why, and a
    // drop asks nothing. Open File and Open Source write nothing and stay on.
    [TestMethod]
    public async Task AReadOnlyLibraryOffersNoWriteButOpens()
    {
        var dialogs = new ScriptedDialogs();
        Manuscript paper = Paper();
        CorrespondencePage page = await CorrespondencePage.Open(paper, dialogs, canSave: false);
        CorrespondenceList list = page.List;
        string letter = File(paper, LetterId);

        list.SelectedRow = list.Rows.Single(row => row.Id == SnapshotId);
        Assert.IsFalse(list.Activate(), "A double-click on a row with no file did something in a read-only library.");
        list.SelectedRow = list.Rows[0];
        Assert.IsFalse(list.AddCommand.CanExecute(null));
        Assert.IsFalse(list.EditCommand.CanExecute(null));
        Assert.IsFalse(list.RemoveCommand.CanExecute(null));
        Assert.IsFalse(list.LinkFilesCommand.CanExecute(null));
        Assert.IsFalse(list.CopyFilesCommand.CanExecute(null));
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, list.WhyNoWrite);
        list.AddCommand.Execute(null);
        list.EditCommand.Execute(null);
        await list.RemoveCommand.ExecuteAsync(null);
        await list.LinkFilesCommand.ExecuteAsync(null);
        await list.DropFilesAsync([letter]);
        Assert.IsNull(list.Editor, "An editor opened in a read-only library.");
        Assert.HasCount(0, dialogs.Asked, "A read-only library asked a question that writes.");
        Assert.HasCount(5, page.Items);

        Assert.IsTrue(list.OpenFileCommand.CanExecute(null), "Open File is off in a read-only library.");
        await list.OpenFileCommand.ExecuteAsync(null);
        Assert.IsTrue(list.Activate(), "A double-click does not open a row's file in a read-only library.");
        CollectionAssert.AreEqual(new[] { letter, letter }, page.Opens.Files);
        list.SelectedRow = list.Rows.Single(row => row.Id == SnapshotId);
        Assert.IsTrue(list.OpenSourceCommand.CanExecute(null), "Open Source is off in a read-only library.");
        await list.OpenSourceCommand.ExecuteAsync(null);
        Assert.HasCount(1, page.Opens.Links);
    }

    // While library work runs: nothing that writes is on, each says why,
    // and a button pressed anyway keeps nothing; Open File stays on. When
    // the work ends the editor keeps what was typed.
    [TestMethod]
    public async Task ABusyLibraryOffersNoWriteUntilItsWorkEnds()
    {
        var dialogs = new ScriptedDialogs();
        Manuscript paper = Paper();
        CorrespondencePage page = await CorrespondencePage.Open(paper, dialogs);
        CorrespondenceList list = page.List;
        dialogs.BrowseFile = Write("chosen-while-busy.pdf");

        list.SelectedRow = list.Rows[0];
        page.Session.SetWorking(true);
        Assert.IsFalse(list.AddCommand.CanExecute(null));
        Assert.IsFalse(list.EditCommand.CanExecute(null));
        Assert.IsFalse(list.RemoveCommand.CanExecute(null));
        Assert.IsFalse(list.LinkFilesCommand.CanExecute(null));
        Assert.IsFalse(list.CopyFilesCommand.CanExecute(null));
        Assert.AreEqual(LibrarySaveReport.SavingText, list.WhyNoWrite);
        Assert.IsTrue(list.OpenFileCommand.CanExecute(null), "Open File is off while library work runs.");
        await list.OpenFileCommand.ExecuteAsync(null);
        Assert.HasCount(1, page.Opens.Files);
        page.Session.SetWorking(false);

        list.AddCommand.Execute(null);
        CorrespondenceEditor editor = list.Editor!;
        editor.Title = "Typed while busy.";
        page.Session.SetWorking(true);
        Assert.IsFalse(editor.SaveCommand.CanExecute(null), "Add Item stayed on while library work runs.");
        Assert.IsFalse(editor.BrowseCommand.CanExecute(null), "Browse... stayed on while library work runs.");
        Assert.AreEqual(LibrarySaveReport.SavingText, editor.WhyNoWrite);
        editor.SaveCommand.Execute(null);
        Assert.HasCount(5, page.Items, "An item was kept while library work runs.");
        Assert.IsNotNull(list.Editor);

        page.Session.SetWorking(false);
        Assert.IsTrue(editor.SaveCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, editor.WhyNoWrite);
        editor.SaveCommand.Execute(null);
        Assert.HasCount(6, page.Items);
        Assert.AreEqual("Typed while busy.", page.Items[^1].Title);
    }

    // A question answered after the library turned busy changes nothing.
    [TestMethod]
    public async Task AnAnswerGivenWhileTheLibraryIsBusyChangesNothing()
    {
        var dialogs = new ScriptedDialogs();
        CorrespondencePage page = await CorrespondencePage.Open(Paper(), dialogs);
        CorrespondenceList list = page.List;
        string file = Write("answered-late.pdf");

        list.SelectedRow = list.Rows[0];
        dialogs.Answers.Enqueue(0);
        dialogs.WhileAsking = () => page.Session.SetWorking(true);
        await list.RemoveCommand.ExecuteAsync(null);
        Assert.HasCount(5, page.Items, "Remove took the item out while library work runs.");

        page.Session.SetWorking(false);
        dialogs.Answers.Enqueue(0);
        await list.DropFilesAsync([file]);
        Assert.HasCount(5, page.Items, "A drop added a file while library work runs.");
        page.Session.SetWorking(false);

        dialogs.WhileAsking = null;
        dialogs.Files = [file];
        dialogs.WhilePicking = () => page.Session.SetWorking(true);
        await list.LinkFilesCommand.ExecuteAsync(null);
        Assert.HasCount(5, page.Items, "Link Files... added a file while library work runs.");
    }

    // Each submission opens on Editorial History with nothing selected in
    // its Correspondence & Files, which show that submission's own items.
    [TestMethod]
    public async Task AnotherSubmissionOpensOnEditorialHistoryWithItsOwnItems()
    {
        Manuscript paper = Paper();
        var earlier = new JournalSubmission { Id = EarlierSubmissionId, JournalName = "Journal of Earlier Tries", SubmittedDate = new DateTime(2025, 11, 3) };
        earlier.Correspondence.Add(new CorrespondenceItem { ItemDate = new DateTime(2025, 12, 1), Type = CorrespondenceType.EditorEmail, Title = "A desk rejection" });
        paper.Submissions.Insert(0, earlier);
        CorrespondencePage page = await CorrespondencePage.Open(paper);
        CorrespondenceList list = page.List;

        Assert.AreEqual(SubmissionsSection.DecisionsTab, page.Section.DetailTab, "The page did not open on Editorial History.");
        Assert.HasCount(5, list.Rows, "The latest submission's items are not shown.");
        page.Section.DetailTab = SubmissionsSection.CorrespondenceTab;
        Assert.IsTrue(page.Section.ShowsCorrespondence);
        Assert.IsFalse(page.Section.ShowsDecisions);
        list.SelectedRow = list.Rows[3];
        await list.OpenFileCommand.ExecuteAsync(null);
        Assert.IsTrue(list.HasMessage);

        page.Section.SelectedRow = page.Section.Rows.Single(row => row.Id == EarlierSubmissionId);
        Assert.AreEqual(SubmissionsSection.DecisionsTab, page.Section.DetailTab, "Another submission did not open on Editorial History.");
        Assert.AreEqual(Short(2025, 12, 1) + " - Editor Email - A desk rejection", list.Rows.Single().Text);
        Assert.IsNull(list.SelectedRow);
        Assert.IsFalse(list.HasMessage, "Another submission kept the last one's message.");

        page.Section.DetailTab = SubmissionsSection.CorrespondenceTab;
        list.AddCommand.Execute(null);
        list.Editor!.Title = "For the earlier submission";
        list.Editor.SaveCommand.Execute(null);
        Assert.HasCount(2, page.Working.Submissions.Single(item => item.Id == EarlierSubmissionId).Correspondence);
        Assert.HasCount(5, page.Items, "The item went to the wrong submission.");

        list.AddCommand.Execute(null);
        page.Section.SelectedRow = page.Section.Rows.Single(row => row.Id == SubmissionId);
        Assert.IsNull(list.Editor, "The editor stayed open on another submission.");
    }

    // Save stopped on the editor's typed values: asked where the problem
    // is, the page shows this tab and asks the editor's button for the
    // keyboard.
    [TestMethod]
    public async Task AStoppedSaveShowsTheTabAndTheEditorsButton()
    {
        CorrespondencePage page = await CorrespondencePage.Open(Paper());
        CorrespondenceList list = page.List;

        page.Section.DetailTab = SubmissionsSection.CorrespondenceTab;
        list.AddCommand.Execute(null);
        CorrespondenceEditor editor = list.Editor!;
        editor.Notes = "Typed and not kept.";
        Assert.AreEqual(CorrespondenceEditorFocus.Type, editor.TakeFocusWanted());
        page.Section.DetailTab = SubmissionsSection.DecisionsTab;

        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.AreEqual(CorrespondenceList.EditorField, page.Frame.Problems.Single().Field);
        Assert.AreEqual(SubmissionsSection.CorrespondenceTab, page.Section.DetailTab, "The stopped save did not show the Correspondence & Files tab.");
        Assert.AreEqual(CorrespondenceEditorFocus.Save, editor.TakeFocusWanted());
        Assert.IsTrue(editor.HasUnfinishedProblem);
    }

    // The paper: one submission with five items in this order: a linked
    // decision letter, a response marked for the Library and not yet
    // copied, a portal snapshot with a source and no file, a linked review
    // whose file is not there, and an acceptance letter in its Library folder.
    private Manuscript Paper()
    {
        Manuscript paper = Papers.Paper("A Study of Letters", PaperStage.Revision, journal: Journal);
        var submission = new JournalSubmission { Id = SubmissionId, JournalName = Journal, SubmittedDate = new DateTime(2026, 3, 2) };
        submission.Decisions.Add(new EditorialDecisionEvent { Decision = EditorialDecision.MajorRevision, DecisionDate = new DateTime(2026, 4, 9) });
        paper.Submissions.Add(submission);
        submission.Correspondence.Add(new CorrespondenceItem
        {
            Id = LetterId,
            ItemDate = new DateTime(2026, 4, 9),
            Type = CorrespondenceType.DecisionLetter,
            Title = "Decision of April",
            Notes = "Major revision asked.",
            LocalFilePath = Write(Path.Combine("letters", paper.Id.ToString("N"), "decision-april.pdf")),
        });
        submission.Correspondence.Add(new CorrespondenceItem
        {
            Id = PendingId,
            RecordedAtUtc = new DateTime(2026, 4, 20, 9, 0, 0, DateTimeKind.Utc),
            ItemDate = new DateTime(2026, 4, 20),
            Type = CorrespondenceType.ResponseToReviewers,
            Title = "Our response",
            LocalFilePath = Write(Path.Combine("letters", paper.Id.ToString("N"), "our-response.docx")),
            IsManagedCopy = true,
        });
        submission.Correspondence.Add(new CorrespondenceItem
        {
            Id = SnapshotId,
            ItemDate = new DateTime(2026, 3, 2),
            Type = CorrespondenceType.PortalSnapshot,
            Title = "The portal on the day",
            SourceUrl = "https://portal.example.org/status/42",
        });
        submission.Correspondence.Add(new CorrespondenceItem
        {
            Id = MissingId,
            ItemDate = new DateTime(2026, 5, 1),
            Type = CorrespondenceType.ReviewerComments,
            Title = "The second review",
            LocalFilePath = Path.Combine(_root, "letters", paper.Id.ToString("N"), "review-not-there.pdf"),
        });
        submission.Correspondence.Add(new CorrespondenceItem
        {
            Id = LibraryId,
            ItemDate = new DateTime(2026, 6, 1),
            Type = CorrespondenceType.AcceptanceLetter,
            Title = "Accepted",
            LocalFilePath = Write(Path.Combine("library", paper.Id.ToString("N"), SubmissionId.ToString("N"), LibraryId.ToString("N"), "accepted_0a1b2c3d.pdf")),
            IsManagedCopy = true,
        });
        return paper;
    }

    // A paper whose one submission has no items.
    private static Manuscript Empty()
    {
        Manuscript paper = Papers.Paper("A Study with No Letters", PaperStage.UnderReview, journal: Journal);
        paper.Submissions.Add(new JournalSubmission { Id = SubmissionId, JournalName = Journal, SubmittedDate = new DateTime(2026, 3, 2) });
        return paper;
    }

    // The file an item of the paper names.
    private static string File(Manuscript paper, Guid itemId) =>
        paper.Submissions.Single(item => item.Id == SubmissionId).Correspondence.Single(item => item.Id == itemId).LocalFilePath;

    // A file of the test's own, under its folder.
    private string Write(string name)
    {
        string path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, "The text of " + Path.GetFileName(name) + ".");
        return path;
    }

    // Every file under the test's folder, with its length.
    private string[] Files() =>
        [.. Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(_root, path).Replace(Path.DirectorySeparatorChar, '/') + ":" + new FileInfo(path).Length.ToString(CultureInfo.InvariantCulture))
            .Order(StringComparer.Ordinal)];

    private static string Short(int year, int month, int day) => new DateTime(year, month, day).ToString("MMM d, yyyy", CultureInfo.CurrentCulture);

    private static string Long(int year, int month, int day) => new DateTime(year, month, day).ToString("MMMM d, yyyy", CultureInfo.CurrentCulture);

    private static string Lines(params string[] lines) => string.Join(Environment.NewLine, lines);

    // The shell's manuscript page at the paper's Submissions section, over a
    // library in memory, its window's dialogs those given; the page's ways
    // of opening a file and a link are this test's own, and open nothing.
    private sealed class CorrespondencePage
    {
        private CorrespondencePage(AuthorsTestSession session, ManuscriptEditorViewModel frame)
        {
            Session = session;
            Frame = frame;
            Section = frame.Sections.OfType<SubmissionsSection>().Single();
            frame.PageInteractions = Opens;
        }

        public AuthorsTestSession Session { get; }

        public FakeManuscriptStore Store => Session.Store;

        public ManuscriptEditorViewModel Frame { get; }

        public SubmissionsSection Section { get; }

        public CorrespondenceList List => Section.Correspondence;

        public PaperRoute.ViewModels.ManuscriptPage.Overview.OverviewSection Overview =>
            Frame.Sections.OfType<PaperRoute.ViewModels.ManuscriptPage.Overview.OverviewSection>().Single();

        public RecordedOpens Opens { get; } = new();

        public Manuscript Saved => Store.Manuscripts.Single();

        public Manuscript Working => Frame.Copy.Working;

        // The working copy's items of the test's submission.
        public List<CorrespondenceItem> Items => Working.Submissions.Single(item => item.Id == SubmissionId).Correspondence;

        public static async Task<CorrespondencePage> Open(Manuscript paper, IWindowDialogs? dialogs = null, bool canSave = true)
        {
            var session = new AuthorsTestSession([paper], new AuthorLibraryData());
            session.Store.CanSave = canSave;
            var navigator = new Navigator(PageCatalog.Standard, session, new DialogLog(dialogs ?? NoWindowDialogs.Instance), new QueuedUiDispatcher(), new ManualDebouncer());
            Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id, SubmissionsSection.SectionKey)), "The navigator did not show the manuscript page.");
            var frame = navigator.CurrentPage as ManuscriptEditorViewModel
                ?? throw new AssertFailedException($"The page shown is {navigator.CurrentPage?.GetType().Name}.");
            return new CorrespondencePage(session, frame);
        }
    }

    // The page's ways of opening a file and a link, recorded: nothing is
    // started.
    private sealed class RecordedOpens : IPageInteractions
    {
        public List<string> Files { get; } = [];

        public List<Uri> Links { get; } = [];

        public List<string> ProgramQuestions { get; } = [];

        public bool FileOpens { get; set; } = true;

        public bool LinkOpens { get; set; } = true;

        public bool ProgramAnswer { get; set; }

        public Task<SaveChoice> AskToSaveAsync(string title, string hint) => Task.FromResult(SaveChoice.Cancel);

        public Task<bool> OpenLinkAsync(Uri address)
        {
            Links.Add(address);
            return Task.FromResult(LinkOpens);
        }

        public Task<bool> OpenVersionFileAsync(string path)
        {
            Files.Add(path);
            return Task.FromResult(FileOpens);
        }

        public Task<bool> ConfirmOpenProgramAsync(string path)
        {
            ProgramQuestions.Add(path);
            return Task.FromResult(ProgramAnswer);
        }
    }

    // The window's question and pickers as the test answers them: each
    // question from a queue (its Cancel when empty), the pickers with the
    // file and the files set, and what each was asked.
    private sealed class ScriptedDialogs : IWindowDialogs
    {
        public Queue<int> Answers { get; } = new();

        public List<WindowQuestion> Asked { get; } = [];

        public string? BrowseFile { get; set; }

        public int BrowseCalls { get; private set; }

        public IReadOnlyList<string> Files { get; set; } = [];

        public List<string> Titles { get; } = [];

        public Action? WhileAsking { get; set; }

        public Action? WhilePicking { get; set; }

        public Task<int> AskAsync(WindowQuestion question)
        {
            Asked.Add(question);
            WhileAsking?.Invoke();
            return Task.FromResult(Answers.Count > 0 ? Answers.Dequeue() : question.CancelChoice);
        }

        public Task<string?> ChooseCorrespondenceFileAsync()
        {
            BrowseCalls++;
            return Task.FromResult(BrowseFile);
        }

        public Task<IReadOnlyList<string>> ChooseCorrespondenceFilesAsync(string title)
        {
            Titles.Add(title);
            WhilePicking?.Invoke();
            return Task.FromResult(Files);
        }
    }

    // A notice log whose window has the given dialogs.
    private sealed class DialogLog(IWindowDialogs dialogs) : IInteractions
    {
        private readonly NoticeLog _log = new();

        public IWindowDialogs Dialogs => dialogs;

        public void Notice(string text) => _log.Notice(text);

        public void Show(StandingNotice notice) => _log.Show(notice);

        public void Withdraw(string key) => _log.Withdraw(key);
    }
}
