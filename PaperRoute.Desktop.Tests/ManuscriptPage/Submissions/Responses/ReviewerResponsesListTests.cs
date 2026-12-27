using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Responses;

// Build 12 (#427, REVIEWS) with no window: the selected submission's
// Reviewer Responses as the shell makes them, over a library in memory that
// saves through the store in memory. The rows, the count and how many are
// addressed, the details in today's words; Add Comment... and Edit... in
// place with today's defaults and checks (a decision and a round are
// required, the round is never inferred); Remove's question; Show status,
// and Move Up and Move Down only under All statuses; Export Markdown...'s
// text, the core's, and its save through the window's picker; Cancel,
// Discard and the page's Save; the editors locking each other; and the
// read-only and busy rules. Only the export's own file touches a disk, in a
// folder of the test's own.
[TestClass]
public sealed class ReviewerResponsesListTests : StorageCheckedTests
{
    private const string Journal = "Journal of Careful Tests";

    private static readonly Guid SubmissionId = Guid.Parse("e5e00000-0000-4000-8000-000000000011");
    private static readonly Guid FirstDecisionId = Guid.Parse("e5e00000-0000-4000-8000-000000000021");
    private static readonly Guid SecondDecisionId = Guid.Parse("e5e00000-0000-4000-8000-000000000022");
    private static readonly Guid AddressedId = Guid.Parse("e5e00000-0000-4000-8000-000000000031");
    private static readonly Guid UnresolvedId = Guid.Parse("e5e00000-0000-4000-8000-000000000032");
    private static readonly Guid InProgressId = Guid.Parse("e5e00000-0000-4000-8000-000000000033");

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialResponses-" + Guid.NewGuid().ToString("N"));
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

