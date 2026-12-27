using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Assistant;

// Add from Letter for a decision already recorded (#422, build 7,
// ASSISTLETTERS; target map row 87; 1.0.x's ReviewerResponseMatrixForm.
// AddFromLetter and DecisionLetterForm.vb): the letter from the decision's
// notes, the decision chosen, the comments added together or not at all.
[TestClass]
public sealed class AddFromLetterTests
{
    [TestMethod]
    public void ItIsThereOnlyWithTheAssistantAndOnOnlyWithADecision()
    {
        using (AssistantTestPage off = AssistantTestPage.Open(AssistantTestPage.Paper(AssistantTestPage.Submitted(Decision(1))), isOn: false))
        {
            Assert.IsFalse(off.Responses.IsAddFromLetterShown || off.Responses.AddFromLetterCommand.CanExecute(null));
            off.Do(() => off.Online.Change(gate => gate.CurrentAssistant = FakeOnlineServices.Claude));
            Assert.IsTrue(off.Responses.IsAddFromLetterShown && off.Responses.AddFromLetterCommand.CanExecute(null));
            off.Do(() => off.Online.Change(gate => gate.Blocked[FakeOnlineServices.Claude.ServiceId] = "PaperRoute is working offline."));
            Assert.IsFalse(off.Responses.AddFromLetterCommand.CanExecute(null));
            Assert.AreEqual("PaperRoute is working offline.", off.Responses.AddFromLetterLine);
        }

        using AssistantTestPage none = AssistantTestPage.Open(AssistantTestPage.Paper());
        Assert.IsTrue(none.Responses.IsAddFromLetterShown);
        Assert.IsFalse(none.Responses.AddFromLetterCommand.CanExecute(null), "Add from Letter is on with no decision.");
        Assert.AreEqual(ResponseTexts.NoDecisionHint, none.Responses.Hint);
    }

    [TestMethod]
    public void OneDecisionsNotesAreTheLetterAndItIsChosen()
    {
        EditorialDecisionEvent decision = Decision(1);
        decision.Notes = LetterText.Letter;
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper(AssistantTestPage.Submitted(decision)));
        StageViewModel panel = OpenLetter(page, letter: null);
        Assert.AreEqual(("Add Comments from a Decision Letter", LetterText.Letter), (panel.Texts.Title, Input(panel).Text));
        page.RunToReview(page.Responses.Letter);

