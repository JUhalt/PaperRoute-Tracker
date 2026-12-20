using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Decisions;

// Build 12 (#427, DECISIONS) with no window: the Overview's Revision
// deadline line made editable in place (EditManuscriptForm.vb:2515-2633):
// Set / Edit... off unless the stage shown is Revision; with no submission,
// today's message under it; else the latest decision, or a new one, in the
// decision editor under the line, kept in the working copy and written by
// the page's Save. Nothing touches a disk.
[TestClass]
public sealed class RevisionDeadlineEditingTests : StorageCheckedTests
{
    private const string Lancet = "Journal of Careful Tests";

    private static readonly Guid SubmissionId = Guid.Parse("d5e00000-0000-4000-8000-000000000011");
    private static readonly Guid DecisionId = Guid.Parse("d5e00000-0000-4000-8000-000000000021");

    private static DateTime Today => CoreClock.Now.Date;

    // On the Revision stage with a decision and no deadline: Set / Edit...
    // opens that decision; Save Changes sets its deadline; the line and the
    // button follow; the page's Save writes it.
    [TestMethod]
    public async Task SetEditSetsTheLatestDecisionsDeadline()
    {
        Manuscript paper = Paper(PaperStage.Revision, withDecision: true);
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper);
        RevisionDeadlineEditing deadline = page.Overview.RevisionDeadline;

        Assert.AreEqual("Not set", page.Overview.RevisionDeadlineText);
        Assert.AreEqual("Set / Edit...", deadline.ButtonText);
        Assert.IsTrue(deadline.ShowsButton);
        Assert.IsTrue(deadline.OpenCommand.CanExecute(null));

        deadline.OpenCommand.Execute(null);
        DecisionEditor editor = deadline.Editor ?? throw new AssertFailedException("Set / Edit... opened nothing.");
        Assert.AreEqual(DecisionEditorKind.Edit, editor.Kind);
        Assert.AreEqual(DecisionId, editor.DecisionId);
        Assert.IsFalse(deadline.ShowsButton);
        Assert.AreEqual("Manuscript." + RevisionDeadlineEditing.EditorField, editor.SaveAutomationId);

        editor.IsDeadlineSet = true;
        editor.DeadlineDate = new DateTime(2026, 9, 30);
        Assert.IsTrue(page.Frame.HasUnsavedWork, "Typed values are not pending.");
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.IsNull(deadline.Editor);
        Assert.AreEqual(new DateTime(2026, 9, 30).ToString("MMMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture), page.Overview.RevisionDeadlineText);
        Assert.AreEqual("Edit...", deadline.ButtonText);
        Assert.AreEqual(0, page.Store.Writes);
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(new DateTime(2026, 9, 30), page.Saved.Submissions.Single().Decisions.Single().RevisionDeadline);
    }

    // Off the Revision stage, Set / Edit... is off; with no submission it
    // says so in today's words; Cancel and Discard keep nothing.
    [TestMethod]
    public async Task SetEditIsOffTheRevisionStageAndNeedsASubmission()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Papers.Paper("A Study of Deadlines", PaperStage.Draft, journal: Lancet));
        RevisionDeadlineEditing deadline = page.Overview.RevisionDeadline;
        Assert.IsFalse(deadline.OpenCommand.CanExecute(null));
        Assert.AreEqual("Available when stage is Revision", page.Overview.RevisionDeadlineText);

        page.ChooseStage(PaperStage.Revision);
        Assert.IsTrue(deadline.OpenCommand.CanExecute(null));
        deadline.OpenCommand.Execute(null);

