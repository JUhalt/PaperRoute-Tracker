using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Decisions;

// Build 12 (#427, DECISIONS) with no window: the selected submission's
// Editorial History as the shell makes it, over a library in memory that
// saves through the store in memory. The list and details in today's words,
// Add and Edit Decision in place with today's defaults and check, Delete's
// refusal and question, the Save that stops on a held stage that needs a
// decision and its Record and Save (target map row 86), Cancel and Discard,
// the read-only and busy rules, and #368 case 1. Nothing touches a disk.
[TestClass]
public sealed class DecisionsListTests : StorageCheckedTests
{
    private const string Lancet = "Journal of Careful Tests";
    private const string Nature = "Annals of Fine Studies";

    private static readonly Guid SubmissionId = Guid.Parse("d5d00000-0000-4000-8000-000000000011");
    private static readonly Guid FirstDecisionId = Guid.Parse("d5d00000-0000-4000-8000-000000000021");
    private static readonly Guid SecondDecisionId = Guid.Parse("d5d00000-0000-4000-8000-000000000022");

    private static DateTime Today => CoreClock.Now.Date;

    // The help line, the rows and the details box read as today's tab
    // (SubmissionDetailsForm.vb:1148-1265); Edit and Delete only with a row.
    [TestMethod]
    public async Task TheListAndDetailsReadAsToday()
    {
        Manuscript paper = Paper(PaperStage.Revision);
        JournalSubmission submission = Submission();
        submission.Decisions.Add(new EditorialDecisionEvent { Id = FirstDecisionId, Decision = EditorialDecision.MajorRevision, DecisionDate = new DateTime(2026, 4, 9), RevisionDeadline = new DateTime(2026, 6, 1), Notes = "Two reviewers." });
        submission.Decisions.Add(new EditorialDecisionEvent { Id = SecondDecisionId, Decision = EditorialDecision.Withdrawn, DecisionDate = new DateTime(2026, 5, 2) });
        paper.Submissions.Add(submission);
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        DecisionsList decisions = page.Section.Decisions;

        CollectionAssert.AreEqual(new[] { "Apr 9, 2026 - Major Revision", "May 2, 2026 - Withdrawn" }, decisions.Rows.Select(row => row.Text).ToArray());
        Assert.AreEqual("Select a decision to view, edit, or delete it.", decisions.HelpText);
        Assert.IsNull(decisions.SelectedRow);
        Assert.AreEqual("Select a decision to view its details.", decisions.DetailsText);
        Assert.IsFalse(decisions.EditCommand.CanExecute(null));
        Assert.IsFalse(decisions.DeleteCommand.CanExecute(null));
        Assert.IsTrue(decisions.AddCommand.CanExecute(null));

        decisions.SelectedRow = decisions.Rows[0];

        string expected = "Decision: Major Revision" + Environment.NewLine + "Date: April 9, 2026" + Environment.NewLine +
            "Revision deadline: June 1, 2026" + Environment.NewLine +
            "Workflow effect: If this is the latest workflow event, the manuscript is in Revision." + Environment.NewLine + Environment.NewLine +
            "Notes:" + Environment.NewLine + "Two reviewers.";
        Assert.AreEqual(expected, decisions.DetailsText);
        Assert.IsTrue(decisions.EditCommand.CanExecute(null));
        Assert.IsTrue(decisions.DeleteCommand.CanExecute(null));

        decisions.SelectedRow = decisions.Rows[1];
        StringAssert.EndsWith(decisions.DetailsText, "Notes:" + Environment.NewLine + "No decision notes were recorded.");
        StringAssert.Contains(decisions.DetailsText, "Workflow effect: Withdrawn closes this submission and returns the manuscript to Draft for rerouting unless a later workflow event exists.");
    }

    // A submission with no decision: today's two lines.
    [TestMethod]
    public async Task NoDecisionsReadAsToday()
    {
        Manuscript paper = Paper(PaperStage.Submitted);
        paper.Submissions.Add(Submission());
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);