        var findings = (LetterFindings)panel.Review!.ExtraPart!;
        Assert.AreEqual((false, true, (Guid?)decision.Id), (findings.ShowsDecision, findings.ChoosesDecision, findings.SelectedDecision?.Id));
        Assert.AreEqual(("Add 3 Comments", "3 comments to add"), (panel.ApplyLabel, panel.SummaryLine));
        page.Do(() => panel.Review.Rows.ToList().ForEach(row => row.IsChecked = false));
        Assert.AreEqual(("Add Comments", false), (panel.ApplyLabel, panel.ApplyCommand.CanExecute(null)), "With nothing checked Add Comments is on.");
        page.Do(() => panel.Review.Rows[2].IsChecked = true);
        Assert.AreEqual("Add 1 Comment", panel.ApplyLabel);
    }

    [TestMethod]
    public void OnlyALetterOfASendableLengthIsSent()
    {
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper(AssistantTestPage.Submitted(Decision(1))));
        ReadDecisionLetterTests.SendsOnlyWhatCanBeSent(page, page.Responses.Letter, OpenLetter(page, letter: null, expected: string.Empty));
    }

    // With two decisions the person says which; what is added is selected
    // under All statuses, waits for Save, and Discard drops it.
    [TestMethod]
    public void TheCheckedCommentsJoinTheDecisionChosen()
    {
        EditorialDecisionEvent first = Decision(1);
        first.Notes = LetterText.Letter;
        EditorialDecisionEvent second = Decision(2);
        JournalSubmission submission = AssistantTestPage.Submitted(first, second);
        submission.ReviewerResponses.Add(ReadDecisionLetterTests.Comment(first.Id, "Reviewer 2", "An older comment."));
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper(submission));
        page.Do(() => page.Responses.SelectedFilter = ResponseTexts.Filters.Single(choice => choice.Status == ReviewerResponseStatus.Addressed));
        StageViewModel panel = OpenLetter(page, LetterText.Letter, expected: string.Empty);
        page.RunToReview(page.Responses.Letter);
        var findings = (LetterFindings)panel.Review!.ExtraPart!;
        Assert.HasCount(2, findings.Decisions);
        Assert.IsNull(findings.SelectedDecision);

        page.Apply(panel);
        Assert.AreEqual(DecisionLetterStage.DecisionNeeded, panel.StatusLine);
        Assert.HasCount(1, page.Submission.ReviewerResponses);

        page.Do(() =>
        {
            findings.SelectedDecision = findings.Decisions[1];
            findings.Round = 3;
            panel.Review.Rows[0].IsChecked = false;
            ((ProposedComment)panel.Review.Rows[1].Detail!).Text = "Report the criteria.";
        });
        bool given = true;
        page.Responses.Letter.Slot!.Closed += (_, _) => given = page.Responses.Letter.GivesTheKeyboardBack;
        page.Apply(panel);
        Assert.IsFalse(panel.IsOpen || given, "The panel stayed, or took the keyboard from the first comment added: " + panel.StatusLine);
        Assert.IsTrue(page.Responses.IsAllStatuses);
        Assert.AreEqual(page.Submission.ReviewerResponses[1].Id, page.Responses.SelectedRow?.Id);
        CollectionAssert.AreEqual(
            new[] { (first.Id, 1, "An older comment."), (second.Id, 3, "Report the criteria."), (second.Id, 3, LetterText.ThirdComment) },
            page.Submission.ReviewerResponses.Select(item => (item.DecisionId, item.RevisionRoundNumber, item.CommentText)).ToArray());
        Assert.HasCount(2, page.Submission.Decisions, "Add from Letter added a decision.");
        Assert.HasCount(1, page.Saved.Submissions[0].ReviewerResponses, "The comments were saved before Save.");

        page.Do(() => page.Frame.Discard());
        Assert.HasCount(1, page.Submission.ReviewerResponses);

        OpenLetter(page, LetterText.Letter);
        panel = page.RunToReview(page.Responses.Letter);
        page.Do(() => ((LetterFindings)panel.Review!.ExtraPart!).SelectedDecision = ((LetterFindings)panel.Review.ExtraPart).Decisions[1]);
        page.Apply(panel);
        Assert.IsTrue(page.Save());
        Assert.HasCount(4, page.Saved.Submissions[0].ReviewerResponses);
        AssistantSuggestion from = page.Saved.Submissions[0].ReviewerResponses[1].CommentSuggestion;
        Assert.AreEqual(("decision-letter", "Claude", "claude-opus-5-5", LetterText.FirstComment), (from.Feature, from.Provider, from.Model, from.SourceText));
    }

    [TestMethod]
    public void ARefusalAddsNothingAndKeepsEveryEdit()
    {
        JournalSubmission submission = AssistantTestPage.Submitted(Decision(1));
        ReviewerResponseItem old = ReadDecisionLetterTests.Comment(submission.Decisions[0].Id, "Reviewer 3", "An older comment.");
        old.RevisionRoundNumber = 0;
        submission.ReviewerResponses.Add(old);
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper(submission));
        StageViewModel panel = OpenLetter(page, LetterText.Letter);
        page.RunToReview(page.Responses.Letter);
        page.Do(() => ((ProposedComment)panel.Review!.Rows[0].Detail!).Text = "Edited.");
        page.Apply(panel);
        Assert.AreEqual((StageStep.Review, "A reviewer response must have a positive revision-round number."), (panel.Step, panel.StatusLine));
        Assert.HasCount(1, page.Submission.ReviewerResponses);
        Assert.AreEqual("Edited.", ((ProposedComment)panel.Review!.Rows[0].Detail!).Text);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // It waits for the comment editor, makes way for it, and follows what
    // was added there meanwhile: the comment is in the matrix now.
    [TestMethod]
    public void ItWaitsForTheCommentEditorAndFollowsTheList()
    {
        using AssistantTestPage page = AssistantTestPage.Open(OpenEditors.Paper());
        StageViewModel panel = OpenLetter(page, LetterText.Letter);
        page.RunToReview(page.Responses.Letter);
        Assert.IsFalse(page.Frame.HasUnsavedWork || page.Frame.Editors.IsAnyOpen);

        page.Press(page.Responses.AddCommand);
        Assert.IsTrue(panel.IsOpen);
        Assert.IsFalse(page.Responses.IsLetterShown, "The panel stands beside the comment editor.");
        Assert.AreEqual(PageEditors.FinishOrCancel(SubmissionsSection.SectionKey), page.Responses.WhyNoAddFromLetter);
        page.Apply(panel);
        Assert.AreEqual(PageEditors.FinishOrCancel(SubmissionsSection.SectionKey), panel.StatusLine);
        ResponseEditor editor = page.Responses.Editor!;
        page.Do(() =>
        {
            editor.ReviewerLabel = "Reviewer 1";
            editor.CommentText = LetterText.SecondComment;
        });
        page.Press(editor.SaveCommand);
        Assert.IsTrue(page.Responses.IsLetterShown);
        Assert.AreEqual(ProposedComment.AlreadyInMatrix, panel.Review!.Rows[1].Status);
    }

    private static EditorialDecisionEvent Decision(int month) =>
        new() { Decision = EditorialDecision.MajorRevision, DecisionDate = new DateTime(2026, 7 + month, 1) };

    private static DecisionLetterInput Input(StageViewModel panel) => ((DecisionLetterStage)panel.Adapter).Input;

    private static StageViewModel OpenLetter(AssistantTestPage page, string? letter, string? expected = null)
    {
        page.Answers(LetterText.Answer);
        page.Press(page.Responses.AddFromLetterCommand);
        StageViewModel panel = AssistantTestPage.PanelOf(page.Responses.Letter);
        Assert.IsTrue(page.Responses.IsLetterShown);
        page.WaitFor(() => panel.StatusLine.Length == 0, "The assistant is not ready: " + panel.StatusLine);
        if (expected is not null)
        {
            Assert.AreEqual(expected, Input(panel).Text);
        }

        if (letter is not null)
        {
            page.Do(() => Input(panel).Text = letter);
        }

        return panel;
    }
}
