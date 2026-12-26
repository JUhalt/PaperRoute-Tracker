using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Assistant;

// Suggest a Starting Point in the reviewer comment editor (#422, build 7,
// ASSISTLETTERS; target map row 94; 1.0.x's ReviewerResponseItemForm.
// SuggestStartingPoint and AssistantDraftForm.vb): what is sent, when it
// asks, and what becomes of the response there is.
[TestClass]
public sealed class SuggestStartingPointTests
{
    private const string Feature = "draft-response";
    private const string Draft = "We thank the reviewer.\n\nWe have [describe the change].";
    private const string Started = "Our own start.";

    [TestMethod]
    public void ItIsThereOnlyWithTheAssistantAndNeedsAComment()
    {
        using AssistantTestPage page = Editing(Comment(), isOn: false);
        ResponseEditor editor = page.Responses.Editor!;
        Assert.IsFalse(editor.IsSuggestShown || editor.SuggestStartingPointCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, editor.SuggestNote);
        page.Do(() => page.Online.Change(gate => gate.CurrentAssistant = FakeOnlineServices.Claude));
        Assert.IsTrue(editor.IsSuggestShown && editor.SuggestStartingPointCommand.CanExecute(null));
        Assert.AreEqual("Sends only the reviewer, comment, and planned action to Claude at api.anthropic.com, never your notes or draft.", editor.SuggestNote);

        page.Do(() =>
        {
            editor.TakeFocusWanted();
            editor.CommentText = " ";
            editor.ActionText = string.Empty;
        });
        page.Press(editor.SuggestStartingPointCommand);
        Assert.IsFalse(page.Responses.StartingPoint.IsOpen);
        Assert.AreEqual(("Write the comment first.", (ResponseEditorFocus?)ResponseEditorFocus.Comment), (editor.CommentProblem, editor.TakeFocusWanted()));

        page.Do(() => page.Online.Change(gate => gate.Blocked[FakeOnlineServices.Claude.ServiceId] = "PaperRoute is working offline."));
        Assert.IsFalse(editor.SuggestStartingPointCommand.CanExecute(null));
        Assert.AreEqual(("PaperRoute is working offline.", true), (editor.WhyNoSuggestion, editor.HasWhyNoSuggestion));
        Assert.IsEmpty(page.Assistant.Asked);
    }

    // It asks as it opens, and Before Sending shows the whole of it first:
    // the reviewer, the comment and the action, and nothing else typed there.
    [TestMethod]
    public void NothingIsSentBeforeSendAndOnlyThreeFieldsAre()
    {
        using AssistantTestPage page = Editing(Comment());
        page.Online.AsksBeforeSending.Add(Feature);
        page.Answers(Draft);
        ResponseEditor editor = page.Responses.Editor!;
        StageViewModel panel = Open(page, StageStep.Consent);
        string shown = panel.Asked!.SentText;
        Assert.AreEqual("PaperRoute will send this to Claude at api.anthropic.com, using your Anthropic key:", panel.StatusLine);
        foreach (string part in new[] { "Reviewer: Reviewer 2", "Please report the inclusion criteria.", "Add a table of criteria." })
        {
            Assert.Contains(part, shown);
        }

        foreach (string part in new[] { Started, "Page 7", "A private note.", page.Working.Title })
        {
            Assert.IsFalse(shown.Contains(part, StringComparison.Ordinal), "Sent though it never should be: " + part);
        }

        Assert.IsEmpty(page.Assistant.Asked, "Something was sent before Send.");
        page.Press(panel.CancelBeforeSendingCommand);
        Assert.AreEqual((StageStep.Input, "Nothing was sent.", "Suggest"), (panel.Step, panel.StatusLine, panel.RunLabel));
        Assert.IsEmpty(page.Assistant.Asked);

        // The comment changed meanwhile: what would be sent follows it.
        page.Do(() => editor.CommentText = "Please report the exclusion criteria.");
        Assert.Contains("exclusion criteria", panel.WhatIsSent);
        page.Do(() =>
        {
            editor.CommentText = string.Empty;
            editor.ActionText = string.Empty;
        });
        Assert.IsFalse(panel.RunCommand.CanExecute(null), "An empty comment can be sent.");
        page.Do(() => editor.CommentText = "Please report the exclusion criteria.");
        page.RunToReview(page.Responses.StartingPoint);
        AssistantRequest asked = page.Assistant.Asked.Single();
        Assert.AreEqual((Feature, "Reviewer: Reviewer 2\n\nComment:\nPlease report the exclusion criteria.\n\nPlanned action (from the researcher):\n(none yet)"), (asked.Feature, asked.Content));
        Assert.AreEqual(Started, editor.ResponseText);
    }

