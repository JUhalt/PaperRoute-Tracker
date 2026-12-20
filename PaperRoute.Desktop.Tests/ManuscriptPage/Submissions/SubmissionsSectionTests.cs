using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions;

// Build 12 (#427) with no window: the Submissions section of the manuscript
// page as the shell makes it (the catalog's row over the shell's services,
// shown through the navigator), over a library in memory that saves through
// the store in memory. The list as today's draws and reads it, the detail
// pane's header, Record and Edit in the working copy with today's defaults
// and checks, Delete's refusal and question, the Save that stops on a held
// stage and its Record and Save, the revision deadline, and the read-only
// and busy rules. Nothing touches a disk.
[TestClass]
public sealed class SubmissionsSectionTests : StorageCheckedTests
{
    private const string Lancet = "Journal of Careful Tests";
    private const string Nature = "Annals of Fine Studies";
    private const string LancetPortal = "https://submit.example.org/careful";
    private const string NaturePortal = "https://submit.example.org/fine";

    private static readonly Guid LancetId = Guid.Parse("b2b00000-0000-4000-8000-000000000001");
    private static readonly Guid NatureId = Guid.Parse("b2b00000-0000-4000-8000-000000000002");
    private static readonly Guid FirstId = Guid.Parse("b2b00000-0000-4000-8000-000000000011");
    private static readonly Guid SecondId = Guid.Parse("b2b00000-0000-4000-8000-000000000012");
    private static readonly Guid DecisionId = Guid.Parse("b2b00000-0000-4000-8000-000000000021");

    private static DateTime Today => CoreClock.Now.Date;

    // The rows as today's list draws them (EditManuscriptForm.vb:3770-3851)
    // and reads them (:3529-3580); the most recent is selected, and its
    // header reads as today's details (SubmissionDetailsForm.vb:692-773).
    [TestMethod]
    public async Task TheRowsAndHeaderReadAsToday()
    {
        Manuscript paper = Paper(PaperStage.Submitted);
        JournalSubmission first = Submission(FirstId, Nature, new DateTime(2026, 3, 2));
        first.ManuscriptNumber = "AFS-17";
        first.Decisions.Add(new EditorialDecisionEvent { Id = DecisionId, Decision = EditorialDecision.RejectedAfterReview, DecisionDate = new DateTime(2026, 5, 9) });
        first.Correspondence.Add(new CorrespondenceItem { Title = "Letter" });
        JournalSubmission second = Submission(SecondId, Lancet, new DateTime(2026, 6, 1));
        second.FollowUpDate = new DateTime(2026, 7, 1);
        second.Notes = "Sent with the cover letter.";
        second.PortalUrl = LancetPortal;
        paper.Submissions.AddRange([first, second]);

        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        SubmissionsSection section = page.Section;

        CollectionAssert.AreEqual(new[] { Nature, Lancet }, section.Rows.Select(row => row.Journal).ToArray());
        CollectionAssert.AreEqual(new[] { "Submitted Mar 2, 2026  ·  AFS-17", "Submitted Jun 1, 2026" }, section.Rows.Select(row => row.DatesLine).ToArray());
        CollectionAssert.AreEqual(new[] { "Rejected after review  ·  May 9, 2026", "Awaiting decision  ·  follow up Jul 1" }, section.Rows.Select(row => row.Outcome).ToArray());
        CollectionAssert.AreEqual(new[] { SubmissionOutcomeTone.Muted, SubmissionOutcomeTone.Muted }, section.Rows.Select(row => row.Tone).ToArray());
        CollectionAssert.AreEqual(
            new[] { "Mar 2, 2026 - Annals of Fine Studies - AFS-17 - 1 decision - 1 file", "Jun 1, 2026 - Journal of Careful Tests - Notes - Portal - Follow-up Jul 1" },
            section.Rows.Select(row => row.AutomationName).ToArray());
        Assert.AreEqual(SubmissionsSection.SelectToSee, section.InfoText);
        Assert.AreSame(section.Rows[1], section.SelectedRow, "The most recent submission was not selected.");
        Assert.AreEqual(Lancet, section.DetailJournal);
        Assert.AreEqual("Submitted June 1, 2026  ·  Follow up July 1, 2026", section.DetailMeta);
        Assert.AreEqual("Sent with the cover letter.", section.DetailNotes);
        Assert.IsTrue(section.HasPortal);
        Assert.IsTrue(section.ShowsDetail);

        section.SelectedRow = section.Rows[0];
        Assert.AreEqual("Manuscript ID AFS-17  ·  Submitted March 2, 2026", section.DetailMeta);
        Assert.IsFalse(section.HasDetailNotes);
        Assert.IsFalse(section.HasPortal);
        Assert.IsFalse(section.OpenPortalCommand.CanExecute(null));
        Assert.AreEqual("Submissions", section.Title);
    }