    // The rows in the stored order, each as today's drawn row; the count
    // beside Show status, how many are addressed, the first row selected and
    // its details in today's words.
    [TestMethod]
    public async Task TheMatrixReadsAsToday()
    {
        ResponsesPage page = await ResponsesPage.Open(Paper());
        ReviewerResponsesList responses = page.Responses;

        CollectionAssert.AreEqual(new[] { AddressedId, UnresolvedId, InProgressId }, responses.Rows.Select(row => row.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "Addressed", "Unresolved", "In progress" }, responses.Rows.Select(row => row.StatusText).ToArray());
        Assert.AreEqual("Reviewer 1  ·  Round 1", responses.Rows[0].Who);
        Assert.AreEqual("Report the effect sizes.", responses.Rows[0].Comment);
        Assert.AreEqual("Add the protocol to the appendix.", responses.Rows[2].Comment, "A comment with no text does not show its action.");
        Assert.AreEqual("Unresolved · Reviewer 2 · Round 1 — Clarify the sample.", responses.Rows[1].AutomationName);
        Assert.IsTrue(responses.Rows[0].IsAddressed);
        Assert.IsTrue(responses.Rows[1].IsUnresolved);
        Assert.IsTrue(responses.Rows[2].IsInProgress);
        Assert.AreEqual("3 shown / 3 comments", responses.CountText);
        Assert.AreEqual("1 of 3 comments addressed", responses.AddressedText);
        Assert.AreEqual(string.Empty, responses.Hint);
        Assert.AreEqual(AddressedId, responses.SelectedRow?.Id, "The first row is not selected, as today.");

        string expected = string.Join(Environment.NewLine,
            "Reviewer 1 — Revision round 1",
            "Status: Addressed",
            "Decision 1: Apr 9, 2026 — Major revision",
            string.Empty,
            "COMMENT",
            "Report the effect sizes.",
            string.Empty,
            "ACTION",
            "Not recorded",
            string.Empty,
            "DRAFT RESPONSE",
            "We now report Cohen's d for each test.",
            string.Empty,
            "MANUSCRIPT LOCATION",
            "Results, p. 12",
            string.Empty,
            "WORKING NOTES",
            "Not recorded") + Environment.NewLine;
        Assert.AreEqual(expected.Replace("Apr 9, 2026", new DateTime(2026, 4, 9).ToString("MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture), StringComparison.Ordinal), responses.DetailsText);
        Assert.IsTrue(responses.EditCommand.CanExecute(null));
        Assert.IsTrue(responses.RemoveCommand.CanExecute(null));
        Assert.IsFalse(responses.MoveUpCommand.CanExecute(null), "Move Up is on for the first row.");
        Assert.IsTrue(responses.MoveDownCommand.CanExecute(null));
    }

    // Today's hints: no decision yet (and Add Comment... off), no comment yet.
    [TestMethod]
    public async Task TheListSaysWhyItIsEmpty()
    {
        Manuscript bare = Papers.Paper("A Study of Responses", PaperStage.Submitted, journal: Journal);
        bare.Submissions.Add(new JournalSubmission { Id = SubmissionId, JournalName = Journal, SubmittedDate = new DateTime(2026, 3, 2) });
        ResponsesPage page = await ResponsesPage.Open(bare);

        Assert.AreEqual(ResponseTexts.NoDecisionHint, page.Responses.Hint);
        Assert.IsFalse(page.Responses.AddCommand.CanExecute(null), "Add Comment... is on with no decision to link to.");
        Assert.AreEqual("0 shown / 0 comments", page.Responses.CountText);
        Assert.AreEqual(string.Empty, page.Responses.AddressedText);

        Manuscript decided = Papers.Paper("A Study of Responses", PaperStage.Revision, journal: Journal);
        JournalSubmission submission = Submission();
        submission.ReviewerResponses.Clear();
        decided.Submissions.Add(submission);
        ResponsesPage second = await ResponsesPage.Open(decided);
        Assert.AreEqual(ResponseTexts.NoCommentsHint, second.Responses.Hint);
        Assert.IsTrue(second.Responses.AddCommand.CanExecute(null));
    }

    // Add Comment...: today's defaults (Unresolved, round 1, no decision
    // chosen with two to choose from); Save Comment puts it in the working
    // copy, selected, and the page's Save writes it.
    [TestMethod]
    public async Task AddCommentJoinsTheWorkingCopyAndSaveWritesIt()
    {
        ResponsesPage page = await ResponsesPage.Open(Paper());
        ReviewerResponsesList responses = page.Responses;

        responses.AddCommand.Execute(null);
        ResponseEditor editor = responses.Editor ?? throw new AssertFailedException("Add Comment... did not open the editor.");
        Assert.AreEqual("Add Reviewer Comment", editor.Heading);
        Assert.IsNull(editor.SelectedDecision, "A decision was chosen for the person with two to choose from.");
        CollectionAssert.AreEqual(
            new[] { "Decision 1 — " + Date(2026, 4, 9) + " — Major revision", "Decision 2 — " + Date(2026, 6, 1) + " — Minor revision" },
            editor.Decisions.Select(choice => choice.Label).ToArray());
        Assert.AreEqual(1m, editor.RevisionRound);
        Assert.AreEqual(ReviewerResponseStatus.Unresolved, editor.SelectedStatus.Status);
        CollectionAssert.AreEqual(new[] { "Unresolved", "In progress", "Addressed", "Not applicable" }, editor.Statuses.Select(choice => choice.Label).ToArray());
        Assert.IsFalse(editor.HasInput);
        Assert.IsFalse(responses.ShowsList, "The list stayed beside the editor.");
        Assert.IsFalse(page.Section.IsListEnabled, "The submissions list stayed on while the comment editor is open.");

        editor.SelectedDecision = editor.Decisions[1];
        editor.RevisionRound = 2m;
        editor.ReviewerLabel = "Reviewer 3";
        editor.CommentText = "Discuss the limits.";
        editor.ResponseText = "We added a paragraph on limits.";
        editor.ManuscriptLocation = "Discussion";
        editor.Notes = "Ask a co-author.";
        Assert.IsTrue(editor.HasInput);
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.IsNull(responses.Editor, "Save Comment did not close the editor.");
        Assert.AreEqual(0, page.Store.Writes, "Save Comment wrote before the page's Save.");
        ReviewerResponseItem added = page.Working.Submissions.Single().ReviewerResponses.Last();
        Assert.AreEqual(SecondDecisionId, added.DecisionId);
        Assert.AreEqual(2, added.RevisionRoundNumber, "The round typed was not kept.");
        Assert.AreEqual("Reviewer 3", added.ReviewerLabel);
        Assert.AreEqual(ReviewerResponseStatus.Unresolved, added.Status);
        Assert.AreEqual("We added a paragraph on limits.", added.ResponseText);
        Assert.AreEqual(added.Id, responses.SelectedRow?.Id, "The comment added is not selected.");
        Assert.AreEqual("4 shown / 4 comments", responses.CountText);
        Assert.IsTrue(page.Frame.HasUnsavedWork);

        Assert.IsTrue(await page.Frame.SaveAsync());
        ReviewerResponseItem saved = page.Saved.Submissions.Single().ReviewerResponses.Single(item => item.Id == added.Id);
        Assert.AreEqual("Discuss the limits.", saved.CommentText);
        Assert.AreEqual("Discussion", saved.ManuscriptLocation);
        Assert.AreEqual("Ask a co-author.", saved.Notes);
    }

    // Today's checks, each beside its field, in the core's words: the
    // decision, a positive round, the reviewer, then a comment or an action.
    [TestMethod]
    public async Task TheEditorAsksForADecisionARoundAReviewerAndAComment()
    {
        ResponsesPage page = await ResponsesPage.Open(Paper());
        page.Responses.AddCommand.Execute(null);
        ResponseEditor editor = page.Responses.Editor!;

        await editor.SaveCommand.ExecuteAsync(null);
        Assert.AreEqual("Each reviewer response must reference an existing editorial decision in its own submission.", editor.DecisionProblem);
        Assert.AreSame(editor, page.Responses.Editor);

        editor.SelectedDecision = editor.Decisions[0];
        Assert.AreEqual(string.Empty, editor.DecisionProblem, "Choosing a decision did not clear its check.");
        editor.RevisionRound = null;
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.AreEqual("A reviewer response must have a positive revision-round number.", editor.RoundProblem);

        editor.RevisionRound = 3m;
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.AreEqual(string.Empty, editor.RoundProblem);
        Assert.AreEqual("Enter a reviewer or editor label for each response item.", editor.ReviewerProblem);

        editor.ReviewerLabel = "Editor";
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.AreEqual("Enter a reviewer comment or an action for each response item.", editor.CommentProblem);
        Assert.HasCount(3, page.Working.Submissions.Single().ReviewerResponses, "A comment was kept before its checks passed.");

        editor.ActionText = "Shorten the abstract.";
        Assert.AreEqual(string.Empty, editor.CommentProblem, "Typing an action did not clear the check.");
        await editor.SaveCommand.ExecuteAsync(null);
        ReviewerResponseItem added = page.Working.Submissions.Single().ReviewerResponses.Last();
        Assert.AreEqual(3, added.RevisionRoundNumber, "The round was inferred, not taken as entered.");
        Assert.AreEqual(FirstDecisionId, added.DecisionId);
    }

    // Edit...: the comment as it stands; Save Comment changes it in place,
    // at its place in the list, and the addressed count follows.
    [TestMethod]
    public async Task EditChangesTheCommentInPlace()
    {
        ResponsesPage page = await ResponsesPage.Open(Paper());
        ReviewerResponsesList responses = page.Responses;
        responses.SelectedRow = responses.Rows.Single(row => row.Id == UnresolvedId);

        responses.EditCommand.Execute(null);
        ResponseEditor editor = responses.Editor!;
        Assert.AreEqual("Edit Reviewer Comment", editor.Heading);
        Assert.AreEqual(FirstDecisionId, editor.SelectedDecision?.Id);
        Assert.AreEqual("Reviewer 2", editor.ReviewerLabel);
        Assert.AreEqual("Clarify the sample.", editor.CommentText);
        Assert.IsFalse(editor.HasInput);

        editor.SelectedStatus = editor.Statuses.Single(choice => choice.Status == ReviewerResponseStatus.Addressed);
        editor.ResponseText = "We describe the sample in Methods.";
        await editor.SaveCommand.ExecuteAsync(null);

        CollectionAssert.AreEqual(new[] { AddressedId, UnresolvedId, InProgressId }, page.Working.Submissions.Single().ReviewerResponses.Select(item => item.Id).ToArray(), "The edit moved the comment.");
        ReviewerResponseItem changed = page.Working.Submissions.Single().ReviewerResponses[1];
        Assert.AreEqual(ReviewerResponseStatus.Addressed, changed.Status);
        Assert.AreEqual("We describe the sample in Methods.", changed.ResponseText);
        Assert.AreEqual(UnresolvedId, responses.SelectedRow?.Id);
        Assert.AreEqual("2 of 3 comments addressed", responses.AddressedText);
        StringAssert.Contains(responses.DetailsText, "We describe the sample in Methods.");
    }

    // Remove: today's question with No the default; Yes takes the comment
    // and its draft out of the working copy; the page's Save writes it.
    [TestMethod]
    public async Task RemoveAsksBeforeItRemoves()
    {
        ResponsesPage page = await ResponsesPage.Open(Paper());
        ReviewerResponsesList responses = page.Responses;
        responses.SelectedRow = responses.Rows.Single(row => row.Id == UnresolvedId);

        await responses.RemoveCommand.ExecuteAsync(null);
        Assert.AreEqual("Remove this reviewer comment and its response draft?", page.Questions.RemoveQuestions.Single());
        Assert.HasCount(3, page.Working.Submissions.Single().ReviewerResponses, "No removed the comment.");

        page.Questions.RemoveAnswers.Enqueue(true);
        await responses.RemoveCommand.ExecuteAsync(null);
        Assert.IsFalse(page.Working.Submissions.Single().ReviewerResponses.Any(item => item.Id == UnresolvedId), "Yes kept the comment.");
        Assert.AreEqual(AddressedId, responses.SelectedRow?.Id, "The first row is not selected after a removal.");
        Assert.AreEqual(0, page.Store.Writes);
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.HasCount(2, page.Saved.Submissions.Single().ReviewerResponses);
    }

    // Show status shows one status's comments and says how many; Move Up
    // and Move Down work only under All statuses, on the stored order.
    [TestMethod]
    public async Task ShowStatusFiltersAndReorderingWaitsForAllStatuses()
    {
        ResponsesPage page = await ResponsesPage.Open(Paper());
        ReviewerResponsesList responses = page.Responses;
        CollectionAssert.AreEqual(new[] { "All statuses", "Unresolved", "In progress", "Addressed", "Not applicable" }, responses.Filters.Select(choice => choice.Label).ToArray());
        Assert.IsTrue(responses.IsAllStatuses);

        responses.SelectedFilter = responses.Filters.Single(choice => choice.Status == ReviewerResponseStatus.Unresolved);
        CollectionAssert.AreEqual(new[] { UnresolvedId }, responses.Rows.Select(row => row.Id).ToArray());
        Assert.AreEqual("1 shown / 3 comments", responses.CountText);
        Assert.AreEqual("1 of 3 comments addressed", responses.AddressedText, "The addressed count followed the filter, not the matrix.");
        Assert.AreEqual(UnresolvedId, responses.SelectedRow?.Id);
        Assert.IsFalse(responses.MoveUpCommand.CanExecute(null), "Move Up is on under one status.");
        Assert.IsFalse(responses.MoveDownCommand.CanExecute(null), "Move Down is on under one status.");
        Assert.IsTrue(responses.EditCommand.CanExecute(null));

        responses.SelectedFilter = responses.Filters.Single(choice => choice.Status == ReviewerResponseStatus.NotApplicable);
        Assert.IsEmpty(responses.Rows);
        Assert.AreEqual(ResponseTexts.NoneWithStatusHint, responses.Hint);
        Assert.IsNull(responses.SelectedRow);

        responses.SelectedFilter = responses.Filters[0];
        responses.SelectedRow = responses.Rows.Single(row => row.Id == UnresolvedId);
        Assert.IsTrue(responses.MoveUpCommand.CanExecute(null));
        responses.MoveUpCommand.Execute(null);
        CollectionAssert.AreEqual(new[] { UnresolvedId, AddressedId, InProgressId }, page.Working.Submissions.Single().ReviewerResponses.Select(item => item.Id).ToArray());
        CollectionAssert.AreEqual(new[] { UnresolvedId, AddressedId, InProgressId }, responses.Rows.Select(row => row.Id).ToArray());
        Assert.AreEqual(UnresolvedId, responses.SelectedRow?.Id, "The comment moved is not selected.");
        Assert.IsFalse(responses.MoveUpCommand.CanExecute(null), "Move Up is on at the top.");

        responses.SelectedRow = responses.Rows.Single(row => row.Id == InProgressId);
        Assert.IsFalse(responses.MoveDownCommand.CanExecute(null), "Move Down is on at the bottom.");
        Assert.IsTrue(await page.Frame.SaveAsync());
        CollectionAssert.AreEqual(new[] { UnresolvedId, AddressedId, InProgressId }, page.Saved.Submissions.Single().ReviewerResponses.Select(item => item.Id).ToArray());
    }

    // Export Markdown...: the core's text of the whole matrix as the working
    // copy holds it, whatever the filter; edited in the panel and saved
    // through the window's picker as UTF-8 with no byte order mark; Close
    // brings the list back. A file that cannot be written is said.
    [TestMethod]
    public async Task ExportIsTheCoresMarkdownAndSavesThroughThePicker()
    {
        var dialogs = new PickerDialogs { Path = Path.Combine(_root, "Responses.md") };
        ResponsesPage page = await ResponsesPage.Open(Paper(), dialogs);
        ReviewerResponsesList responses = page.Responses;
        responses.SelectedFilter = responses.Filters.Single(choice => choice.Status == ReviewerResponseStatus.Addressed);

        responses.OpenExportCommand.Execute(null);
        ResponseExport export = responses.Export ?? throw new AssertFailedException("Export Markdown... did not open the panel.");
        JournalSubmission submission = page.Working.Submissions.Single();
        Assert.AreEqual(ReviewerResponseExportService.ExportMarkdown(page.Working, submission), export.Markdown);
        StringAssert.Contains(export.Markdown, "Clarify the sample.", "The export followed the filter.");
        Assert.AreEqual("Export Reviewer Responses", export.Heading);
        Assert.IsFalse(responses.ShowsList, "The list stayed beside the export panel.");
        Assert.IsFalse(responses.AddCommand.CanExecute(null), "Add Comment... is on while the export panel is open.");

        export.Markdown += "Edited in the panel.";
        await export.SaveMarkdownCommand.ExecuteAsync(null);
        Assert.AreEqual("Reviewer responses.md", dialogs.Suggested.Single());
        byte[] written = File.ReadAllBytes(dialogs.Path);
        Assert.IsFalse(written.Length >= 3 && written[0] == 0xEF && written[1] == 0xBB && written[2] == 0xBF, "The file has a byte order mark.");
        Assert.AreEqual(export.Markdown, System.Text.Encoding.UTF8.GetString(written));
        Assert.AreEqual("Export Reviewer Responses — Saved", export.Heading);
        Assert.AreEqual(string.Empty, export.Message);
        Assert.AreEqual(0, page.Store.Writes, "Export wrote the library.");
        Assert.IsFalse(page.Frame.HasUnsavedWork, "Export left the page with changes.");

        dialogs.Path = _root;
        await export.SaveMarkdownCommand.ExecuteAsync(null);
        StringAssert.StartsWith(export.Message, "The Markdown file could not be saved.");

        dialogs.Path = null;
        export.Message = string.Empty;
        await export.SaveMarkdownCommand.ExecuteAsync(null);
        Assert.AreEqual(string.Empty, export.Message, "A picker closed with no file said something.");

        export.CloseCommand.Execute(null);
        Assert.IsNull(responses.Export);
        Assert.IsTrue(responses.ShowsList);
    }

    // Cancel drops what was typed; the page's Save with typed values stops
    // and says so under Save Comment; Discard drops a comment kept.
    [TestMethod]
    public async Task CancelAndDiscardDropTheComment()
    {
        ResponsesPage page = await ResponsesPage.Open(Paper());
        ReviewerResponsesList responses = page.Responses;

        responses.AddCommand.Execute(null);
        responses.Editor!.ReviewerLabel = "Typed.";
        Assert.IsTrue(page.Frame.HasUnsavedWork, "Typed values are not pending.");
        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreEqual(ReviewerResponsesList.EditorField, page.Frame.Problems.Single().Field);
        Assert.AreEqual("Choose Save Comment to keep this comment, or Cancel.", responses.Editor.UnfinishedProblem);

        responses.Editor.CancelCommand.Execute(null);
        Assert.IsNull(responses.Editor);
        Assert.HasCount(3, page.Working.Submissions.Single().ReviewerResponses);
        Assert.IsFalse(page.Frame.HasUnsavedWork);

        responses.SelectedRow = responses.Rows[0];
        responses.EditCommand.Execute(null);
        responses.Editor!.Notes = "Kept, then discarded.";
        await responses.Editor.SaveCommand.ExecuteAsync(null);
        Assert.AreEqual("Kept, then discarded.", page.Working.Submissions.Single().ReviewerResponses[0].Notes);

        page.Frame.Discard();
        Assert.AreEqual(string.Empty, page.Working.Submissions.Single().ReviewerResponses[0].Notes ?? string.Empty, "Discard kept the change.");
        Assert.AreEqual(0, page.Store.Writes);
    }

    // The comment editor and the section's other editors lock each other:
    // while one is open, the others' buttons are off.
    [TestMethod]
    public async Task TheCommentEditorAndTheOtherEditorsLockEachOther()
    {
        ResponsesPage page = await ResponsesPage.Open(Paper());
        ReviewerResponsesList responses = page.Responses;

        responses.AddCommand.Execute(null);
        Assert.IsFalse(page.Section.Decisions.AddCommand.CanExecute(null), "Add Decision is on while the comment editor is open.");
        Assert.IsFalse(page.Section.RecordCommand.CanExecute(null), "Record Submission... is on while the comment editor is open.");
        Assert.IsFalse(page.Section.IsListEnabled, "The submissions list and the tabs stayed on while the comment editor is open.");
        Assert.IsFalse(page.Overview.RevisionDeadline.OpenCommand.CanExecute(null), "The Overview's Set / Edit... is on while the comment editor is open.");
        responses.Editor!.CancelCommand.Execute(null);

        page.Section.Decisions.AddCommand.Execute(null);
        Assert.IsNotNull(page.Section.Decisions.Editor);
        Assert.IsFalse(responses.AddCommand.CanExecute(null), "Add Comment... is on while the decision editor is open.");
        Assert.IsFalse(responses.EditCommand.CanExecute(null), "Edit... is on while the decision editor is open.");
        page.Section.Decisions.Editor!.CancelCommand.Execute(null);

        page.Section.EditCommand.Execute(null);
        Assert.IsTrue(page.Section.IsEditing);
        Assert.IsFalse(responses.AddCommand.CanExecute(null), "Add Comment... is on while the submission editor is open.");
        Assert.IsTrue(responses.OpenExportCommand.CanExecute(null), "Export Markdown... is off though it writes no record.");
    }

    // A read-only library, or library work running: nothing that writes is
    // on, and each says why. Export Markdown... writes no library, so it is
    // on in a read-only library and off only while library work runs.
    [TestMethod]
    public async Task AReadOnlyOrBusyLibraryOffersNoWrite()
    {
        ResponsesPage readOnly = await ResponsesPage.Open(Paper(), canSave: false);
        ReviewerResponsesList responses = readOnly.Responses;
        responses.SelectedRow = responses.Rows[1];
        Assert.IsFalse(responses.AddCommand.CanExecute(null));
        Assert.IsFalse(responses.EditCommand.CanExecute(null));
        Assert.IsFalse(responses.RemoveCommand.CanExecute(null));
        Assert.IsFalse(responses.MoveUpCommand.CanExecute(null));
        Assert.IsFalse(responses.MoveDownCommand.CanExecute(null));
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, responses.WhyNoWrite);
        Assert.IsTrue(responses.OpenExportCommand.CanExecute(null), "Export Markdown... is off in a read-only library.");
        Assert.AreEqual(string.Empty, responses.WhyNoExport);

        ResponsesPage busy = await ResponsesPage.Open(Paper());
        busy.Responses.AddCommand.Execute(null);
        ResponseEditor editor = busy.Responses.Editor!;
        editor.SelectedDecision = editor.Decisions[0];
        editor.ReviewerLabel = "Reviewer 4";
        editor.CommentText = "Typed while busy.";
        busy.Session.SetWorking(true);
        Assert.IsFalse(editor.SaveCommand.CanExecute(null), "Save Comment stayed on while library work runs.");
        Assert.AreEqual(LibrarySaveReport.SavingText, busy.Responses.WhyNoWrite);
        Assert.AreEqual(LibrarySaveReport.SavingText, busy.Responses.WhyNoExport);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.HasCount(3, busy.Working.Submissions.Single().ReviewerResponses, "A comment was kept while library work runs.");

        busy.Session.SetWorking(false);
        Assert.IsTrue(editor.SaveCommand.CanExecute(null));
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.HasCount(4, busy.Working.Submissions.Single().ReviewerResponses);
    }

    // The frame's way in from the Deadlines page: the submission selected
    // and its Reviewer Responses tab shown, as today's showResponses.
    [TestMethod]
    public async Task ShowReviewerResponsesLandsOnTheTab()
    {
        Manuscript paper = Paper();
        JournalSubmission older = new() { JournalName = "Annals of Fine Studies", SubmittedDate = new DateTime(2025, 11, 2) };
        paper.Submissions.Add(older);
        ResponsesPage page = await ResponsesPage.Open(paper);
        Assert.AreEqual(SubmissionsSection.DecisionsTab, page.Section.DetailTab);
        page.Section.SelectedRow = page.Section.Rows.Single(row => row.Id == older.Id);
        Assert.IsEmpty(page.Responses.Rows);

        Assert.IsTrue(page.Frame.ShowReviewerResponses(SubmissionId));
        Assert.AreEqual(SubmissionId, page.Section.SelectedRow?.Id);
        Assert.AreEqual(SubmissionsSection.ResponsesTab, page.Section.DetailTab);
        Assert.IsTrue(page.Section.ShowsResponses);
        Assert.HasCount(3, page.Responses.Rows);
    }

    // While Export Markdown's panel is open the submission shown stays: the
    // submissions list, the tabs and the section's buttons wait, as today's
    // window stood over them, so text edited in the panel is not dropped by
    // a click on another submission or an Open from the Deadlines page.
    // Close brings them back.
    [TestMethod]
    public async Task TheExportPanelHoldsTheSubmissionShown()
    {
        Manuscript paper = Paper();
        JournalSubmission older = new() { JournalName = "Annals of Fine Studies", SubmittedDate = new DateTime(2025, 11, 2) };
        paper.Submissions.Add(older);
        ResponsesPage page = await ResponsesPage.Open(paper);
        page.Section.DetailTab = SubmissionsSection.ResponsesTab;
        Assert.IsTrue(page.Section.RecordCommand.CanExecute(null));

        page.Responses.OpenExportCommand.Execute(null);
        ResponseExport export = page.Responses.Export ?? throw new AssertFailedException("Export Markdown... did not open the panel.");
        export.Markdown += "Edited and not saved yet.";

        Assert.IsFalse(page.Section.IsListEnabled, "The submissions list and the tabs stayed on while the export panel is open.");
        Assert.IsFalse(page.Section.ShowSubmission(older.Id), "Another submission was shown under the open export panel.");
        Assert.IsFalse(page.Frame.ShowReviewerResponses(older.Id), "An Open from the Deadlines page changed the submission under the open export panel.");
        Assert.IsFalse(page.Section.RecordCommand.CanExecute(null), "Record Submission... is on while the export panel is open.");
        Assert.IsFalse(page.Section.DeleteCommand.CanExecute(null), "Delete is on while the export panel is open.");
        Assert.AreEqual(SubmissionId, page.Section.SelectedRow?.Id);
        Assert.AreSame(export, page.Responses.Export, "The export panel closed.");
        StringAssert.EndsWith(export.Markdown, "Edited and not saved yet.");

        export.CloseCommand.Execute(null);
        Assert.IsTrue(page.Section.IsListEnabled, "Close did not bring the list and the tabs back.");
        Assert.IsTrue(page.Section.RecordCommand.CanExecute(null));
        Assert.IsTrue(page.Section.ShowSubmission(older.Id));
    }

    // Another submission opens on its Editorial History, under All statuses,
    // as today's pane was made anew for each submission; the same submission
    // keeps its tab through a change to a comment and the page's Save.
    [TestMethod]
    public async Task AnotherSubmissionOpensOnItsEditorialHistory()
    {
        Manuscript paper = Paper();
        JournalSubmission older = new() { JournalName = "Annals of Fine Studies", SubmittedDate = new DateTime(2025, 11, 2) };
        paper.Submissions.Add(older);
        ResponsesPage page = await ResponsesPage.Open(paper);
        ReviewerResponsesList responses = page.Responses;
        page.Section.DetailTab = SubmissionsSection.ResponsesTab;
        responses.SelectedFilter = responses.Filters.Single(choice => choice.Status == ReviewerResponseStatus.Unresolved);

        page.Section.SelectedRow = page.Section.Rows.Single(row => row.Id == older.Id);
        Assert.AreEqual(SubmissionsSection.DecisionsTab, page.Section.DetailTab, "Another submission did not open on its Editorial History.");
        Assert.IsTrue(responses.IsAllStatuses, "Another submission kept the status chosen for the last one.");

        page.Section.SelectedRow = page.Section.Rows.Single(row => row.Id == SubmissionId);
        page.Section.DetailTab = SubmissionsSection.ResponsesTab;
        responses.SelectedRow = responses.Rows.Single(row => row.Id == AddressedId);
        responses.MoveDownCommand.Execute(null);
        Assert.AreEqual(SubmissionsSection.ResponsesTab, page.Section.DetailTab, "A change to a comment left the Reviewer Responses tab.");
        Assert.AreEqual(AddressedId, responses.SelectedRow?.Id, "The comment moved down is not selected.");
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(SubmissionsSection.ResponsesTab, page.Section.DetailTab, "The page's Save left the Reviewer Responses tab.");
        Assert.AreEqual(AddressedId, responses.SelectedRow?.Id, "The page's Save changed the comment selected.");
    }

    // A Save that stops for a decision (a held stage) with the export panel
    // open: the panel closes, the latest submission's Editorial History
    // opens the decision, and after it the list and the tabs are on again,
    // not held off by a panel hidden under another tab.
    [TestMethod]
    public async Task ASaveThatNeedsADecisionClosesTheExportPanel()
    {
        ResponsesPage page = await ResponsesPage.Open(Paper());
        page.Section.DetailTab = SubmissionsSection.ResponsesTab;
        page.Responses.OpenExportCommand.Execute(null);
        Assert.IsNotNull(page.Responses.Export);
        page.Overview.SelectedStage = page.Overview.Stages.Single(choice => choice.Stage == PaperStage.Accepted);

        Assert.IsFalse(await page.Frame.SaveAsync());

        Assert.AreEqual(0, page.Store.Writes);
        Assert.IsNull(page.Responses.Export, "The export panel stayed open under the decision.");
        Assert.AreEqual(SubmissionsSection.DecisionsTab, page.Section.DetailTab);
        Assert.IsNotNull(page.Section.Decisions.Editor, "No decision opened.");
        page.Section.Decisions.Editor.CancelCommand.Execute(null);
        Assert.IsTrue(page.Section.IsListEnabled, "The list and the tabs stayed off after the decision editor closed.");
    }

    private static string Date(int year, int month, int day) =>
        new DateTime(year, month, day).ToString("MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture);

    // A manuscript in Revision with one submission: two decisions, and three
    // comments in this order: Reviewer 1 addressed, Reviewer 2 unresolved,
    // the editor's in progress (round 2, an action only).
    private static Manuscript Paper()
    {
        Manuscript paper = Papers.Paper("A Study of Responses", PaperStage.Revision, journal: Journal);
        paper.Submissions.Add(Submission());
        return paper;
    }

    private static JournalSubmission Submission()
    {
        var submission = new JournalSubmission { Id = SubmissionId, JournalName = Journal, SubmittedDate = new DateTime(2026, 3, 2) };
        submission.Decisions.Add(new EditorialDecisionEvent { Id = FirstDecisionId, Decision = EditorialDecision.MajorRevision, DecisionDate = new DateTime(2026, 4, 9) });
        submission.Decisions.Add(new EditorialDecisionEvent { Id = SecondDecisionId, Decision = EditorialDecision.MinorRevision, DecisionDate = new DateTime(2026, 6, 1) });
        submission.ReviewerResponses.Add(new ReviewerResponseItem
        {
            Id = AddressedId,
            DecisionId = FirstDecisionId,
            RevisionRoundNumber = 1,
            ReviewerLabel = "Reviewer 1",
            CommentText = "Report the effect sizes.",
            ResponseText = "We now report Cohen's d for each test.",
            ManuscriptLocation = "Results, p. 12",
            Status = ReviewerResponseStatus.Addressed,
        });
        submission.ReviewerResponses.Add(new ReviewerResponseItem
        {
            Id = UnresolvedId,
            DecisionId = FirstDecisionId,
            RevisionRoundNumber = 1,
            ReviewerLabel = "Reviewer 2",
            CommentText = "Clarify the sample.",
            Status = ReviewerResponseStatus.Unresolved,
        });
        submission.ReviewerResponses.Add(new ReviewerResponseItem
        {
            Id = InProgressId,
            DecisionId = SecondDecisionId,
            RevisionRoundNumber = 2,
            ReviewerLabel = "Editor",
            ActionText = "Add the protocol to the appendix.",
            Status = ReviewerResponseStatus.InProgress,
        });
        return submission;
    }

    // The shell's manuscript page at the paper's Submissions section, over a
    // library in memory, its window's dialogs those given; the page's
    // questions are this test's own.
    private sealed class ResponsesPage
    {
        private ResponsesPage(AuthorsTestSession session, ManuscriptEditorViewModel frame)
        {
            Session = session;
            Frame = frame;
            Section = frame.Sections.OfType<SubmissionsSection>().Single();
            frame.PageInteractions = Questions;
        }

        public AuthorsTestSession Session { get; }

        public FakeManuscriptStore Store => Session.Store;

        public ManuscriptEditorViewModel Frame { get; }

        public SubmissionsSection Section { get; }

        public ReviewerResponsesList Responses => Section.Responses;

        public PaperRoute.ViewModels.ManuscriptPage.Overview.OverviewSection Overview =>
            Frame.Sections.OfType<PaperRoute.ViewModels.ManuscriptPage.Overview.OverviewSection>().Single();

        public ResponseQuestions Questions { get; } = new();

        public Manuscript Saved => Store.Manuscripts.Single();

        public Manuscript Working => Frame.Copy.Working;

        public static async Task<ResponsesPage> Open(Manuscript paper, IWindowDialogs? dialogs = null, bool canSave = true)
        {
            var session = new AuthorsTestSession([paper], new AuthorLibraryData());
            session.Store.CanSave = canSave;
            var navigator = new Navigator(PageCatalog.Standard, session, new DialogLog(dialogs ?? NoWindowDialogs.Instance), new QueuedUiDispatcher(), new ManualDebouncer());
            Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id, SubmissionsSection.SectionKey)), "The navigator did not show the manuscript page.");
            var frame = navigator.CurrentPage as ManuscriptEditorViewModel
                ?? throw new AssertFailedException($"The page shown is {navigator.CurrentPage?.GetType().Name}.");
            return new ResponsesPage(session, frame);
        }
    }

    // Remove's question as the test answers it: from a queue, No when empty.
    private sealed class ResponseQuestions : IPageInteractions
    {
        public Queue<bool> RemoveAnswers { get; } = new();

        public List<string> RemoveQuestions { get; } = [];

        public Task<SaveChoice> AskToSaveAsync(string title, string hint) => Task.FromResult(SaveChoice.Cancel);

        public Task<bool> ConfirmRemoveReviewerCommentAsync(string question)
        {
            RemoveQuestions.Add(question);
            return Task.FromResult(RemoveAnswers.Count > 0 && RemoveAnswers.Dequeue());
        }
    }

    // The window's save picker as the test answers it: the path set, and
    // each name it was given.
    private sealed class PickerDialogs : IWindowDialogs
    {
        public string? Path { get; set; }

        public List<string> Suggested { get; } = [];

        public Task<string?> ChooseReviewerResponsesFileAsync(string suggestedName)
        {
            Suggested.Add(suggestedName);
            return Task.FromResult(Path);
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