    [TestMethod]
    public void AnEmptyResponseTakesItAndSaveKeepsWhereItCameFrom()
    {
        ReviewerResponseItem item = Comment();
        item.ResponseText = string.Empty;
        using AssistantTestPage page = Editing(item);
        page.Answers("```\n" + Draft + "\n```");
        ResponseEditor editor = page.Responses.Editor!;
        StageViewModel panel = Open(page, StageStep.Review);
        var draft = (StartingPointDraft)panel.Review!.ExtraPart!;
        Assert.AreEqual(("Use as Draft", 0, "Cancel"), (panel.ApplyLabel, panel.Review.Actions.Count, panel.CloseLabel));
        Assert.AreEqual("AI suggestion from Claude (claude-opus-5-5): a draft for you to rewrite.", draft.Origin);
        Assert.AreEqual(Own(Draft), draft.Text);
        Assert.AreEqual(string.Empty, editor.ResponseText, "The response changed before the suggestion was used.");
        Assert.IsFalse(page.Frame.HasUnsavedWork, "An open suggestion counts as unsaved work.");

        page.Do(() => draft.Text = "  We thank the reviewer. We added Table 2.  ");
        page.Apply(panel);
        Assert.IsFalse(panel.IsOpen || page.Responses.StartingPoint.GivesTheKeyboardBack);
        Assert.AreEqual("We thank the reviewer. We added Table 2.", editor.ResponseText);
        Assert.AreEqual((ResponseEditorFocus.Response, 0), (editor.TakeFocusWanted()!.Value, editor.ResponseCaret));
        Assert.Contains("Claude", editor.ResponseOrigin);
        Assert.IsTrue(editor.HasInput);
        Assert.AreEqual(string.Empty, page.Submission.ReviewerResponses[0].ResponseText, "The comment changed before Save Comment.");

        page.Press(editor.SaveCommand);
        Assert.AreEqual(string.Empty, page.Saved.Submissions[0].ReviewerResponses[0].ResponseText);
        Assert.IsTrue(page.Save());
        ReviewerResponseItem saved = page.Saved.Submissions[0].ReviewerResponses[0];
        Assert.AreEqual("We thank the reviewer. We added Table 2.", saved.ResponseText);
        Assert.AreEqual((Feature, "Claude", "claude-opus-5-5", item.CommentText, LetterText.Now.UtcDateTime), (saved.ResponseSuggestion.Feature, saved.ResponseSuggestion.Provider, saved.ResponseSuggestion.Model, saved.ResponseSuggestion.SourceText, saved.ResponseSuggestion.SuggestedUtc));

        // Rewritten, it still says where it began, with the assistant off too.
        page.Do(() => page.Online.Change(gate => gate.CurrentAssistant = null));
        page.Press(page.Responses.EditCommand);
        editor = page.Responses.Editor!;
        page.Do(() => editor.ResponseText = "We added Table 2.");
        Assert.Contains("Claude", editor.ResponseOrigin);
        page.Press(editor.SaveCommand);
        Assert.IsTrue(page.Save());
        saved = page.Saved.Submissions[0].ReviewerResponses[0];
        Assert.AreEqual(("We added Table 2.", Feature, item.CommentText), (saved.ResponseText, saved.ResponseSuggestion?.Feature, saved.ResponseSuggestion?.SourceText), "The rewritten response lost where it began.");

        // An emptied response keeps no trace of it.
        page.Press(page.Responses.EditCommand);
        editor = page.Responses.Editor!;
        Assert.IsTrue(editor.HasResponseOrigin);
        page.Do(() => editor.ResponseText = string.Empty);
        Assert.IsFalse(editor.HasResponseOrigin);
        page.Press(editor.SaveCommand);
        Assert.IsNull(page.Submission.ReviewerResponses[0].ResponseSuggestion);

        // Discard brings back what was saved.
        page.Do(() => page.Frame.Discard());
        Assert.AreEqual("We added Table 2.", page.Submission.ReviewerResponses[0].ResponseText);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AResponseThereIsReplacedOnlyWhenThePersonChoosesIt(bool below)
    {
        using AssistantTestPage page = Editing(Comment());
        page.Answers(Draft);
        ResponseEditor editor = page.Responses.Editor!;
        StageViewModel panel = Open(page, StageStep.Review);
        Assert.AreEqual(("Replace Draft", "Add Below"), (panel.ApplyLabel, panel.Review!.Actions.Single().Label));
        page.Press(panel.CloseCommand);
        Assert.AreEqual(Started, editor.ResponseText, "Cancel changed the response.");
        Assert.IsFalse(editor.HasInput || editor.HasResponseOrigin);

        panel = Open(page, StageStep.Review);
        if (!below)
        {
            page.Apply(panel);
            Assert.AreEqual((Own(Draft), 0), (editor.ResponseText, editor.ResponseCaret));
            return;
        }

        page.Do(() => _ = panel.PressReviewActionAsync(panel.Review!.Actions[0]));
        page.WaitFor(() => !panel.IsOpen, "Add Below did not close the panel: " + panel.StatusLine);
        string kept = Started + Environment.NewLine + Environment.NewLine;
        Assert.AreEqual((kept + Own(Draft), kept.Length), (editor.ResponseText, editor.ResponseCaret));
    }

    // The field can be typed in while the panel is open: Use as Draft, which
    // never said that it replaces anything, keeps what was typed.
    [TestMethod]
    public void AResponseBegunMeanwhileIsKept()
    {
        ReviewerResponseItem item = Comment();
        item.ResponseText = string.Empty;
        using AssistantTestPage page = Editing(item);
        page.Answers(Draft);
        ResponseEditor editor = page.Responses.Editor!;
        StageViewModel panel = Open(page, StageStep.Review);
        page.Do(() => editor.ResponseText = "Typed meanwhile.");
        page.Apply(panel);
        Assert.AreEqual("Typed meanwhile." + Environment.NewLine + Environment.NewLine + Own(Draft), editor.ResponseText);
    }

    [TestMethod]
    public void AFailureAStopAndAnEmptySuggestionChangeNothing()
    {
        using AssistantTestPage page = Editing(Comment());
        ResponseEditor editor = page.Responses.Editor!;
        page.Assistant.Answer = _ => throw new AssistantException("Claude is busy.");
        StageViewModel panel = Open(page, StageStep.Running);
        page.WaitFor(() => panel.Step == StageStep.Input, "The failure did not end the run.");
        Assert.AreEqual((FakeOnlineServices.WordsPrefix + "Claude is busy.", "Try Again"), (panel.StatusLine, panel.RunLabel));
        page.Answers("  ");
        page.Press(panel.RunCommand);
        page.WaitFor(() => panel.Step == StageStep.Input && panel.StatusLine.Contains("empty", StringComparison.Ordinal), "An empty answer was not refused: " + panel.StatusLine);
        Assert.AreEqual(FakeOnlineServices.WordsPrefix + "The answer was empty. Nothing was changed.", panel.StatusLine);

        page.Assistant.Answer = async stop =>
        {
            await Task.Delay(Timeout.Infinite, stop);
            return new AssistantReply();
        };
        page.Press(panel.RunCommand);
        page.WaitFor(() => panel.Step == StageStep.Running && page.Assistant.Asked.Count == 3, "The run did not start.");
        page.WaitFor(() => panel.StatusLine == "Asking Claude at api.anthropic.com for a starting point...", panel.StatusLine);
        page.Press(panel.StopCommand);
        Assert.AreEqual("Stopped. Nothing was changed.", panel.StatusLine);

        page.Assistant.Answer = _ => Task.FromResult(new AssistantReply { Text = "We thank", Truncated = true });
        page.RunToReview(page.Responses.StartingPoint);
        Assert.AreEqual("The answer was cut short.", panel.StatusLine);
        var draft = (StartingPointDraft)panel.Review!.ExtraPart!;
        page.Do(() => draft.Text = " \n ");
        page.Apply(panel);
        Assert.AreEqual((StageStep.Review, StartingPointStage.TextNeeded, " \n "), (panel.Step, panel.StatusLine, draft.Text));
        page.Press(panel.BackCommand);
        Assert.AreEqual("Try Again", panel.RunLabel);
        Assert.AreEqual(Started, editor.ResponseText);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // The panel goes with the comment's editor, so words the person wrote in
    // the suggestion are the editor's typed values until they are used or
    // the panel is closed: nothing that closes the editor drops them unasked.
    [TestMethod]
    public void ASuggestionRewrittenIsNotLostWithItsEditor()
    {
        using AssistantTestPage page = Editing(Comment());
        page.Answers(Draft);
        ResponseEditor editor = page.Responses.Editor!;
        StageViewModel panel = Open(page, StageStep.Review);
        var draft = (StartingPointDraft)panel.Review!.ExtraPart!;
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        page.Do(() => draft.Text = "My own words.");
        Assert.IsTrue(page.Frame.HasUnsavedWork, "Leaving the page would not ask.");

        Assert.IsFalse(page.Save(), "The page's Save went past the suggestion.");
        Assert.AreEqual((true, "My own words.", true), (panel.IsOpen, draft.Text, editor.HasUnfinishedProblem));

        int asked = 0;
        page.Responses.StartingPoint.PanelFocusRequested += (_, _) => asked++;
        page.Press(editor.SaveCommand);
        Assert.AreSame(editor, page.Responses.Editor, "Save Comment closed the editor over the suggestion.");
        Assert.AreEqual((true, ResponseEditor.SuggestionWaits, 1), (panel.IsOpen, editor.CheckText, asked));

        // Closed by the person, it holds nothing up any more.
        page.Press(panel.CloseCommand);
        Assert.AreEqual((false, string.Empty, false), (editor.HasInput, editor.CheckText, page.Frame.HasUnsavedWork));
        page.Press(editor.SaveCommand);
        Assert.IsNull(page.Responses.Editor);
        Assert.AreEqual(Started, page.Submission.ReviewerResponses[0].ResponseText);
    }

    // Text put back as it came is no change, and another try drops the edit.
    [TestMethod]
    public void ASuggestionAsItCameHoldsNothingUp()
    {
        using AssistantTestPage page = Editing(Comment());
        page.Answers(Draft);
        StageViewModel panel = Open(page, StageStep.Review);
        var draft = (StartingPointDraft)panel.Review!.ExtraPart!;
        page.Do(() => draft.Text = "Changed.");
        page.Do(() => draft.Text = Draft);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        page.Do(() => draft.Text = "Changed.");
        page.Press(panel.BackCommand);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // A suggestion used whose words are the response already: where the reply
    // began is new all the same, and is not dropped with the untouched text.
    [TestMethod]
    public void AUsedSuggestionLikeTheResponseKeepsItsOrigin()
    {
        ReviewerResponseItem item = Comment();
        item.ResponseText = Own(Draft);
        using AssistantTestPage page = Editing(item);
        page.Answers(Draft);
        ResponseEditor editor = page.Responses.Editor!;
        page.Apply(Open(page, StageStep.Review));
        Assert.AreEqual((Own(Draft), true), (editor.ResponseText, editor.HasInput));
        Assert.IsFalse(page.Save(), "The page's Save dropped where the reply began.");
        page.Press(editor.SaveCommand);
        Assert.IsTrue(page.Save());
        Assert.AreEqual(Feature, page.Saved.Submissions[0].ReviewerResponses[0].ResponseSuggestion.Feature);
    }

    // It belongs to the open editor: it goes with it, and never opens in
    // another comment.
    [TestMethod]
    public void ThePanelGoesWithItsEditor()
    {
        using AssistantTestPage page = Editing(Comment());
        page.Answers(Draft);
        StageViewModel panel = Open(page, StageStep.Review);
        page.Press(page.Responses.Editor!.CancelCommand);
        Assert.IsFalse(panel.IsOpen || page.Responses.StartingPoint.IsOpen);
        page.Press(page.Responses.EditCommand);
        Assert.IsFalse(page.Responses.StartingPoint.IsOpen);
        Assert.AreEqual(Started, page.Responses.Editor!.ResponseText);
    }

    private static string Own(string text) => text.Replace("\n", Environment.NewLine, StringComparison.Ordinal);

    private static ReviewerResponseItem Comment() => new()
    {
        ReviewerLabel = "Reviewer 2",
        RevisionRoundNumber = 1,
        CommentText = "Please report the inclusion criteria.",
        ActionText = "Add a table of criteria.",
        ResponseText = Started,
        ManuscriptLocation = "Page 7",
        Notes = "A private note.",
    };

    // The comment of the paper's only decision, open in its editor.
    private static AssistantTestPage Editing(ReviewerResponseItem item, bool isOn = true)
    {
        var decision = new EditorialDecisionEvent { Decision = EditorialDecision.MajorRevision, DecisionDate = new DateTime(2026, 8, 1) };
        item.DecisionId = decision.Id;
        JournalSubmission submission = AssistantTestPage.Submitted(decision);
        submission.ReviewerResponses.Add(item);
        AssistantTestPage page = AssistantTestPage.Open(AssistantTestPage.Paper(submission), isOn: isOn);
        page.Do(() => page.Section.DetailTab = SubmissionsSection.ResponsesTab);
        page.Press(page.Responses.EditCommand);
        return page;
    }

    // Pressed as a person does: the panel opens and asks by itself.
    private static StageViewModel Open(AssistantTestPage page, StageStep until)
    {
        page.Press(page.Responses.Editor!.SuggestStartingPointCommand);
        StageViewModel panel = AssistantTestPage.PanelOf(page.Responses.StartingPoint);
        page.WaitFor(() => panel.Step == until || (until == StageStep.Running && panel.Step == StageStep.Input && panel.StatusLine.Length > 0), $"The panel stayed at {panel.Step}: {panel.StatusLine}");
        return panel;
    }
}