        Assert.IsFalse(page.Section.Decisions.HasDecisions);
        Assert.AreEqual("No editorial decisions recorded yet.", page.Section.Decisions.HelpText);
        Assert.AreEqual("No editorial decisions recorded.", page.Section.Decisions.DetailsText);
    }

    // Each decision's stage effect and name in today's words
    // (SubmissionDetailsForm.vb:2508-2578), the options in today's order.
    [TestMethod]
    public void EachDecisionSaysItsStageEffect()
    {
        CollectionAssert.AreEqual(
            new[] { "Rejected", "Desk Rejected", "Rejected After Review", "Major Revision", "Minor Revision", "Revise and Resubmit", "Accepted", "Withdrawn" },
            DecisionTexts.Choices.Select(choice => choice.Label).ToArray());
        const string Revision = "If this is the latest workflow event, the manuscript is in Revision.";
        const string Rejection = "This closes the submission and returns the manuscript to Draft for rerouting unless a later workflow event exists.";
        Assert.AreEqual(Rejection, DecisionTexts.WorkflowEffect(EditorialDecision.Rejected));
        Assert.AreEqual(Rejection, DecisionTexts.WorkflowEffect(EditorialDecision.DeskRejected));
        Assert.AreEqual(Rejection, DecisionTexts.WorkflowEffect(EditorialDecision.RejectedAfterReview));
        Assert.AreEqual(Revision, DecisionTexts.WorkflowEffect(EditorialDecision.MajorRevision));
        Assert.AreEqual(Revision, DecisionTexts.WorkflowEffect(EditorialDecision.MinorRevision));
        Assert.AreEqual(Revision, DecisionTexts.WorkflowEffect(EditorialDecision.ReviseAndResubmit));
        Assert.AreEqual("If this is the latest workflow event, the manuscript is Accepted.", DecisionTexts.WorkflowEffect(EditorialDecision.Accepted));
        Assert.AreEqual("Withdrawn closes this submission and returns the manuscript to Draft for rerouting unless a later workflow event exists.", DecisionTexts.WorkflowEffect(EditorialDecision.Withdrawn));
        Assert.AreEqual("No lifecycle change is associated with this decision.", DecisionTexts.WorkflowEffect(EditorialDecision.None));
        Assert.AreEqual("None", DecisionTexts.Format(EditorialDecision.None));
    }

    // + Add Decision: today's defaults (the first decision, today, a deadline
    // thirty days ahead and off); its button puts the decision in the working
    // copy and the stage follows it; the page's Save writes it.
    [TestMethod]
    public async Task AddDecisionJoinsTheWorkingCopyAndSaveWritesIt()
    {
        Manuscript paper = Paper(PaperStage.UnderReview);
        paper.Submissions.Add(Submission());
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        DecisionsList decisions = page.Section.Decisions;

        decisions.AddCommand.Execute(null);
        DecisionEditor editor = decisions.Editor ?? throw new AssertFailedException("Add Decision did not open the editor.");
        Assert.AreEqual(DecisionEditorKind.New, editor.Kind);
        Assert.AreEqual("Record Editorial Decision", editor.Heading);
        Assert.AreEqual("Add Decision", editor.SaveText);
        Assert.AreEqual(string.Empty, editor.StepLine);
        Assert.AreEqual(EditorialDecision.Rejected, editor.SelectedChoice?.Decision);
        Assert.AreEqual(Today, editor.DecisionDate);
        Assert.IsFalse(editor.IsDeadlineSet);
        Assert.AreEqual(Today.AddDays(30), editor.DeadlineDate);
        Assert.IsFalse(editor.HasInput);
        Assert.IsFalse(decisions.IsListEnabled, "The list stayed on while the editor is open.");
        Assert.IsFalse(page.Section.IsListEnabled, "The submissions list stayed on while the decision editor is open.");
        Assert.IsFalse(page.Section.RecordCommand.CanExecute(null), "Record Submission... stayed on while the decision editor is open.");

        editor.SelectedChoice = DecisionTexts.Choices.Single(choice => choice.Decision == EditorialDecision.MinorRevision);
        editor.IsDeadlineSet = true;
        editor.DeadlineDate = Today.AddDays(45);
        editor.Notes = "  Small changes.  ";
        Assert.IsTrue(editor.HasInput);
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.IsNull(decisions.Editor);
        Assert.AreEqual(0, page.Store.Writes, "Add Decision wrote before Save.");
        EditorialDecisionEvent added = page.Working.Submissions.Single().Decisions.Single();
        Assert.AreEqual(EditorialDecision.MinorRevision, added.Decision);
        Assert.AreEqual(Today.AddDays(45), added.RevisionDeadline);
        Assert.AreEqual("Small changes.", added.Notes);
        Assert.IsNotNull(added.RecordedAtUtc, "The new decision is not stamped as created.");
        Assert.AreEqual(PaperStage.Revision, page.Working.CurrentStage, "The stage did not follow the decision.");
        Assert.AreEqual(added.Id, decisions.SelectedRow?.Id, "The new decision is not selected.");

        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(EditorialDecision.MinorRevision, page.Saved.Submissions.Single().Decisions.Single().Decision);
        Assert.AreEqual(PaperStage.Revision, page.Saved.CurrentStage);
    }

    // Edit Decision: the decision as it stands (AddDecisionForm.vb:314-349);
    // Save Changes keeps its id and creation stamp.
    [TestMethod]
    public async Task EditDecisionChangesItInPlace()
    {
        Manuscript paper = Paper(PaperStage.Revision);
        JournalSubmission submission = Submission();
        DateTime recorded = new(2026, 4, 9, 12, 0, 0, DateTimeKind.Utc);
        submission.Decisions.Add(new EditorialDecisionEvent { Id = FirstDecisionId, Decision = EditorialDecision.MajorRevision, DecisionDate = new DateTime(2026, 4, 9), Notes = "First.", RecordedAtUtc = recorded });
        paper.Submissions.Add(submission);
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        DecisionsList decisions = page.Section.Decisions;
        decisions.SelectedRow = decisions.Rows.Single();

        decisions.EditCommand.Execute(null);
        DecisionEditor editor = decisions.Editor!;
        Assert.AreEqual("Edit Editorial Decision", editor.Heading);
        Assert.AreEqual("Save Changes", editor.SaveText);
        Assert.AreEqual(EditorialDecision.MajorRevision, editor.SelectedChoice?.Decision);
        Assert.AreEqual(new DateTime(2026, 4, 9), editor.DecisionDate);
        Assert.IsFalse(editor.IsDeadlineSet);
        Assert.AreEqual("First.", editor.Notes);

        editor.DecisionDate = null;
        Assert.AreEqual(new DateTime(2026, 4, 9), editor.DecisionDate, "A cleared date did not take back the one before.");
        editor.IsDeadlineSet = true;
        editor.DeadlineDate = new DateTime(2026, 7, 1);
        await editor.SaveCommand.ExecuteAsync(null);

        EditorialDecisionEvent changed = page.Working.Submissions.Single().Decisions.Single();
        Assert.AreEqual(FirstDecisionId, changed.Id);
        Assert.AreEqual((DateTime?)recorded, changed.RecordedAtUtc);
        Assert.IsNotNull(changed.LastModifiedAtUtc, "The change is not stamped as modified.");
        Assert.AreEqual(new DateTime(2026, 7, 1), changed.RevisionDeadline);
        Assert.AreEqual(FirstDecisionId, decisions.SelectedRow?.Id);
        StringAssert.Contains(decisions.DetailsText, "Revision deadline: July 1, 2026");
    }

    // Today's check: no decision chosen, no decision kept.
    [TestMethod]
    public async Task TheEditorAsksForADecision()
    {
        Manuscript paper = Paper(PaperStage.Submitted);
        paper.Submissions.Add(Submission());
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        page.Section.Decisions.AddCommand.Execute(null);
        DecisionEditor editor = page.Section.Decisions.Editor!;

        editor.SelectedChoice = null;
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.AreEqual("Choose the decision.", editor.CheckText);
        Assert.AreSame(editor, page.Section.Decisions.Editor);
        Assert.IsEmpty(page.Working.Submissions.Single().Decisions);

        editor.SelectedChoice = DecisionTexts.Choices[3];
        Assert.AreEqual(string.Empty, editor.CheckText, "Choosing a decision did not clear the check.");
    }

    // Cancel drops what was typed; a Save with typed values stops and says
    // so under the editor's button; Discard drops a decision added.
    [TestMethod]
    public async Task CancelAndDiscardDropTheDecision()
    {
        Manuscript paper = Paper(PaperStage.Submitted);
        paper.Submissions.Add(Submission());
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        DecisionsList decisions = page.Section.Decisions;

        decisions.AddCommand.Execute(null);
        decisions.Editor!.Notes = "Typed.";
        Assert.IsTrue(page.Frame.HasUnsavedWork, "Typed values are not pending.");
        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreEqual(DecisionsList.EditorField, page.Frame.Problems.Single().Field);
        Assert.AreEqual("Choose Add Decision to keep this decision, or Cancel.", decisions.Editor.UnfinishedProblem);

        decisions.Editor.CancelCommand.Execute(null);
        Assert.IsNull(decisions.Editor);
        Assert.IsEmpty(page.Working.Submissions.Single().Decisions);

        decisions.AddCommand.Execute(null);
        await decisions.Editor!.SaveCommand.ExecuteAsync(null);
        Assert.HasCount(1, page.Working.Submissions.Single().Decisions);

        page.Frame.Discard();
        Assert.IsEmpty(page.Working.Submissions.Single().Decisions, "Discard kept the decision.");
        Assert.IsEmpty(decisions.Rows);
        Assert.AreEqual(0, page.Store.Writes);
    }

    // Delete Decision: today's question, No the default; Yes takes it out of
    // the working copy and the stage follows what is left.
    [TestMethod]
    public async Task DeleteAsksBeforeItDeletes()
    {
        Manuscript paper = Paper(PaperStage.Revision);
        JournalSubmission submission = Submission();
        submission.Decisions.Add(new EditorialDecisionEvent { Id = FirstDecisionId, Decision = EditorialDecision.MajorRevision, DecisionDate = Today });
        paper.Submissions.Add(submission);
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        DecisionsList decisions = page.Section.Decisions;
        decisions.SelectedRow = decisions.Rows.Single();

        await decisions.DeleteCommand.ExecuteAsync(null);

        string question = "Delete this editorial decision?" + Environment.NewLine + Environment.NewLine +
            "Major Revision - " + Today.ToString("MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture) + Environment.NewLine + Environment.NewLine +
            "This may change the manuscript's rejection count.";
        Assert.AreEqual(question, page.Questions.DecisionQuestions.Single());
        Assert.HasCount(1, page.Working.Submissions.Single().Decisions, "No deleted the decision.");

        page.Questions.DecisionAnswers.Enqueue(true);
        await decisions.DeleteCommand.ExecuteAsync(null);

        Assert.IsEmpty(page.Working.Submissions.Single().Decisions);
        Assert.IsNull(decisions.SelectedRow);
        Assert.AreEqual(PaperStage.Submitted, page.Working.CurrentStage, "The stage did not follow the decision deleted.");
        Assert.AreEqual(0, page.Store.Writes);
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.IsEmpty(page.Saved.Submissions.Single().Decisions);
    }

    // A decision that reviewer responses use is not deleted: the core's
    // words, and no question.
    [TestMethod]
    public async Task ADecisionWithReviewerResponsesIsNotDeleted()
    {
        Manuscript paper = Paper(PaperStage.Revision);
        JournalSubmission submission = Submission();
        submission.Decisions.Add(new EditorialDecisionEvent { Id = FirstDecisionId, Decision = EditorialDecision.MajorRevision, DecisionDate = Today });
        submission.ReviewerResponses.Add(new ReviewerResponseItem { DecisionId = FirstDecisionId, CommentText = "Clarify." });
        paper.Submissions.Add(submission);
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        DecisionsList decisions = page.Section.Decisions;
        decisions.SelectedRow = decisions.Rows.Single();
        page.Questions.DecisionAnswers.Enqueue(true);

        await decisions.DeleteCommand.ExecuteAsync(null);

        Assert.AreEqual("This editorial decision is linked to reviewer responses. Reassign or remove those response items before deleting the decision.", decisions.Message);
        Assert.IsEmpty(page.Questions.DecisionQuestions);
        Assert.HasCount(1, page.Working.Submissions.Single().Decisions);
    }

    // A read-only library, or library work running: nothing that writes is
    // on, and each says why.
    [TestMethod]
    public async Task AReadOnlyOrBusyLibraryOffersNoWrite()
    {
        Manuscript paper = Paper(PaperStage.Revision);
        JournalSubmission submission = Submission();
        submission.Decisions.Add(new EditorialDecisionEvent { Id = FirstDecisionId, Decision = EditorialDecision.MajorRevision, DecisionDate = Today });
        paper.Submissions.Add(submission);

        SubmissionsTestPage readOnly = await SubmissionsTestPage.Open(paper, canSave: false);
        DecisionsList decisions = readOnly.Section.Decisions;
        decisions.SelectedRow = decisions.Rows.Single();
        Assert.IsFalse(decisions.AddCommand.CanExecute(null));
        Assert.IsFalse(decisions.EditCommand.CanExecute(null));
        Assert.IsFalse(decisions.DeleteCommand.CanExecute(null));
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, decisions.WhyNoWrite);
        Assert.IsFalse(readOnly.Overview.RevisionDeadline.OpenCommand.CanExecute(null));
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, readOnly.Overview.RevisionDeadline.Hint);

        SubmissionsTestPage busy = await SubmissionsTestPage.Open(Paper(PaperStage.Submitted, submissions: [Submission()]));
        busy.Section.Decisions.AddCommand.Execute(null);
        DecisionEditor editor = busy.Section.Decisions.Editor!;
        busy.Session.SetWorking(true);
        Assert.IsFalse(busy.Section.Decisions.AddCommand.CanExecute(null));
        Assert.IsFalse(editor.SaveCommand.CanExecute(null), "Add Decision stayed on while library work runs.");
        Assert.AreEqual(LibrarySaveReport.SavingText, busy.Section.Decisions.WhyNoWrite);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.IsEmpty(busy.Working.Submissions.Single().Decisions, "A decision was kept while library work runs.");

        busy.Session.SetWorking(false);
        Assert.IsTrue(editor.SaveCommand.CanExecute(null));
    }

    // Target map row 86: Save on a held stage that needs a decision stops
    // before writing, opens a new decision on the latest submission with
    // Record and Save and today's line; Record and Save records it and
    // finishes the Save.
    [TestMethod]
    public async Task SaveOnAStageThatNeedsADecisionStopsAndRecordAndSaveResumes()
    {
        Manuscript paper = Paper(PaperStage.UnderReview);
        paper.Submissions.Add(Submission());
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        page.Frame.ShowSection(ManuscriptSectionKeys.Overview);
        page.ChooseStage(PaperStage.Accepted);

        Assert.IsFalse(await page.Frame.SaveAsync());

        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreEqual(SubmissionsSection.SectionKey, page.Frame.SelectedSection?.Key, "The Submissions section is not shown.");
        Assert.AreEqual("PaperRoute did not find an accepted editorial decision, so the current stage was not changed.", page.Frame.StageMessage);
        DecisionEditor editor = page.Section.Decisions.Editor ?? throw new AssertFailedException("No decision opened.");
        Assert.AreEqual(DecisionEditorKind.Required, editor.Kind);
        Assert.AreEqual("Record and Save", editor.SaveText);
        Assert.AreEqual("Accepted requires an Accepted editorial decision.", editor.StepLine);
        Assert.AreEqual(EditorialDecision.Rejected, editor.SelectedChoice?.Decision, "The first decision is not chosen at first.");

        editor.SelectedChoice = DecisionTexts.Choices.Single(choice => choice.Decision == EditorialDecision.Accepted);
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.AreEqual(1, page.Store.Writes, "Record and Save did not finish the Save.");
        Assert.AreEqual(PaperStage.Accepted, page.Saved.CurrentStage);
        Assert.AreEqual(EditorialDecision.Accepted, page.Saved.Submissions.Single().Decisions.Single().Decision);
        Assert.IsNull(page.Section.Decisions.Editor);
        Assert.AreEqual(PaperStage.Accepted, page.Overview.SelectedStage?.Stage);
    }

    // Revision's line, and Cancel: nothing written, the stage still held.
    [TestMethod]
    public async Task CancelOnRecordAndSaveWritesNothing()
    {
        Manuscript paper = Paper(PaperStage.UnderReview);
        paper.Submissions.Add(Submission());
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        page.ChooseStage(PaperStage.Revision);
        Assert.IsFalse(await page.Frame.SaveAsync());
        DecisionEditor editor = page.Section.Decisions.Editor!;
        Assert.AreEqual("Revision is driven by a Major Revision, Minor Revision, or Revise & Resubmit decision.", editor.StepLine);

        editor.CancelCommand.Execute(null);

        Assert.IsNull(page.Section.Decisions.Editor);
        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreEqual(PaperStage.Revision, page.Frame.Copy.HeldStage, "Cancel dropped the held stage.");
        Assert.IsEmpty(page.Working.Submissions.Single().Decisions);
    }

    // A decision that does not support the stage held: Record and Save keeps
    // it and Save stops again with the stage's message, as today's "Stage Not
    // Changed" (EditManuscriptForm.vb:4473-4483).
    [TestMethod]
    public async Task RecordAndSaveWithAnotherDecisionStopsAgain()
    {
        Manuscript paper = Paper(PaperStage.UnderReview);
        paper.Submissions.Add(Submission());
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        page.ChooseStage(PaperStage.Accepted);
        Assert.IsFalse(await page.Frame.SaveAsync());

        DecisionEditor editor = page.Section.Decisions.Editor!;
        editor.SelectedChoice = DecisionTexts.Choices.Single(choice => choice.Decision == EditorialDecision.MajorRevision);
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreEqual(PaperStage.Accepted, page.Frame.Copy.HeldStage);
        Assert.HasCount(1, page.Working.Submissions.Single().Decisions);
        Assert.AreEqual(DecisionEditorKind.Required, page.Section.Decisions.Editor?.Kind, "Save did not open the decision again.");
    }

    // No submission yet: the submission comes first, then the decision, then
    // the Save (EditManuscriptForm.vb:4357-4460).
    [TestMethod]
    public async Task WithNoSubmissionTheSubmissionComesFirstThenTheDecision()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(PaperStage.Draft));
        page.ChooseStage(PaperStage.Revision);
        Assert.IsFalse(await page.Frame.SaveAsync());

        SubmissionEditor submission = page.Section.Editor!;
        Assert.AreEqual(DecisionTexts.RecordSubmissionFirst, submission.StepLine);
        submission.JournalName = Nature;
        await submission.SaveCommand.ExecuteAsync(null);

        Assert.AreEqual(0, page.Store.Writes, "The Save went on without the decision.");
        Assert.IsNull(page.Section.Editor);
        DecisionEditor decision = page.Section.Decisions.Editor ?? throw new AssertFailedException("The decision did not open after the submission.");
        Assert.AreEqual(DecisionEditorKind.Required, decision.Kind);
        decision.SelectedChoice = DecisionTexts.Choices.Single(choice => choice.Decision == EditorialDecision.MajorRevision);
        await decision.SaveCommand.ExecuteAsync(null);

        Assert.AreEqual(1, page.Store.Writes);
        Assert.AreEqual(PaperStage.Revision, page.Saved.CurrentStage);
        JournalSubmission saved = page.Saved.Submissions.Single();
        Assert.AreEqual(Nature, saved.JournalName);
        Assert.AreEqual(EditorialDecision.MajorRevision, saved.Decisions.Single().Decision);
    }

    // #368 case 1 through the page: a rejection recorded clears the Target
    // journal box, which Save writes; deleting it puts the journal back.
    [TestMethod]
    public async Task Issue368TheTargetJournalBoxFollowsADecisionRecordedOrDeleted()
    {
        Manuscript paper = Paper(PaperStage.UnderReview);
        paper.Submissions.Add(Submission());
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        Assert.AreEqual(Lancet, page.Overview.TargetJournalText.Text);
        DecisionsList decisions = page.Section.Decisions;

        decisions.AddCommand.Execute(null);
        decisions.Editor!.SelectedChoice = DecisionTexts.Choices.Single(choice => choice.Decision == EditorialDecision.Rejected);
        await decisions.Editor.SaveCommand.ExecuteAsync(null);

        Assert.AreEqual(string.Empty, page.Overview.TargetJournalText.Text, "The Target journal box did not follow the rejection.");
        Assert.AreEqual(PaperStage.Draft, page.Overview.SelectedStage?.Stage, "The stage list did not follow the rejection.");
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.IsTrue(string.IsNullOrEmpty(page.Saved.TargetJournal), "Save wrote the Target journal the rejection cleared.");
        Assert.AreEqual(PaperStage.Draft, page.Saved.CurrentStage);

        decisions.SelectedRow = decisions.Rows.Single();
        page.Questions.DecisionAnswers.Enqueue(true);
        await decisions.DeleteCommand.ExecuteAsync(null);

        Assert.AreEqual(Lancet, page.Overview.TargetJournalText.Text, "The Target journal box did not follow the decision deleted.");
        Assert.AreEqual(PaperStage.Submitted, page.Overview.SelectedStage?.Stage, "The stage did not come back from the submission left.");
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(Lancet, page.Saved.TargetJournal);
    }

    // Choosing another submission shows its decisions and closes an editor
    // with nothing typed.
    [TestMethod]
    public async Task TheTabFollowsTheSubmissionSelected()
    {
        Manuscript paper = Paper(PaperStage.Revision);
        JournalSubmission first = Submission();
        first.SubmittedDate = new DateTime(2026, 1, 5);
        first.Decisions.Add(new EditorialDecisionEvent { Id = FirstDecisionId, Decision = EditorialDecision.DeskRejected, DecisionDate = new DateTime(2026, 1, 20) });
        var second = new JournalSubmission { JournalName = Nature, SubmittedDate = new DateTime(2026, 2, 1) };
        second.Decisions.Add(new EditorialDecisionEvent { Id = SecondDecisionId, Decision = EditorialDecision.MajorRevision, DecisionDate = new DateTime(2026, 3, 1) });
        paper.Submissions.AddRange([first, second]);
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        DecisionsList decisions = page.Section.Decisions;

        Assert.AreEqual(SecondDecisionId, decisions.Rows.Single().Id, "The latest submission's decisions are not shown.");

        page.Section.SelectedRow = page.Section.Rows.Single(row => row.Id == SubmissionId);
        Assert.AreEqual(FirstDecisionId, decisions.Rows.Single().Id);
        decisions.AddCommand.Execute(null);
        Assert.IsTrue(decisions.IsEditing);

        page.Section.SelectedRow = page.Section.Rows.Single(row => row.Id != SubmissionId);
        Assert.AreEqual(SecondDecisionId, decisions.Rows.Single().Id);
        Assert.IsFalse(decisions.IsEditing, "The editor stayed open on another submission.");
    }

    private static Manuscript Paper(PaperStage stage, JournalSubmission[]? submissions = null)
    {
        Manuscript paper = Papers.Paper("A Study of Decisions", stage, journal: Lancet);
        paper.Submissions.AddRange(submissions ?? []);
        return paper;
    }

    private static JournalSubmission Submission() => new()
    {
        Id = SubmissionId,
        JournalName = Lancet,
        SubmittedDate = new DateTime(2026, 3, 2),
    };
}