    // The outcome's colour (OutcomeColor): muted awaiting or rejected, green
    // accepted, amber otherwise.
    [TestMethod]
    [DataRow(EditorialDecision.Accepted, SubmissionOutcomeTone.Accepted, "Accepted", DisplayName = "accepted")]
    [DataRow(EditorialDecision.MajorRevision, SubmissionOutcomeTone.Other, "Major revision", DisplayName = "major revision")]
    [DataRow(EditorialDecision.DeskRejected, SubmissionOutcomeTone.Muted, "Desk rejected", DisplayName = "desk rejected")]
    public async Task TheOutcomeTakesItsDecisionsTone(EditorialDecision decision, SubmissionOutcomeTone tone, string words)
    {
        Manuscript paper = Paper(PaperStage.Submitted);
        JournalSubmission submission = Submission(FirstId, Lancet, new DateTime(2026, 3, 2));
        submission.Decisions.Add(new EditorialDecisionEvent { Decision = decision, DecisionDate = new DateTime(2026, 4, 2) });
        paper.Submissions.Add(submission);

        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);

        Assert.AreEqual(tone, page.Section.Rows.Single().Tone);
        Assert.AreEqual(words + "  ·  Apr 2, 2026", page.Section.Rows.Single().Outcome);
    }

    [TestMethod]
    public async Task NoSubmissionsSaysTodaysLines()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(PaperStage.Draft));

        Assert.IsEmpty(page.Section.Rows);
        Assert.AreEqual("No journal submissions recorded. Record one when you send the manuscript to a journal.", page.Section.InfoText);
        Assert.IsTrue(page.Section.ShowsNothingSelected);
        Assert.IsTrue(page.Section.RecordCommand.CanExecute(null));
        Assert.IsFalse(page.Section.EditCommand.CanExecute(null), "Edit is on with nothing selected.");
        Assert.IsFalse(page.Section.DeleteCommand.CanExecute(null), "Delete is on with nothing selected.");
    }

    // Record Submission...: the editor starts at the target journal, with its
    // Journal Library link and portal, Submitted today and the follow-up a
    // month on; Add Submission puts it in the working copy, stamped, with
    // the stage put right from it, and only Save writes it.
    [TestMethod]
    public async Task RecordStartsAtTheTargetJournalAndAddsInTheWorkingCopy()
    {
        Manuscript paper = Paper(PaperStage.Draft, Lancet);
        paper.TargetJournalId = LancetId;
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper, Library());

        page.Section.RecordCommand.Execute(null);
        SubmissionEditor editor = page.Section.Editor ?? throw new AssertFailedException("The editor did not open.");
        Assert.AreEqual(SubmissionEditorKind.New, editor.Kind);
        Assert.AreEqual("Record Journal Submission", editor.Heading);
        Assert.AreEqual("Add Submission", editor.SaveText);
        Assert.AreEqual(Lancet, editor.JournalName);
        Assert.AreEqual(LancetId, editor.JournalId);
        Assert.AreEqual(LancetPortal, editor.PortalUrl);
        Assert.AreEqual(Today, editor.SubmittedDate);
        Assert.IsFalse(editor.RemindFollowUp);
        Assert.AreEqual(Today.AddDays(30), editor.FollowUpDate);
        Assert.IsFalse(page.Frame.HasUnsavedWork, "An untouched editor made the page unsaved.");
        Assert.AreEqual(SubmissionFocus.Journal, page.Focus[^1]);

        editor.ManuscriptNumber = "  JCT-9  ";
        editor.SubmittedDate = new DateTime(2026, 11, 2);
        Assert.AreEqual(new DateTime(2026, 12, 2), editor.FollowUpDate, "The follow-up did not follow Submitted.");
        editor.RemindFollowUp = true;
        editor.FollowUpDate = new DateTime(2026, 12, 20);
        editor.Notes = " Through the portal. ";
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.IsNull(page.Section.Editor, "The editor stayed open.");
        JournalSubmission added = page.Working.Submissions.Single();
        Assert.AreEqual(Lancet, added.JournalName);
        Assert.AreEqual(LancetId, added.JournalId);
        Assert.AreEqual("JCT-9", added.ManuscriptNumber);
        Assert.AreEqual(new DateTime(2026, 11, 2), added.SubmittedDate);
        Assert.AreEqual(new DateTime(2026, 12, 20), added.FollowUpDate);
        Assert.AreEqual(LancetPortal, added.PortalUrl);
        Assert.AreEqual("Through the portal.", added.Notes);
        Assert.IsNotNull(added.RecordedAtUtc, "The submission was not stamped as created.");
        Assert.AreEqual(PaperStage.Submitted, page.Working.CurrentStage, "The stage was not put right from the submission.");
        Assert.AreSame(page.Section.Rows.Single(), page.Section.SelectedRow);
        Assert.AreEqual(0, page.Store.Writes, "Recording a submission wrote before Save.");
        Assert.IsTrue(page.Frame.HasUnsavedWork);

        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(1, page.Store.Saves);
        Assert.AreEqual("JCT-9", page.Saved.Submissions.Single().ManuscriptNumber);
        Assert.AreEqual(PaperStage.Submitted, page.Saved.CurrentStage);
    }

    // Today's checks, each under its field: a blank journal, then a portal
    // that is not http or https; nothing joins the working copy.
    [TestMethod]
    public async Task TheEditorsChecksAreTodays()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(PaperStage.Draft, string.Empty));
        page.Section.RecordCommand.Execute(null);
        SubmissionEditor editor = page.Section.Editor!;

        await editor.SaveCommand.ExecuteAsync(null);
        Assert.AreEqual("Please enter the journal name.", editor.JournalProblem);
        Assert.AreEqual(SubmissionFocus.Journal, page.Focus[^1]);

        editor.JournalName = Nature;
        Assert.IsFalse(editor.HasJournalProblem, "The journal's problem stayed after a name was typed.");
        editor.PortalUrl = "ftp://files.example.org";
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.AreEqual("Publisher portal must be a valid http:// or https:// address. You may also leave this field blank.", editor.PortalProblem);
        Assert.AreEqual(SubmissionFocus.Portal, page.Focus[^1]);
        Assert.IsEmpty(page.Working.Submissions);
        Assert.AreSame(editor, page.Section.Editor);

        editor.PortalUrl = string.Empty;
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.AreEqual(string.Empty, page.Working.Submissions.Single().PortalUrl);
    }

    // The portal filled in from the target journal belongs to it: another
    // name drops it, the name typed back brings it back (#224).
    [TestMethod]
    public async Task ThePortalStaysWithItsJournal()
    {
        Manuscript paper = Paper(PaperStage.Draft, Lancet);
        paper.TargetJournalId = LancetId;
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper, Library());
        page.Section.RecordCommand.Execute(null);
        SubmissionEditor editor = page.Section.Editor!;

        editor.JournalName = "Some Other Journal";
        Assert.AreEqual(string.Empty, editor.PortalUrl);
        editor.JournalName = Lancet.ToUpperInvariant();
        Assert.AreEqual(LancetPortal, editor.PortalUrl);

        // A name that is not the linked journal's drops the link at Add.
        editor.JournalName = "Some Other Journal";
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.IsNull(page.Working.Submissions.Single().JournalId, "A journal typed over the linked one kept the link.");
    }

    // The Journal Library chooser in place of Use Library...: the journal's
    // name and id, and its portal over an empty one or over the standard
    // portal of the journal chosen before; a portal typed stays.
    [TestMethod]
    public async Task ChoosingFromTheLibraryWritesTheEditor()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(PaperStage.Draft, string.Empty), Library());
        page.Section.RecordCommand.Execute(null);
        SubmissionEditor editor = page.Section.Editor!;

        Choose(page, NatureId);
        Assert.AreEqual((Nature, (Guid?)NatureId, NaturePortal), (editor.JournalName, editor.JournalId, editor.PortalUrl));
        Assert.IsFalse(editor.Chooser.IsOpen, "The chooser stayed open after a choice.");

        Choose(page, LancetId);
        Assert.AreEqual((Lancet, (Guid?)LancetId, LancetPortal), (editor.JournalName, editor.JournalId, editor.PortalUrl), "The prior journal's portal was not replaced.");

        editor.PortalUrl = "https://typed.example.org";
        Choose(page, NatureId);
        Assert.AreEqual("https://typed.example.org", editor.PortalUrl, "A typed portal was replaced.");

        await editor.SaveCommand.ExecuteAsync(null);
        Assert.AreEqual(NatureId, page.Working.Submissions.Single().JournalId);
    }

    // Edit: the submission as it stands; Save Changes keeps its decisions
    // and correspondence, stamps it as modified, and puts the stage right.
    [TestMethod]
    public async Task EditKeepsTheChildListsAndStampsTheChange()
    {
        Manuscript paper = Paper(PaperStage.Submitted, Lancet);
        paper.StageEnteredDate = new DateTime(2026, 3, 2);
        JournalSubmission submission = Submission(FirstId, Lancet, new DateTime(2026, 3, 2));
        submission.JournalId = LancetId;
        submission.FollowUpDate = new DateTime(2026, 4, 2);
        submission.Decisions.Add(new EditorialDecisionEvent { Decision = EditorialDecision.MajorRevision, DecisionDate = new DateTime(2026, 4, 1) });
        submission.Correspondence.Add(new CorrespondenceItem { Title = "Letter" });
        paper.Submissions.Add(submission);
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper, Library());

        page.Section.EditCommand.Execute(null);
        SubmissionEditor editor = page.Section.Editor!;
        Assert.AreEqual(("Edit Journal Submission", "Save Changes"), (editor.Heading, editor.SaveText));
        Assert.AreEqual((Lancet, "", new DateTime(2026, 3, 2)), (editor.JournalName, editor.ManuscriptNumber, editor.SubmittedDate!.Value));
        Assert.IsTrue(editor.RemindFollowUp);
        Assert.AreEqual(new DateTime(2026, 4, 2), editor.FollowUpDate);
        editor.SubmittedDate = new DateTime(2026, 3, 5);
        Assert.AreEqual(new DateTime(2026, 4, 2), editor.FollowUpDate, "An edit's follow-up followed Submitted.");
        Assert.IsFalse(page.Section.RecordCommand.CanExecute(null), "Record is on while an editor is open.");
        Assert.IsFalse(page.Section.IsListEnabled, "The list can change while an editor is open.");

        editor.ManuscriptNumber = "JCT-1";
        editor.RemindFollowUp = false;
        editor.JournalName = "Journal of Careful Tests, Renamed";
        await editor.SaveCommand.ExecuteAsync(null);

        JournalSubmission changed = page.Working.Submissions.Single();
        Assert.AreEqual(FirstId, changed.Id);
        Assert.AreEqual("JCT-1", changed.ManuscriptNumber);
        Assert.IsNull(changed.FollowUpDate);
        Assert.AreEqual(new DateTime(2026, 3, 5), changed.SubmittedDate);
        Assert.IsNull(changed.JournalId, "A name that is not the linked journal's kept the link.");
        Assert.HasCount(1, changed.Decisions);
        Assert.HasCount(1, changed.Correspondence);
        Assert.IsNotNull(changed.LastModifiedAtUtc, "The edit was not stamped as modified.");
        Assert.AreEqual(PaperStage.Revision, page.Working.CurrentStage, "The stage was not put right from the latest decision.");
    }

    // An edit whose journal conflicts with a packet that uses the submission
    // is refused in the core's words, under the journal; nothing changes.
    [TestMethod]
    public async Task AnEditThatConflictsWithItsPacketIsRefused()
    {
        Manuscript paper = Paper(PaperStage.Submitted, Lancet);
        JournalSubmission submission = Submission(FirstId, Lancet, new DateTime(2026, 3, 2));
        submission.JournalId = LancetId;
        paper.Submissions.Add(submission);
        paper.SubmissionPackets.Add(new SubmissionPacket { Label = "First round", SubmissionId = FirstId, JournalId = LancetId });
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper, Library());
        string before = page.Frame.Copy.Snapshot();

        page.Section.EditCommand.Execute(null);
        Choose(page, NatureId);
        await page.Section.Editor!.SaveCommand.ExecuteAsync(null);

        Assert.AreEqual(
            "This submission's reusable journal conflicts with the linked Submission Packet 'First round' or its readiness profile. Open Submission Packets and unlink or reassign the packet before changing this submission's journal.",
            page.Section.Editor!.JournalProblem);
        Assert.AreEqual(before, page.Frame.Copy.Snapshot(), "The refused edit changed the working copy.");
    }

    // Delete is refused, in today's words, while a packet uses the submission.
    [TestMethod]
    public async Task DeleteIsRefusedWhileAPacketUsesTheSubmission()
    {
        Manuscript paper = Paper(PaperStage.Submitted);
        paper.Submissions.Add(Submission(FirstId, Lancet, new DateTime(2026, 3, 2)));
        paper.SubmissionPackets.Add(new SubmissionPacket { Label = "First round", SubmissionId = FirstId });
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);

        await page.Section.DeleteCommand.ExecuteAsync(null);

        Assert.AreEqual("This submission is linked to a Submission Packet. Open Submission Packets and unlink or delete the packet before deleting this submission.", page.Section.Message);
        Assert.IsEmpty(page.Questions.DeleteQuestions, "The question was asked.");
        Assert.HasCount(1, page.Working.Submissions);
    }

    // Delete asks today's question; No keeps the submission, Yes takes it
    // out of the working copy and puts the stage right; only Save writes.
    [TestMethod]
    public async Task DeleteAsksAndYesRemovesInTheWorkingCopy()
    {
        Manuscript paper = Paper(PaperStage.Submitted);
        paper.StageEnteredDate = new DateTime(2026, 3, 2);
        JournalSubmission submission = Submission(FirstId, Lancet, new DateTime(2026, 3, 2));
        submission.Decisions.Add(new EditorialDecisionEvent { Decision = EditorialDecision.Rejected, DecisionDate = new DateTime(2026, 4, 2) });
        paper.Submissions.Add(submission);
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);

        await page.Section.DeleteCommand.ExecuteAsync(null);
        Assert.HasCount(1, page.Working.Submissions, "No deleted the submission.");
        Assert.AreEqual(
            "Delete the submission to 'Journal of Careful Tests' (submitted Mar 2, 2026)?" + Environment.NewLine + Environment.NewLine +
            "This also removes 1 editorial decision." + Environment.NewLine + Environment.NewLine +
            "The manuscript's stage may change to match the submissions left. Discarding the manuscript's unsaved changes leaves the saved library unchanged.",
            page.Questions.DeleteQuestions.Single());

        page.Questions.DeleteAnswers.Enqueue(true);
        await page.Section.DeleteCommand.ExecuteAsync(null);

        Assert.IsEmpty(page.Working.Submissions);
        Assert.IsEmpty(page.Section.Rows);
        Assert.AreEqual(SubmissionsSection.NoSubmissions, page.Section.InfoText);
        Assert.AreEqual(SubmissionFocus.Record, page.Focus[^1]);
        Assert.AreEqual(0, page.Store.Writes);
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.IsEmpty(page.Saved.Submissions);
    }

    // What goes with the submission, with real plurals and the Oxford comma
    // only for three kinds (EditManuscriptForm.vb:4109-4165).
    [TestMethod]
    public void TheDeleteQuestionNamesWhatGoesWithIt()
    {
        JournalSubmission submission = Submission(FirstId, Lancet, new DateTime(2026, 3, 2));
        submission.Decisions.AddRange([new EditorialDecisionEvent(), new EditorialDecisionEvent()]);
        submission.Correspondence.Add(new CorrespondenceItem());
        string two = SubmissionsSection.DeleteQuestion(submission);
        StringAssert.Contains(two, "This also removes 2 editorial decisions and 1 item from Correspondence & Files.");

        submission.ReviewerResponses.AddRange([new ReviewerResponseItem(), new ReviewerResponseItem()]);
        string three = SubmissionsSection.DeleteQuestion(submission);
        StringAssert.Contains(three, "This also removes 2 editorial decisions, 1 item from Correspondence & Files, and 2 reviewer comments with their drafted responses.");

        string none = SubmissionsSection.DeleteQuestion(Submission(SecondId, Nature, new DateTime(2026, 3, 2)));
        Assert.IsFalse(none.Contains("This also removes", StringComparison.Ordinal), none);
    }

    // #427's first: a Save with a held stage that needs a submission stops
    // before it writes anything and opens the new submission with Record and
    // Save, which records it and finishes the Save at the stage chosen.
    [TestMethod]
    public async Task TheStageChangeSaveStopsBeforeWritingAndResumes()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(PaperStage.Draft, Lancet), Library());
        Assert.IsTrue(page.Frame.ShowSection(OverviewSection.SectionKey));
        page.ChooseStage(PaperStage.UnderReview);

        Assert.IsFalse(await page.Frame.SaveAsync(), "Save went on with no submission.");

        Assert.AreEqual(0, page.Store.Writes, "The stopped Save wrote.");
        Assert.AreEqual("PaperRoute did not find an active Journal Submission record, so the current stage was not changed.", page.Frame.StageMessage);
        Assert.AreSame(page.Section, page.Frame.SelectedSection, "The Submissions section was not shown.");
        SubmissionEditor editor = page.Section.Editor ?? throw new AssertFailedException("The new submission did not open.");
        Assert.AreEqual(SubmissionEditorKind.Required, editor.Kind);
        Assert.AreEqual("Record and Save", editor.SaveText);
        Assert.AreEqual("PaperRoute ties Under Review to an active Journal Submission record." + Environment.NewLine + Environment.NewLine + "Record the submission details now?", editor.StepLine);
        Assert.AreEqual(Lancet, editor.JournalName);
        Assert.AreEqual(PaperStage.UnderReview, page.Frame.Copy.HeldStage);

        editor.ManuscriptNumber = "JCT-77";
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.AreEqual(1, page.Store.Saves, "Record and Save did not save once.");
        Assert.AreEqual(PaperStage.UnderReview, page.Saved.CurrentStage);
        Assert.AreEqual("JCT-77", page.Saved.Submissions.Single().ManuscriptNumber);
        Assert.AreEqual("Stage changed from Submitted to UnderReview.", page.Saved.History[^1].Note);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.IsNull(page.Frame.Copy.HeldStage);
        Assert.AreEqual(string.Empty, page.Frame.StageMessage);
        Assert.IsNull(page.Section.Editor);
    }

    // Cancel ends the Save with nothing written; the stage stays an unsaved
    // edit with its message, and nothing joins the working copy.
    [TestMethod]
    public async Task CancelLeavesTheStageUnsavedAndNothingWritten()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(PaperStage.Draft, Lancet), Library());
        page.ChooseStage(PaperStage.Submitted);
        Assert.IsFalse(await page.Frame.SaveAsync());
        SubmissionEditor editor = page.Section.Editor!;
        editor.Notes = "Typed, then cancelled.";

        editor.CancelCommand.Execute(null);

        Assert.IsNull(page.Section.Editor);
        Assert.AreEqual(0, page.Store.Writes);
        Assert.IsEmpty(page.Working.Submissions);
        Assert.AreEqual(PaperStage.Submitted, page.Frame.Copy.HeldStage);
        Assert.AreEqual(PaperStage.Draft, page.Working.CurrentStage);
        Assert.IsTrue(page.Frame.HasUnsavedWork, "The held stage was dropped.");
        Assert.AreEqual("PaperRoute did not find an active Journal Submission record, so the current stage was not changed.", page.Frame.StageMessage);
        Assert.AreEqual(PaperStage.Submitted, page.Overview.SelectedStage?.Stage);
    }

    // #368 through the page: a submission recorded updates the Target journal
    // box, and after Record and Save the stage list shows the stage saved.
    [TestMethod]
    public async Task Issue368TheTargetJournalBoxAndTheStageListFollowRecordAndSave()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(PaperStage.Draft, Lancet), Library());
        page.ChooseStage(PaperStage.UnderReview);
        Assert.IsFalse(await page.Frame.SaveAsync());
        SubmissionEditor editor = page.Section.Editor!;
        editor.JournalName = Nature;

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.AreEqual(Nature, page.Overview.TargetJournalText.Text, "The Target journal box did not follow the submission.");
        Assert.AreEqual(PaperStage.UnderReview, page.Overview.SelectedStage?.Stage, "The stage list does not show the stage saved.");
        Assert.AreEqual(PaperStage.UnderReview, page.Saved.CurrentStage);
        Assert.AreEqual(Nature, page.Saved.TargetJournal);
    }

    // A stage that needs a decision, with no submission yet: the submission
    // comes first, in today's words (EditManuscriptForm.vb:4366-4379); the
    // decision is the Editorial History's (DECISIONS).
    [TestMethod]
    public async Task AStageThatNeedsADecisionRecordsTheSubmissionFirst()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(PaperStage.Draft, Lancet));
        page.ChooseStage(PaperStage.Accepted);

        Assert.IsFalse(await page.Frame.SaveAsync());

        SubmissionEditor editor = page.Section.Editor ?? throw new AssertFailedException("The new submission did not open.");
        Assert.AreEqual(SubmissionEditorKind.Required, editor.Kind);
        Assert.AreEqual("This stage requires an editorial decision attached to a Journal Submission." + Environment.NewLine + Environment.NewLine + "Record the submission first?", editor.StepLine);
        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreEqual(PaperStage.Accepted, page.Frame.Copy.HeldStage);
    }

    // An editor with typed values is the page's unsaved work: Save stops on
    // it in the Authors section's words and the leave question covers it;
    // Discard closes it.
    [TestMethod]
    public async Task TypedValuesInTheEditorStopSave()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(PaperStage.Draft, Lancet));
        int raised = 0;
        page.Section.PendingChanged += (_, _) => raised++;
        page.Section.RecordCommand.Execute(null);
        SubmissionEditor editor = page.Section.Editor!;

        editor.Notes = "Half typed";

        Assert.IsTrue(page.Frame.HasUnsavedWork);
        Assert.AreEqual(1, raised);
        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.AreEqual(new FieldProblem(SubmissionsSection.EditorField, "Choose Add Submission to keep this submission, or Cancel."), page.Frame.Problems.Single());
        Assert.AreEqual("Choose Add Submission to keep this submission, or Cancel.", editor.UnfinishedProblem);
        Assert.AreEqual(SubmissionFocus.EditorSave, page.Focus[^1]);
        Assert.AreEqual(0, page.Store.Writes);

        page.Frame.Discard();
        Assert.IsNull(page.Section.Editor);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // An untouched editor closes at Save, which then has nothing to write.
    [TestMethod]
    public async Task AnUntouchedEditorClosesAtSave()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(PaperStage.Draft, Lancet));
        page.Section.RecordCommand.Execute(null);

        Assert.IsTrue(await page.Frame.SaveAsync());

        Assert.IsNull(page.Section.Editor);
        Assert.AreEqual(0, page.Store.Writes);
    }

    // A library that cannot be saved: every control that writes is off and
    // says why, in the frame's line, and refuses when run anyway; Open
    // Portal still opens.
    [TestMethod]
    public async Task AReadOnlyLibraryOffersNoWrite()
    {
        Manuscript paper = Paper(PaperStage.Submitted);
        JournalSubmission submission = Submission(FirstId, Lancet, new DateTime(2026, 3, 2));
        submission.PortalUrl = LancetPortal;
        paper.Submissions.Add(submission);
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper, canSave: false);
        SubmissionsSection section = page.Section;

        Assert.IsFalse(section.RecordCommand.CanExecute(null));
        Assert.IsFalse(section.EditCommand.CanExecute(null));
        Assert.IsFalse(section.DeleteCommand.CanExecute(null));
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, section.WhyNoWrite);
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, section.ReadOnlyLine);
        Assert.AreEqual(page.Frame.WhyReadOnly, section.WhyNoWrite);

        section.RecordCommand.Execute(null);
        page.Questions.DeleteAnswers.Enqueue(true);
        await section.DeleteCommand.ExecuteAsync(null);
        Assert.IsNull(section.Editor);
        Assert.HasCount(1, page.Working.Submissions);
        Assert.IsEmpty(page.Questions.DeleteQuestions);

        Assert.IsTrue(section.OpenPortalCommand.CanExecute(null));
        await section.OpenPortalCommand.ExecuteAsync(null);
        Assert.AreEqual(new Uri(LancetPortal), page.Questions.Opened.Single());
    }

    // While library work runs, writing waits: the controls are off with the
    // busy line, and Save stops silently with no editor opened.
    [TestMethod]
    public async Task WhileLibraryWorkRunsNothingWrites()
    {
        Manuscript paper = Paper(PaperStage.Draft, Lancet);
        paper.Submissions.Add(Submission(FirstId, Lancet, new DateTime(2026, 3, 2)));
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        page.ChooseStage(PaperStage.UnderReview);

        page.Session.SetWorking(true);

        Assert.IsFalse(page.Section.RecordCommand.CanExecute(null));
        Assert.IsFalse(page.Section.EditCommand.CanExecute(null));
        Assert.AreEqual(LibrarySaveReport.SavingText, page.Section.WhyNoWrite);
        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.IsNull(page.Section.Editor);

        page.Session.SetWorking(false);
        Assert.IsTrue(page.Section.RecordCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, page.Section.WhyNoWrite);
    }

    // A Yes that comes while a save writes the record is refused by the
    // working copy's edit door: nothing is removed, and the save writes the
    // record as it was.
    [TestMethod]
    public async Task AYesWhileASaveWritesIsRefusedAndChangesNothing()
    {
        Manuscript paper = Paper(PaperStage.Submitted);
        paper.Submissions.Add(Submission(FirstId, Lancet, new DateTime(2026, 3, 2)));
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        Task<bool>? saving = null;
        page.Questions.WhileAsking = () =>
        {
            page.Overview.TitleText.Text = "A Study Renamed Meanwhile";
            page.Store.HoldNextSave = true;
            saving = page.Frame.SaveAsync();
            return Task.CompletedTask;
        };
        page.Questions.DeleteAnswers.Enqueue(true);

        await page.Section.DeleteCommand.ExecuteAsync(null);

        Assert.HasCount(1, page.Working.Submissions, "The delete went through while the save wrote.");
        page.Store.Release();
        Assert.IsTrue(await saving!);
        Assert.HasCount(1, page.Saved.Submissions);
        Assert.AreEqual("A Study Renamed Meanwhile", page.Saved.Title);
    }

    // Open Portal: the selected submission's portal; the line under the
    // header says when the system did not open it.
    [TestMethod]
    public async Task OpenPortalSaysWhenItCouldNotOpen()
    {
        Manuscript paper = Paper(PaperStage.Submitted);
        JournalSubmission submission = Submission(FirstId, Lancet, new DateTime(2026, 3, 2));
        submission.PortalUrl = LancetPortal;
        paper.Submissions.Add(submission);
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        page.Questions.OpenAnswer = false;

        await page.Section.OpenPortalCommand.ExecuteAsync(null);

        Assert.AreEqual("The publisher portal could not be opened.", page.Section.PortalMessage);
        Assert.AreEqual(new Uri(LancetPortal), page.Questions.Opened.Single());
    }

    // The revision deadline beside the latest submission's dates, in today's
    // texts; Edit... changes the latest decision's deadline in the working
    // copy, stamped, and the manuscript follows it.
    [TestMethod]
    public async Task TheRevisionDeadlineIsEditedInPlace()
    {
        Manuscript paper = Paper(PaperStage.Revision, Lancet);
        paper.StageEnteredDate = new DateTime(2026, 4, 1);
        JournalSubmission submission = Submission(FirstId, Lancet, new DateTime(2026, 3, 2));
        submission.Decisions.Add(new EditorialDecisionEvent { Id = DecisionId, Decision = EditorialDecision.MajorRevision, DecisionDate = new DateTime(2026, 4, 1), RevisionDeadline = new DateTime(2026, 6, 1) });
        paper.Submissions.Add(submission);
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        SubmissionsSection section = page.Section;

        Assert.IsTrue(section.ShowsDeadline);
        Assert.AreEqual("June 1, 2026", section.DeadlineText);
        Assert.AreEqual("Edit...", section.DeadlineButtonText);
        Assert.IsTrue(section.EditDeadlineCommand.CanExecute(null));

        section.EditDeadlineCommand.Execute(null);
        DeadlineEditor editor = section.Deadline ?? throw new AssertFailedException("The deadline editor did not open.");
        Assert.IsTrue(editor.IsSet);
        Assert.AreEqual(new DateTime(2026, 6, 1), editor.Date);
        editor.Date = new DateTime(2026, 7, 15);
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        editor.SaveCommand.Execute(null);

        EditorialDecisionEvent decision = page.Working.Submissions.Single().Decisions.Single();
        Assert.AreEqual(new DateTime(2026, 7, 15), decision.RevisionDeadline);
        Assert.IsNotNull(decision.LastModifiedAtUtc);
        Assert.AreEqual(new DateTime(2026, 7, 15), page.Working.RevisionDeadline);
        Assert.AreEqual("July 15, 2026", section.DeadlineText);
        Assert.IsNull(section.Deadline);
        Assert.AreEqual("July 15, 2026", page.Overview.RevisionDeadlineText);

        section.EditDeadlineCommand.Execute(null);
        section.Deadline!.IsSet = false;
        section.Deadline.SaveCommand.Execute(null);
        Assert.IsNull(page.Working.Submissions.Single().Decisions.Single().RevisionDeadline);
        Assert.AreEqual("Not set", section.DeadlineText);
        Assert.AreEqual("Set / Edit...", section.DeadlineButtonText);
    }

    // While the deadline editor is open, as today's modal window was, the
    // list and Record, Edit and Delete are off: none of them can drop a
    // deadline typed and not kept yet. Its Cancel turns them on again.
    [TestMethod]
    public async Task TheDeadlineEditorKeepsTheOtherEditorsOff()
    {
        Manuscript paper = Paper(PaperStage.Revision, Lancet);
        paper.StageEnteredDate = new DateTime(2026, 4, 1);
        JournalSubmission submission = Submission(FirstId, Lancet, new DateTime(2026, 3, 2));
        submission.Decisions.Add(new EditorialDecisionEvent { Id = DecisionId, Decision = EditorialDecision.MajorRevision, DecisionDate = new DateTime(2026, 4, 1), RevisionDeadline = new DateTime(2026, 6, 1) });
        paper.Submissions.Add(submission);
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        SubmissionsSection section = page.Section;

        section.EditDeadlineCommand.Execute(null);
        DeadlineEditor editor = section.Deadline ?? throw new AssertFailedException("The deadline editor did not open.");
        editor.Date = new DateTime(2026, 7, 15);

        Assert.IsFalse(section.IsListEnabled, "The list can change while the deadline editor is open.");
        Assert.IsFalse(section.RecordCommand.CanExecute(null), "Record is on while the deadline editor is open.");
        Assert.IsFalse(section.EditCommand.CanExecute(null), "Edit is on while the deadline editor is open.");
        Assert.IsFalse(section.DeleteCommand.CanExecute(null), "Delete is on while the deadline editor is open.");
        section.RecordCommand.Execute(null);
        section.EditCommand.Execute(null);
        Assert.IsNull(section.Editor, "An editor opened over the deadline editor.");
        Assert.AreSame(editor, section.Deadline, "The typed deadline was dropped.");
        Assert.IsTrue(editor.HasInput);

        editor.CancelCommand.Execute(null);
        Assert.IsTrue(section.IsListEnabled);
        Assert.IsTrue(section.RecordCommand.CanExecute(null));
        Assert.AreEqual(new DateTime(2026, 6, 1), page.Working.Submissions.Single().Decisions.Single().RevisionDeadline);
    }

    // A stage chosen again while Record and Save is open is the one saved:
    // the button holds the stage the person holds then.
    [TestMethod]
    public async Task RecordAndSaveSavesTheStageHeldWhenItIsPressed()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(PaperStage.Draft, Lancet), Library());
        page.ChooseStage(PaperStage.UnderReview);
        Assert.IsFalse(await page.Frame.SaveAsync());
        SubmissionEditor editor = page.Section.Editor ?? throw new AssertFailedException("The new submission did not open.");

        page.ChooseStage(PaperStage.Submitted);
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.AreEqual(1, page.Store.Saves, "Record and Save did not save once.");
        Assert.AreEqual(PaperStage.Submitted, page.Saved.CurrentStage, "The stage Save first stopped on was saved over the one held.");
        Assert.HasCount(1, page.Saved.Submissions);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // Off the Revision stage, today's line and Set / Edit... off; on it with
    // no decision yet, Set / Edit... opens a new decision in the Editorial
    // History, as today's opened Add Decision (EditManuscriptForm.vb:2564-2586).
    [TestMethod]
    public async Task TheDeadlineButtonOpensAddDecisionWithoutADecision()
    {
        Manuscript paper = Paper(PaperStage.Submitted, Lancet);
        paper.Submissions.Add(Submission(FirstId, Lancet, new DateTime(2026, 3, 2)));
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);

        Assert.AreEqual("Available when stage is Revision", page.Section.DeadlineText);
        Assert.AreEqual("Set / Edit...", page.Section.DeadlineButtonText);
        Assert.IsFalse(page.Section.EditDeadlineCommand.CanExecute(null));

        page.ChooseStage(PaperStage.Revision);
        Assert.AreEqual("Not set", page.Section.DeadlineText);
        Assert.AreEqual(string.Empty, page.Section.DeadlineHint);
        Assert.IsTrue(page.Section.EditDeadlineCommand.CanExecute(null));

        page.Section.EditDeadlineCommand.Execute(null);
        Assert.IsNull(page.Section.Deadline, "The deadline-only editor opened with no decision to hold the deadline.");
        Assert.AreEqual(ViewModels.ManuscriptPage.Submissions.Decisions.DecisionEditorKind.New, page.Section.Decisions.Editor?.Kind);
        Assert.IsFalse(page.Section.EditDeadlineCommand.CanExecute(null), "Set / Edit... is on while the decision editor is open.");
    }

    private static void Choose(SubmissionsTestPage page, Guid journal)
    {
        var chooser = page.Section.Chooser;
        chooser.OpenCommand.Execute(null);
        chooser.SelectedMatch = chooser.Matches.Single(match => match.Id == journal);
        chooser.ChooseCommand.Execute(null);
    }

    private static Manuscript Paper(PaperStage stage, string journal = Lancet) =>
        Papers.Paper("A Study of Submissions", stage, journal: journal);

    private static JournalSubmission Submission(Guid id, string journal, DateTime submitted) => new()
    {
        Id = id,
        JournalName = journal,
        SubmittedDate = submitted,
    };

    private static AuthorLibraryData Library()
    {
        var library = new AuthorLibraryData();
        library.Journals.Add(new JournalRecord { Id = LancetId, Name = Lancet, SubmissionPortalUrl = LancetPortal });
        library.Journals.Add(new JournalRecord { Id = NatureId, Name = Nature, SubmissionPortalUrl = NaturePortal });
        return library;
    }
}
