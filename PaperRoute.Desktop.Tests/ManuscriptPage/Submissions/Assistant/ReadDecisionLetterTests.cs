using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Assistant;

// Read Decision Letter for a new decision (#422, build 7, ASSISTLETTERS;
// target map row 87; 1.0.x's DecisionLetterForm.vb, AddDecisionForm.UseProposal
// and SubmissionDetailsForm.RecordDecisionFromLetter): what is sent and when,
// the review, the decision step, both kept or neither, and everything typed
// kept until the person drops it.
[TestClass]
public sealed class ReadDecisionLetterTests
{
    [TestMethod]
    public void OffTheAssistantShowsNothingAndRunsNothing()
    {
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper(), isOn: false);
        Assert.IsFalse(page.Decisions.IsReadLetterShown || page.Decisions.HasReadLetterLine);
        Assert.IsFalse(page.Decisions.ReadLetterCommand.CanExecute(null));
        page.Do(() => page.Decisions.ReadLetterCommand.Execute(null));
        Assert.IsFalse(page.Decisions.Letter.IsOpen);

        // Turned on in Settings, it is there at once.
        page.Do(() => page.Online.Change(gate => gate.CurrentAssistant = FakeOnlineServices.Claude));
        Assert.IsTrue(page.Decisions.IsReadLetterShown && page.Decisions.ReadLetterCommand.CanExecute(null));