        Assert.IsNull(deadline.Editor);
        Assert.AreEqual(
            "Revision deadlines belong to an editorial decision." + Environment.NewLine + Environment.NewLine +
            "Add the journal submission first, then use Revision deadline > Set / Edit to record the decision and its deadline.",
            deadline.Notice);
        page.ChooseStage(PaperStage.Draft);
        Assert.IsFalse(deadline.HasNotice, "The notice stayed off the Revision stage.");
    }

    // With a submission and no decision: a new decision with Add Decision;
    // Cancel keeps nothing; Discard drops one kept.
    [TestMethod]
    public async Task WithNoDecisionSetEditAddsOne()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(PaperStage.UnderReview, withDecision: false));
        RevisionDeadlineEditing deadline = page.Overview.RevisionDeadline;
        page.ChooseStage(PaperStage.Revision);

        deadline.OpenCommand.Execute(null);
        DecisionEditor editor = deadline.Editor!;
        Assert.AreEqual(DecisionEditorKind.New, editor.Kind);
        Assert.AreEqual("Add Decision", editor.SaveText);
        editor.CancelCommand.Execute(null);
        Assert.IsNull(deadline.Editor);
        Assert.IsEmpty(page.Working.Submissions.Single().Decisions);

        deadline.OpenCommand.Execute(null);
        editor = deadline.Editor!;
        editor.SelectedChoice = DecisionTexts.Choices.Single(choice => choice.Decision == EditorialDecision.MajorRevision);
        editor.IsDeadlineSet = true;
        await editor.SaveCommand.ExecuteAsync(null);

        EditorialDecisionEvent added = page.Working.Submissions.Single().Decisions.Single();
        Assert.AreEqual(Today.AddDays(30), added.RevisionDeadline, "The deadline is not thirty days ahead.");
        Assert.AreEqual(PaperStage.Revision, page.Working.CurrentStage);

        page.Frame.Discard();
        Assert.IsEmpty(page.Working.Submissions.Single().Decisions, "Discard kept the decision.");
    }

    // A Save with typed values stops and says so under the editor's button.
    [TestMethod]
    public async Task SaveStopsOnTypedValues()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(PaperStage.Revision, withDecision: true));
        RevisionDeadlineEditing deadline = page.Overview.RevisionDeadline;
        deadline.OpenCommand.Execute(null);
        deadline.Editor!.Notes = "Typed.";

        Assert.IsFalse(await page.Frame.SaveAsync());

        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreEqual(RevisionDeadlineEditing.EditorField, page.Frame.Problems.Single().Field);
        Assert.AreEqual("Choose Save Changes to keep these changes, or Cancel.", deadline.Editor.UnfinishedProblem);
    }

    // The Overview's editor and the Submissions section's never stand open
    // together, as today's dialogs were modal: two editors never hold one
    // decision, so keeping one never undoes what was kept in the other, and
    // a Delete there never closes what was typed here.
    [TestMethod]
    public async Task TheOverviewAndTheSubmissionsNeverHoldOneDecisionTogether()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(PaperStage.Revision, withDecision: true));
        RevisionDeadlineEditing deadline = page.Overview.RevisionDeadline;
        DecisionsList decisions = page.Section.Decisions;
        decisions.SelectedRow = decisions.Rows.Single();
        Assert.IsTrue(decisions.EditCommand.CanExecute(null));
        Assert.IsTrue(page.Section.EditDeadlineCommand.CanExecute(null));
        int heardHere = 0;
        decisions.EditCommand.CanExecuteChanged += (_, _) => heardHere++;

        deadline.OpenCommand.Execute(null);
        deadline.Editor!.Notes = "Typed in the Overview.";

        Assert.IsGreaterThan(0, heardHere, "The Editorial History did not hear the Overview's editor open.");
        Assert.IsFalse(decisions.AddCommand.CanExecute(null), "+ Add Decision stayed on.");
        Assert.IsFalse(decisions.EditCommand.CanExecute(null), "Edit Decision stayed on.");
        Assert.IsFalse(decisions.DeleteCommand.CanExecute(null), "Delete Decision stayed on.");
        Assert.IsFalse(page.Section.RecordCommand.CanExecute(null), "Record Submission... stayed on.");
        Assert.IsFalse(page.Section.EditCommand.CanExecute(null), "Edit stayed on.");
        Assert.IsFalse(page.Section.DeleteCommand.CanExecute(null), "Delete stayed on.");
        Assert.IsFalse(page.Section.EditDeadlineCommand.CanExecute(null), "The section's Set / Edit... stayed on.");
        page.Questions.DecisionAnswers.Enqueue(true);
        await decisions.DeleteCommand.ExecuteAsync(null);
        Assert.HasCount(1, page.Working.Submissions.Single().Decisions, "The decision the Overview edits was deleted.");
        Assert.AreEqual("Typed in the Overview.", deadline.Editor?.Notes, "What was typed in the Overview was dropped.");

        deadline.Editor!.CancelCommand.Execute(null);
        Assert.IsTrue(decisions.EditCommand.CanExecute(null));
        Assert.IsTrue(page.Section.EditDeadlineCommand.CanExecute(null));

        int heardThere = 0;
        deadline.OpenCommand.CanExecuteChanged += (_, _) => heardThere++;
        decisions.EditCommand.Execute(null);
        Assert.IsGreaterThan(0, heardThere, "The Overview did not hear the Editorial History's editor open.");
        Assert.IsFalse(deadline.OpenCommand.CanExecute(null), "The Overview's Set / Edit... stayed on.");
        deadline.OpenCommand.Execute(null);
        Assert.IsNull(deadline.Editor);

        decisions.Editor!.CancelCommand.Execute(null);
        Assert.IsTrue(deadline.OpenCommand.CanExecute(null));
    }

    // Today's message for a missing submission went with its box: the line
    // goes once there is a submission.
    [TestMethod]
    public async Task TheSubmissionFirstLineGoesOnceThereIsOne()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Papers.Paper("A Study of Deadlines", PaperStage.Draft, journal: Lancet));
        RevisionDeadlineEditing deadline = page.Overview.RevisionDeadline;
        page.ChooseStage(PaperStage.Revision);
        deadline.OpenCommand.Execute(null);
        Assert.IsTrue(deadline.HasNotice);

        page.Section.RecordCommand.Execute(null);
        page.Section.Editor!.JournalName = Lancet;
        await page.Section.Editor.SaveCommand.ExecuteAsync(null);

        Assert.HasCount(1, page.Working.Submissions);
        Assert.IsFalse(deadline.HasNotice, "The line stayed with a submission recorded.");
    }

    private static Manuscript Paper(PaperStage stage, bool withDecision)
    {
        Manuscript paper = Papers.Paper("A Study of Deadlines", stage, journal: Lancet);
        var submission = new JournalSubmission { Id = SubmissionId, JournalName = Lancet, SubmittedDate = new DateTime(2026, 3, 2) };
        if (withDecision)
        {
            submission.Decisions.Add(new EditorialDecisionEvent { Id = DecisionId, Decision = EditorialDecision.MajorRevision, DecisionDate = Papers.Today });
        }

        paper.Submissions.Add(submission);
        return paper;
    }
}