        // Work offline: there, off, and it says why.
        page.Do(() => page.Online.Change(gate => gate.Blocked[FakeOnlineServices.Claude.ServiceId] = "PaperRoute is working offline."));
        Assert.IsTrue(page.Decisions.IsReadLetterShown);
        Assert.IsFalse(page.Decisions.ReadLetterCommand.CanExecute(null));
        Assert.AreEqual(("PaperRoute is working offline.", "PaperRoute is working offline."), (page.Decisions.WhyNoReadLetter, page.Decisions.ReadLetterLine));
    }

    [TestMethod]
    public void NothingIsSentBeforeSendAndThenOnlyTheLetter()
    {
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper());
        page.Online.AsksBeforeSending.Add(AssistantService.DecisionLetterFeature);
        page.Answers(LetterText.Answer);
        StageViewModel panel = OpenLetter(page, string.Empty);
        Assert.AreEqual("Read Decision Letter", panel.Texts.Title);
        Assert.AreEqual("Read Letter sends only the letter's text to Claude at api.anthropic.com, with PaperRoute's instructions. Nothing else from your library is sent.", panel.Lead);
        Assert.IsFalse(panel.RunCommand.CanExecute(null), "Read Letter is on with nothing pasted.");

        page.Do(() => Input(panel).Text = LetterText.Letter);
        page.Press(panel.RunCommand);
        page.WaitFor(() => panel.Step == StageStep.Consent, "It did not ask before it sends: " + panel.Step);
        Assert.IsEmpty(page.Assistant.Asked);
        Assert.Contains(LetterText.Letter, panel.WhatIsSent);
        Assert.Contains("Claude at api.anthropic.com", panel.StatusLine);

        // Cancel sends nothing and keeps the letter.
        page.Press(panel.CancelBeforeSendingCommand);
        Assert.AreEqual((StageStep.Input, "Nothing was sent.", LetterText.Letter), (panel.Step, panel.StatusLine, Input(panel).Text));
        Assert.IsEmpty(page.Assistant.Asked);

        page.RunToReview(page.Decisions.Letter);
        AssistantRequest sent = page.Assistant.Asked.Single();
        AssistantRequest core = AssistantService.BuildLetterRequest(LetterText.Letter);
        Assert.AreEqual((core.Feature, core.Instructions, core.Content), (sent.Feature, sent.Instructions, sent.Content), "Something else was sent than 1.0.x sends.");
        Assert.IsFalse(sent.Content.Contains("Journal of Examples", StringComparison.Ordinal), "The submission's own record was sent.");
    }

    [TestMethod]
    public void TheReviewShowsWhatTheLetterSaysAndChecksOnlyWhatItHas()
    {
        JournalSubmission submission = AssistantTestPage.Submitted(new EditorialDecisionEvent { Decision = EditorialDecision.MajorRevision, DecisionDate = new DateTime(2026, 8, 1) });
        submission.ReviewerResponses.Add(Comment(submission.Decisions[0].Id, "reviewer 1", "report the  preregistered exclusion criteria in the main text."));
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper(submission));
        StageViewModel panel = Reviewed(page);

        Assert.AreEqual("AI suggestion from Claude (claude-opus-5-5): check each item before adding.", panel.Lead);
        (string, string, bool)[] rows = [.. panel.Review!.Rows.Select(row => (((ProposedComment)row.Detail!).Text, row.Status ?? string.Empty, row.IsChecked))];
        CollectionAssert.AreEqual(
            new[]
            {
                (LetterText.FirstComment, "In the letter", true),
                (LetterText.SecondComment, "Already in the matrix", false),
                (LetterText.ThirdComment, "In the letter", true),
                (LetterText.InventedComment, "Not found in the letter: check it", false),
            },
            rows);
        var findings = (LetterFindings)panel.Review.ExtraPart!;
        Assert.AreEqual(("Decision: Major revision", true, false), (findings.Decision, findings.ShowsDecision, findings.ChoosesDecision));
        Assert.IsFalse(findings.HasLetter, "The letter stands twice beside a comment.");
        Assert.AreEqual(
            string.Join(Environment.NewLine,
                "\u201c" + LetterText.DecisionQuote + "\u201d",
                "Letter date: Sep 15, 2026",
                "Revision deadline: Nov 14, 2026 (60 days after Sep 15, 2026 (the letter's date))",
                "\u201c" + LetterText.DeadlineQuote + "\u201d"),
            findings.Details);
        Assert.AreEqual(("Add Decision & 2 Comments...", "2 comments to add"), (panel.ApplyLabel, panel.SummaryLine));

        // The first comment is selected, with its place in the letter.
        Assert.AreSame(panel.Review.Rows[0], panel.SelectedRow);
        var first = (ProposedComment)panel.SelectedRow!.Detail!;
        Assert.AreEqual(LetterText.FirstComment, first.Letter.Substring(first.SourceStart, first.SourceLength));

        page.Do(() => panel.Review.Rows[2].IsChecked = false);
        Assert.AreEqual("Add Decision & 1 Comment...", panel.ApplyLabel);
        page.Do(() => panel.Review.Rows[0].IsChecked = false);
        Assert.AreEqual(("Add Decision...", "No comments to add", true), (panel.ApplyLabel, panel.SummaryLine, panel.ApplyCommand.CanExecute(null)));
    }

    // The whole way: a comment edited, one unchecked, the decision step
    // filled from the letter and corrected, both added together, and Save.
    [TestMethod]
    public void TheDecisionAndItsCommentsAreAddedTogetherAndSaved()
    {
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper());
        StageViewModel panel = Reviewed(page);
        var comments = panel.Review!.Rows.Select(row => (ProposedComment)row.Detail!).ToList();
        page.Do(() =>
        {
            comments[0].Text = "Report the power analysis.";
            comments[0].Reviewer = " Reviewer   A ";
            comments[1].Row.IsChecked = false;
            ((LetterFindings)panel.Review.ExtraPart!).Round = 2;
        });
        page.Press(panel.ApplyCommand);

        DecisionEditor editor = page.Decisions.Editor ?? throw new AssertFailedException("The decision step did not open: " + panel.StatusLine);
        Assert.AreEqual(StageStep.Applying, panel.Step);
        Assert.IsFalse(page.Decisions.IsLetterShown, "The panel stands beside its decision step.");
        Assert.IsEmpty(page.Submission.Decisions, "The decision was added before Add Decision.");
        Assert.AreEqual((EditorialDecision.MajorRevision, new DateTime(2026, 9, 15), true, new DateTime(2026, 11, 14), LetterText.Letter),
            (editor.SelectedChoice?.Decision, editor.DecisionDate, editor.IsDeadlineSet, editor.DeadlineDate, editor.Notes));
        Assert.AreEqual(
            string.Join(Environment.NewLine,
                "Decision: \u201c" + LetterText.DecisionQuote + "\u201d",
                "Decision date: Sep 15, 2026, the letter's date",
                "Revision deadline: 60 days after Sep 15, 2026 (the letter's date), from \u201c" + LetterText.DeadlineQuote + "\u201d"),
            editor.Banner);

        // The deadline is counted from the decision date, also while it is not set.
        page.Do(() =>
        {
            editor.IsDeadlineSet = false;
            editor.DecisionDate = new DateTime(2026, 9, 20);
            editor.IsDeadlineSet = true;
        });
        Assert.AreEqual(new DateTime(2026, 11, 19), editor.DeadlineDate);
        Assert.Contains("Revision deadline: 60 days after Sep 20, 2026 (the decision date), from", editor.Banner);

        page.Press(editor.SaveCommand);
        page.WaitFor(() => !panel.IsOpen, "The panel stayed: " + panel.StatusLine);
        Assert.IsNull(page.Decisions.Editor);
        Assert.IsEmpty(page.Saved.Submissions[0].Decisions, "The decision was saved before Save.");
        EditorialDecisionEvent added = page.Submission.Decisions.Single();
        Assert.AreEqual((EditorialDecision.MajorRevision, new DateTime(2026, 9, 20), (DateTime?)new DateTime(2026, 11, 19)), (added.Decision, added.DecisionDate, added.RevisionDeadline));
        Assert.AreEqual((AssistantService.DecisionLetterFeature, "Claude", LetterText.DecisionQuote + Environment.NewLine + LetterText.DeadlineQuote), (added.Suggestion.Feature, added.Suggestion.Provider, added.Suggestion.SourceText));
        Assert.AreEqual(added.Id, page.Decisions.SelectedRow?.Id);
        Assert.AreEqual(SubmissionsSection.ResponsesTab, page.Section.DetailTab);
        Assert.AreEqual(page.Submission.ReviewerResponses[0].Id, page.Responses.SelectedRow?.Id);

        Assert.IsTrue(page.Save());
        JournalSubmission saved = page.Saved.Submissions[0];
        CollectionAssert.AreEqual(
            new[]
            {
                (saved.Decisions[0].Id, 2, "Reviewer A", "Report the power analysis.", ReviewerResponseStatus.Unresolved, LetterText.FirstComment),
                (saved.Decisions[0].Id, 2, "Reviewer 2", LetterText.ThirdComment, ReviewerResponseStatus.Unresolved, LetterText.ThirdComment),
            },
            saved.ReviewerResponses.Select(item => (item.DecisionId, item.RevisionRoundNumber, item.ReviewerLabel, item.CommentText, item.Status, item.CommentSuggestion.SourceText)).ToArray());
    }

    // Cancel in the decision step goes back to the letter's proposals, as
    // they were edited; the next Add Decision... starts from them again.
    [TestMethod]
    public void CancelInTheDecisionStepGoesBackWithEveryEdit()
    {
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper());
        StageViewModel panel = Reviewed(page);
        page.Do(() => ((ProposedComment)panel.Review!.Rows[0].Detail!).Text = "Edited.");
        page.Press(panel.ApplyCommand);
        int asked = 0;
        page.Decisions.Letter.PanelFocusRequested += (_, _) => asked++;
        page.Press(page.Decisions.Editor!.CancelCommand);
        page.WaitFor(() => panel.Step == StageStep.Review, "Cancel did not come back to the review.");

        Assert.AreEqual((DecisionsList.NotAdded, true, 1), (panel.StatusLine, page.Decisions.IsLetterShown, asked));
        Assert.AreEqual("Edited.", ((ProposedComment)panel.Review!.Rows[0].Detail!).Text);
        Assert.IsEmpty(page.Submission.Decisions);
        Assert.IsFalse(page.Frame.HasUnsavedWork);

        page.Press(panel.ApplyCommand);
        Assert.AreEqual(LetterText.Letter, page.Decisions.Editor!.Notes);
    }

    // The core refuses a comment: neither it nor the decision is added, its
    // words show over the proposals, and the decision step is as it was left.
    [TestMethod]
    public void ARefusedCommentAddsNoDecisionEither()
    {
        JournalSubmission submission = AssistantTestPage.Submitted(new EditorialDecisionEvent { Decision = EditorialDecision.MajorRevision, DecisionDate = new DateTime(2026, 8, 1) });
        ReviewerResponseItem old = Comment(submission.Decisions[0].Id, "Reviewer 3", "An older comment.");
        old.RevisionRoundNumber = 0;
        submission.ReviewerResponses.Add(old);
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper(submission));
        StageViewModel panel = Reviewed(page);
        page.Press(panel.ApplyCommand);
        page.Do(() => page.Decisions.Editor!.Notes = "My own notes.");
        page.Press(page.Decisions.Editor!.SaveCommand);
        page.WaitFor(() => panel.Step == StageStep.Review, "The refusal did not come back to the review.");

        Assert.AreEqual("A reviewer response must have a positive revision-round number.", panel.StatusLine);
        Assert.HasCount(1, page.Submission.Decisions);
        Assert.HasCount(1, page.Submission.ReviewerResponses);
        Assert.IsNull(page.Decisions.Editor);

        page.Press(panel.ApplyCommand);
        Assert.AreEqual("My own notes.", page.Decisions.Editor!.Notes, "What was typed in the decision step is lost.");

        // With no comment, the decision alone goes in.
        page.Press(page.Decisions.Editor.CancelCommand);
        page.WaitFor(() => panel.Step == StageStep.Review, "Cancel did not come back to the review.");
        page.Do(() => panel.Review!.Rows.ToList().ForEach(row => row.IsChecked = false));
        page.Press(panel.ApplyCommand);
        page.Press(page.Decisions.Editor.SaveCommand);
        page.WaitFor(() => !panel.IsOpen, "The panel stayed: " + panel.StatusLine);
        Assert.HasCount(2, page.Submission.Decisions);
        Assert.HasCount(1, page.Submission.ReviewerResponses);
        Assert.AreEqual(SubmissionsSection.DecisionsTab, page.Section.DetailTab, "With no comments the Reviewer Responses tab opened.");
    }

    [TestMethod]
    public void AddStopsOnACommentWithNoReviewerOrNoText()
    {
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper());
        StageViewModel panel = Reviewed(page);
        var second = (ProposedComment)panel.Review!.Rows[1].Detail!;
        page.Do(() => second.Reviewer = " ");
        page.Apply(panel);
        Assert.AreEqual((DecisionLetterStage.ReviewerNeeded, second.Row), (panel.StatusLine, panel.SelectedRow));
        page.Do(() =>
        {
            second.Reviewer = "Reviewer 1";
            second.Text = " ";
        });
        page.Apply(panel);
        Assert.AreEqual((DecisionLetterStage.TextNeeded, second.Row), (panel.StatusLine, panel.SelectedRow));
        Assert.IsNull(page.Decisions.Editor);
        Assert.IsEmpty(page.Submission.Decisions);
    }

    // A letter that says little: the decision is left to choose, the date is
    // today's, no deadline; Add Decision asks for the decision first.
    [TestMethod]
    public void ALetterWithNoDecisionLeavesItToThePerson()
    {
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper());
        StageViewModel panel = OpenLetter(page, LetterText.Letter);
        page.Answers(LetterText.NothingFound);
        page.RunToReview(page.Decisions.Letter);
        Assert.AreEqual(("No reviewer comments were found in the letter.", "Add Decision..."), (panel.StatusLine, panel.ApplyLabel));
        var findings = (LetterFindings)panel.Review!.ExtraPart!;
        Assert.AreEqual(("Decision: not stated plainly; choose it in the next step", true, LetterText.Letter), (findings.Decision, findings.HasOrigin, findings.Letter));

        page.Press(panel.ApplyCommand);
        DecisionEditor editor = page.Decisions.Editor!;
        Assert.IsNull(editor.SelectedChoice);
        Assert.AreEqual((new DateTime(2026, 10, 1), false), (editor.DecisionDate, editor.IsDeadlineSet));
        Assert.Contains("Decision: not stated plainly in the letter. Choose it below.", editor.Banner);
        page.Do(() => editor.SaveCommand.Execute(null));
        Assert.IsTrue(editor.HasCheckText, "Add Decision did not ask for the decision.");
        Assert.IsEmpty(page.Submission.Decisions);
    }

    [TestMethod]
    public void AStopAndAFailureKeepTheLetter()
    {
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper());
        StageViewModel panel = OpenLetter(page, LetterText.Letter);
        page.Assistant.Answer = async cancel =>
        {
            await Task.Delay(Timeout.Infinite, cancel);
            return new AssistantReply();
        };
        page.Press(panel.RunCommand);
        page.WaitFor(() => page.Assistant.Asked.Count == 1 && panel.StatusLine.Length > 0, "Nothing was asked.");
        Assert.AreEqual("Reading the letter with Claude at api.anthropic.com...", panel.StatusLine);
        page.Press(panel.StopCommand);
        page.WaitFor(() => panel.Step == StageStep.Input, "Stop did not come back to the letter.");
        Assert.AreEqual(("Stopped. Nothing was changed.", LetterText.Letter), (panel.StatusLine, Input(panel).Text));

        page.Assistant.Answer = _ => Task.FromException<AssistantReply>(new InvalidOperationException("no answer"));
        page.Press(panel.RunCommand);
        page.WaitFor(() => panel.Step == StageStep.Input && panel.StatusLine.Contains("no answer", StringComparison.Ordinal), "The failure does not show: " + panel.StatusLine);
        Assert.AreEqual(LetterText.Letter, Input(panel).Text);

        // Read Again after a review goes back to the letter too.
        page.Answers(LetterText.Answer);
        page.RunToReview(page.Decisions.Letter);
        page.Press(panel.BackCommand);
        Assert.AreEqual((StageStep.Input, LetterText.Letter), (panel.Step, Input(panel).Text));
    }

    // Changing a list, it waits while an editor of the page is open, and so
    // does its Add Decision...; the panel itself holds nothing of the page's:
    // no unsaved work, no leave question, and Save and Discard leave it.
    [TestMethod]
    public void ItWaitsForAnOpenEditorAndIsNoUnsavedWork()
    {
        using AssistantTestPage page = AssistantTestPage.Open(OpenEditors.Paper());
        string waits = PageEditors.FinishOrCancel(SubmissionsSection.SectionKey);
        Action cancel = null!;
        page.Do(() => cancel = OpenEditors.Type(page.Frame, "correspondence item"));
        Assert.IsFalse(page.Decisions.ReadLetterCommand.CanExecute(null));
        Assert.AreEqual((waits, string.Empty), (page.Decisions.WhyNoReadLetter, page.Decisions.ReadLetterLine));
        page.Do(cancel);

        StageViewModel panel = Reviewed(page);
        Assert.IsFalse(page.Frame.HasUnsavedWork || page.Frame.Editors.IsAnyOpen);
        page.Do(() => cancel = OpenEditors.Type(page.Frame, "correspondence item"));
        page.Apply(panel);
        Assert.AreEqual(waits, panel.StatusLine);
        Assert.IsNull(page.Decisions.Editor);
        page.Do(cancel);

        // The decision step is an editor of the page: Save stops on it.
        page.Press(panel.ApplyCommand);
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        Assert.IsFalse(page.Save());
        Assert.AreEqual(LetterText.Letter, page.Decisions.Editor!.Notes);

        // Discard drops the step, and keeps what was read.
        page.Do(() => page.Frame.Discard());
        page.WaitFor(() => panel.Step == StageStep.Review, "The panel waits for a step that is gone.");
        Assert.AreEqual((null, DecisionsList.NotAdded, false), (page.Decisions.Editor, panel.StatusLine, page.Frame.HasUnsavedWork));
    }

    [TestMethod]
    public void DiscardDropsWhatWasAdded()
    {
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper());
        StageViewModel panel = Reviewed(page);
        page.Press(panel.ApplyCommand);
        page.Press(page.Decisions.Editor!.SaveCommand);
        page.WaitFor(() => !panel.IsOpen, "The panel stayed: " + panel.StatusLine);
        Assert.HasCount(3, page.Submission.ReviewerResponses);
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        page.Do(() => page.Frame.Discard());
        Assert.IsEmpty(page.Submission.Decisions);
        Assert.IsEmpty(page.Submission.ReviewerResponses);
        Assert.IsEmpty(page.Saved.Submissions[0].Decisions);
    }

    // The panel belongs to its submission: under another it does not show and
    // its button says so; it goes when the submission is deleted.
    [TestMethod]
    public void ThePanelStaysWithItsSubmission()
    {
        JournalSubmission other = AssistantTestPage.Submitted();
        other.JournalName = "Annals of Samples";
        other.SubmittedDate = new DateTime(2026, 1, 5);
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper(AssistantTestPage.Submitted(), other));
        Guid mine = page.Section.SelectedRow!.Id;
        StageViewModel panel = Reviewed(page);
        page.Do(() => page.Section.SelectedRow = page.Section.Rows.First(row => row.Id != mine));
        Assert.IsTrue(panel.IsOpen);
        Assert.IsFalse(page.Decisions.IsLetterShown || page.Decisions.ReadLetterCommand.CanExecute(null));
        Assert.AreEqual(DecisionsList.LetterElsewhere, page.Decisions.ReadLetterLine);

        page.Do(() => page.Section.SelectedRow = page.Section.Rows.Single(row => row.Id == mine));
        Assert.IsTrue(page.Decisions.IsLetterShown);
        int asked = 0;
        page.Decisions.Letter.PanelFocusRequested += (_, _) => asked++;
        page.Press(page.Decisions.ReadLetterCommand);
        Assert.AreEqual((1, true), (asked, ReferenceEquals(panel, page.Decisions.Letter.Panel)), "Pressed again, it did not go to its panel.");

        page.Questions.DeleteAnswers.Enqueue(true);
        page.Press(page.Section.DeleteCommand);
        page.WaitFor(() => page.Section.Rows.Count == 1, "The submission was not deleted.");
        Assert.IsFalse(page.Decisions.Letter.IsOpen || panel.IsOpen);
    }

    // A library that cannot be saved, and one whose save is running.
    [TestMethod]
    public void WhereNothingCanBeWrittenItIsOffAndSaysWhy()
    {
        using (AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper(), canSave: false))
        {
            Assert.IsTrue(page.Decisions.IsReadLetterShown);
            Assert.IsFalse(page.Decisions.ReadLetterCommand.CanExecute(null));
            Assert.AreEqual(page.Section.WhyNoWrite, page.Decisions.WhyNoReadLetter);
        }

        using AssistantTestPage busy = AssistantTestPage.Open(AssistantTestPage.Paper());
        StageViewModel panel = Reviewed(busy);
        busy.Do(() => busy.Session.SetWorking(true));
        Assert.IsFalse(busy.Decisions.ReadLetterCommand.CanExecute(null));
        busy.Apply(panel);
        Assert.AreEqual(busy.Section.WhyNoWrite, panel.StatusLine);
        Assert.IsNull(busy.Decisions.Editor);
        busy.Do(() => busy.Session.SetWorking(false));
        busy.Press(panel.ApplyCommand);
        Assert.IsNotNull(busy.Decisions.Editor);
    }

    // The page is left while the letter is read: the run goes on, and the
    // panel is as it was when the page comes back.
    [TestMethod]
    public void AnotherPageLeavesTheRunGoingOn()
    {
        using AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper());
        var answer = new TaskCompletionSource<AssistantReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        page.Assistant.Answer = _ => answer.Task;
        StageViewModel panel = OpenLetter(page, LetterText.Letter);
        page.Press(panel.RunCommand);
        page.WaitFor(() => page.Assistant.Asked.Count == 1, "Nothing was asked.");
        Task<bool> left = page.Ui.Enter(() => page.Navigator.GoAsync(PageRequest.ForPage(PageKey.Journals)));
        page.WaitFor(() => left.IsCompleted, "The page was not left.");
        Assert.IsTrue(left.Result, "An open panel kept the page.");
        answer.SetResult(new AssistantReply { Text = LetterText.Answer, ProviderName = "Claude", Model = "claude-opus-5-5" });
        page.WaitFor(() => panel.Step == StageStep.Review, "The run stopped with the page.");
        Assert.HasCount(4, panel.Review!.Rows);
    }

    internal static ReviewerResponseItem Comment(Guid decision, string reviewer, string text) =>
        new() { DecisionId = decision, RevisionRoundNumber = 1, ReviewerLabel = reviewer, CommentText = text };

    private static DecisionLetterInput Input(StageViewModel panel) => ((DecisionLetterStage)panel.Adapter).Input;

    private static StageViewModel OpenLetter(AssistantTestPage page, string letter)
    {
        page.Press(page.Decisions.ReadLetterCommand);
        StageViewModel panel = AssistantTestPage.PanelOf(page.Decisions.Letter);
        Assert.IsTrue(page.Decisions.IsLetterShown);
        page.WaitFor(() => panel.StatusLine.Length == 0, "The assistant is not ready: " + panel.StatusLine);
        page.Do(() => Input(panel).Text = letter);
        return panel;
    }

    private static StageViewModel Reviewed(AssistantTestPage page)
    {
        page.Answers(LetterText.Answer);
        OpenLetter(page, LetterText.Letter);
        return page.RunToReview(page.Decisions.Letter);
    }
}
