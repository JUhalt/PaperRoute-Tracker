using System.Net;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.ManuscriptPage.Submissions.Assistant;
using PaperRoute.Desktop.Stage;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Responses;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Assistant;

// The Submissions section's assistant panels in the real window, headless,
// on the example written to the test's own temporary folder (#422, build 7,
// ASSISTLETTERS): by keyboard from each panel's button to the disk, through
// the core's own client and gate over a handler that answers for the service
// (no request leaves the process), with a made-up key in the test's own key
// store. Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class AssistantPanelsViewTests : KeyStoreDoubleTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void ADecisionLetterByKeyboardToTheDisk()
    {
        Store().Save(ProtectedKeyStore.Anthropic, MadeUpKeys.Claude);
        var web = new FakeAssistantServer { Answer = () => FakeAssistantServer.Claude(LetterText.Answer) };
        OnlineAccess.InnerHandlerFactory = () => web;
        Guid paper;
        Guid submission;
        int decisions;
        int comments;
        string said;
        using (DiskLibrarySession session = OpenWith(on: true))
        {
            Manuscript record = ResponsesSurfaces.WithComments(session);
            JournalSubmission latest = ResponsesSurfaces.Latest(record);
            (paper, submission, decisions, comments) = (record.Id, latest.Id, latest.Decisions.Count, latest.ReviewerResponses.Count);
            said = Headless.Run(() =>
            {
                using PageWindow window = Show(session, paper);
                var section = (SubmissionsSection)window.Page.SelectedSection!;
                Button button = window.Part<Button>("ReadLetterButton");
                Assert.IsTrue(button.IsEffectivelyVisible && button.IsEffectivelyEnabled, section.Decisions.WhyNoReadLetter);
                Assert.AreEqual(("Read Decision Letter...", "Read a decision letter with the AI assistant"), (button.Content, AutomationProperties.GetName(button)));
                button.Focus(NavigationMethod.Tab);
                window.Press(Key.Enter);
                Settle();

                StageViewModel model = section.Decisions.Letter.Panel ?? throw new AssertFailedException("The panel did not open.");
                StagePanel panel = window.Part<AssistantPanel>("LetterPanel").Stage;
                Assert.IsTrue(BoardWindow.WaitFor(() => model.StatusLine.Length == 0, StageMachineTests.Limit), model.StatusLine);
                TextBox paste = Shown<TextBox>(panel, "LetterBox");
                Assert.AreSame(paste, window.Focused, $"The keyboard is on {window.Focused}, not in the box to paste in.");
                Assert.AreEqual("Paste the decision letter", AutomationProperties.GetName(paste));
                paste.Text = LetterText.Letter;
                Picture(window, "decisionletter-before");
                Press(window, Shown<Button>(panel, "RunButton"));
                Wait(model, StageStep.Consent);
                string shown = Shown<TextBox>(panel, "ConsentBox").Text!;
                Assert.AreEqual("PaperRoute will send this to Claude at api.anthropic.com, using your Anthropic key:", Shown<TextBlock>(panel, "StageStatus").Text);
                Assert.IsEmpty(web.Requests, "Something was sent before Send.");
                var text = new StringBuilder(Everything(window));
                window.Press(Key.Tab);
                Assert.AreSame(panel.FindControl<Button>("SendButton"), window.Focused);
                window.Press(Key.Enter);
                Wait(model, StageStep.Review);

                (string address, string body, string key) = web.Requests.Single();
                Assert.AreEqual(("POST https://api.anthropic.com/v1/messages", MadeUpKeys.Claude), (address, key));
                AssertSentIsShown(shown, body, LetterText.Letter);
                Assert.IsFalse(body.Contains(record.Title, StringComparison.Ordinal), "The manuscript's title was sent.");

                // The first comment, its words marked in the letter; the
                // second edited under the list.
                Assert.AreSame(model.Review!.Rows[0], (window.Focused as StageUseItem)?.DataContext, $"The keyboard is on {window.Focused}.");
                Assert.AreEqual(LetterText.FirstComment, Shown<TextBox>(panel, "LetterSourceBox").SelectedText);
                window.Press(Key.Down);
                Settle();
                TextBox reviewer = Shown<TextBox>(panel, "LetterReviewerBox");
                reviewer.Focus(NavigationMethod.Tab);
                reviewer.Text = "Reviewer One";
                window.Press(Key.Enter);
                Settle();
                Assert.AreEqual(StageStep.Review, model.Step, "Enter in the reviewer's box added the decision.");
                Assert.AreSame(model.Review.Rows[1], (window.Focused as StageUseItem)?.DataContext, $"Enter left the keyboard on {window.Focused}.");
                TextBox comment = Shown<TextBox>(panel, "LetterCommentBox");
                comment.Focus(NavigationMethod.Tab);
                comment.Text = "Typed by mistake";
                window.Press(Key.Escape);
                Settle();
                Assert.IsTrue(model.IsOpen, "Esc over an edit closed the panel.");
                Assert.AreEqual(LetterText.SecondComment, comment.Text);
                comment.Text = "Report the exclusion criteria.";
                Assert.AreEqual("Selected comment", AutomationProperties.GetName(comment));
                Picture(window, "decisionletter-review");
                text.Append(Everything(window));

                // The decision step, in the panel's place, and back.
                Button apply = Shown<Button>(panel, "ApplyButton");
                Assert.AreEqual("Add Decision & 3 Comments...", apply.Content);
                Press(window, apply);
                Assert.IsFalse(panel.IsEffectivelyVisible, "The panel stands beside its decision step.");
                Assert.AreEqual("DecisionBox", (window.Focused as Control)?.Name, $"The keyboard is on {window.Focused}.");
                TextBox banner = window.Part<TextBox>("DecisionBannerBox");
                Assert.IsTrue(banner.IsEffectivelyVisible);
                Assert.AreEqual("What the decision letter says", AutomationProperties.GetName(banner));
                Picture(window, "decisionletter-decision");
                window.Part<TextBox>("DecisionNotesBox").Focus(NavigationMethod.Tab);
                Press(window, window.Part<Button>("DecisionCancel"));
                Wait(model, StageStep.Review);
                Assert.IsTrue(panel.IsEffectivelyVisible);
                Assert.IsTrue(window.Focused is Control back && panel.IsVisualAncestorOf(back), $"After Cancel the keyboard is on {window.Focused}, not in the panel.");
                Assert.AreEqual("Report the exclusion criteria.", ((ProposedComment)model.Review!.Rows[1].Detail!).Text);

                Press(window, Shown<Button>(panel, "ApplyButton"));
                Press(window, window.Part<Button>("DecisionSave"));
                Assert.IsTrue(BoardWindow.WaitFor(() => !model.IsOpen, StageMachineTests.Limit), model.StatusLine);
                Settle();
                Assert.AreEqual(SubmissionsSection.ResponsesTab, section.DetailTab);
                Assert.AreEqual(section.Responses.SelectedRow, (window.Focused as ListBoxItem)?.DataContext, $"The keyboard is on {window.Focused}, not on the first comment added.");
                Assert.HasCount(decisions, latest.Decisions, "The library changed before Save.");
                Picture(window, "decisionletter-added");

                window.Click(window.Part<Button>("Save"));
                window.WaitForSave();
                Settle();
                return text.Append(Everything(window)).Append(window.Board.Shell.Notice).ToString();
            });
        }

        // The key: not in the window, and in no file as text.
        Assert.IsFalse(said.Contains(MadeUpKeys.Claude, StringComparison.Ordinal), "The key is shown.");
        IReadOnlyList<string> files = FilesHolding(MadeUpKeys.Claude);
        Assert.IsEmpty(files, "A file holds the key as text: " + string.Join(", ", files));

        JournalSubmission saved = ReadBack(paper, submission);
        Assert.HasCount(decisions + 1, saved.Decisions);
        EditorialDecisionEvent added = saved.Decisions[^1];
        Assert.AreEqual((EditorialDecision.MajorRevision, new DateTime(2026, 9, 15), (DateTime?)new DateTime(2026, 11, 14)), (added.Decision, added.DecisionDate.Date, added.RevisionDeadline?.Date));
        Assert.AreEqual(("decision-letter", "Claude", "claude-opus-5-5"), (added.Suggestion.Feature, added.Suggestion.Provider, added.Suggestion.Model));
        CollectionAssert.AreEqual(
            new[] { ("Reviewer 1", LetterText.FirstComment), ("Reviewer One", "Report the exclusion criteria."), ("Reviewer 2", LetterText.ThirdComment) },
            saved.ReviewerResponses.Skip(comments).Select(item => (item.ReviewerLabel, item.CommentText)).ToArray());
        Assert.IsTrue(saved.ReviewerResponses.Skip(comments).All(item => item.DecisionId == added.Id && item.CommentSuggestion?.Feature == "decision-letter"));
    }

    // Add from Letter, by keyboard, for a decision already recorded; Send is
    // not asked again after Don't ask again.
    [TestMethod]
    public void CommentsForARecordedDecisionByKeyboardToTheDisk()
    {
        Store().Save(ProtectedKeyStore.Anthropic, MadeUpKeys.Claude);
        var web = new FakeAssistantServer { Answer = () => FakeAssistantServer.Claude(LetterText.Answer) };
        OnlineAccess.InnerHandlerFactory = () => web;
        Guid paper;
        Guid submission;
        Guid decision = Guid.Empty;
        int comments;
        using (DiskLibrarySession session = OpenWith(on: true))
        {
            Manuscript record = ResponsesSurfaces.WithComments(session);
            JournalSubmission latest = ResponsesSurfaces.Latest(record);
            (paper, submission, comments) = (record.Id, latest.Id, latest.ReviewerResponses.Count);
            Headless.Run(() =>
            {
                using PageWindow window = Show(session, paper);
                var section = (SubmissionsSection)window.Page.SelectedSection!;
                section.DetailTab = SubmissionsSection.ResponsesTab;
                Settle();
                Button button = window.Part<Button>("AddFromLetterButton");
                Assert.AreEqual(("Add from Letter...", "Add reviewer comments from a decision letter"), (button.Content, AutomationProperties.GetName(button)));
                Press(window, button);
                StageViewModel model = section.Responses.Letter.Panel!;
                StagePanel panel = window.Part<AssistantPanel>("ResponsesLetterPanel").Stage;
                Assert.AreSame(Shown<TextBox>(panel, "LetterBox"), window.Focused, $"The keyboard is on {window.Focused}, not in the box to paste in.");
                Shown<TextBox>(panel, "LetterBox").Text = LetterText.Letter;
                Press(window, Shown<Button>(panel, "RunButton"));
                Wait(model, StageStep.Consent);
                Shown<CheckBox>(panel, "DontAskBox").IsChecked = true;
                Press(window, Shown<Button>(panel, "SendButton"));
                Wait(model, StageStep.Review);

                // Read Again goes back to the letter; the next run asks nothing.
                Press(window, Shown<Button>(panel, "BackButton"));
                Wait(model, StageStep.Input);
                Assert.AreEqual(LetterText.Letter, Shown<TextBox>(panel, "LetterBox").Text);
                Press(window, Shown<Button>(panel, "RunButton"));
                Wait(model, StageStep.Review);
                Assert.HasCount(2, web.Requests);

                ComboBox choice = Shown<ComboBox>(panel, "LetterDecisionBox");
                Assert.AreEqual("Editorial decision", AutomationProperties.GetName(choice));
                choice.SelectedIndex = choice.ItemCount - 1;
                decision = ((LetterFindings)model.Review!.ExtraPart!).SelectedDecision!.Id;
                NumericUpDown round = Shown<NumericUpDown>(panel, "LetterRoundBox");
                round.Focus(NavigationMethod.Tab);
                round.Value = 2;
                window.Press(Key.Enter);
                Settle();
                Assert.AreEqual(StageStep.Review, model.Step, "Enter in the round's box added the comments.");
                Picture(window, "decisionletter-recorded");
                Press(window, Shown<Button>(panel, "ApplyButton"));
                Assert.IsTrue(BoardWindow.WaitFor(() => !model.IsOpen, StageMachineTests.Limit), model.StatusLine);
                Settle();
                Assert.AreEqual(section.Responses.SelectedRow, (window.Focused as ListBoxItem)?.DataContext, $"The keyboard is on {window.Focused}, not on the first comment added.");
                window.Click(window.Part<Button>("Save"));
                window.WaitForSave();
                Settle();
                return true;
            });
        }

        JournalSubmission saved = ReadBack(paper, submission);
        CollectionAssert.AreEqual(
            new[] { (decision, 2, LetterText.FirstComment), (decision, 2, LetterText.SecondComment), (decision, 2, LetterText.ThirdComment) },
            saved.ReviewerResponses.Skip(comments).Select(item => (item.DecisionId, item.RevisionRoundNumber, item.CommentText)).ToArray());
    }

    // Suggest a Starting Point, by keyboard, under a response begun already.
    [TestMethod]
    public void AStartingPointByKeyboardToTheDisk()
    {
        Store().Save(ProtectedKeyStore.Anthropic, MadeUpKeys.Claude);
        var web = new FakeAssistantServer { Answer = () => FakeAssistantServer.Claude(LetterText.StartingPoint) };
        OnlineAccess.InnerHandlerFactory = () => web;
        const string started = "We agree.";
        string kept = started + Environment.NewLine + Environment.NewLine;
        const string used = "We thank the reviewer. We added Table 2.";
        Guid paper;
        Guid submission;
        ReviewerResponseItem item;
        using (DiskLibrarySession session = OpenWith(on: true))
        {
            Manuscript record = ResponsesSurfaces.WithComments(session);
            JournalSubmission latest = ResponsesSurfaces.Latest(record);
            (paper, submission, item) = (record.Id, latest.Id, latest.ReviewerResponses[0]);
            Headless.Run(() =>
            {
                using PageWindow window = Show(session, paper);
                var section = (SubmissionsSection)window.Page.SelectedSection!;
                section.DetailTab = SubmissionsSection.ResponsesTab;
                Settle();
                Press(window, window.Part<Button>("EditResponseButton"));
                TextBox field = window.Part<TextBox>("ResponseDraftBox");
                field.Text = started;
                window.Part<TextBox>("ResponseNotesBox").Text = "A private note.";
                Button button = window.Part<Button>("SuggestButton");
                Assert.AreEqual("Suggest a Starting Point...", button.Content);
                Assert.Contains("only the reviewer, comment, and planned action to Claude at api.anthropic.com", AutomationProperties.GetHelpText(button)!);
                Press(window, button);
                StageViewModel model = section.Responses.StartingPoint.Panel ?? throw new AssertFailedException("The panel did not open.");
                StagePanel panel = window.Part<AssistantPanel>("StartingPointPanel").Stage;
                Wait(model, StageStep.Consent);
                Assert.IsEmpty(web.Requests, "Something was sent before Send.");
                Assert.AreSame(panel.FindControl<Button>("CancelSendButton"), window.Focused, $"The keyboard is on {window.Focused}, not on Cancel.");
                string shown = Shown<TextBox>(panel, "ConsentBox").Text!;
                Assert.IsFalse(shown.Contains("A private note.", StringComparison.Ordinal) || shown.Contains(started, StringComparison.Ordinal), "The notes or the draft would be sent.");
                Picture(window, "startingpoint-asks");
                window.Press(Key.Escape);
                Settle();
                Assert.AreEqual((StageStep.Input, "Nothing was sent."), (model.Step, model.StatusLine));
                Assert.IsNotNull(section.Responses.Editor, "Esc in the panel cancelled the comment.");
                Press(window, Shown<Button>(panel, "RunButton"));
                Wait(model, StageStep.Consent);
                Press(window, Shown<Button>(panel, "SendButton"));
                Wait(model, StageStep.Review);
                (string address, string body, string key) = web.Requests.Single();
                Assert.AreEqual(("POST https://api.anthropic.com/v1/messages", MadeUpKeys.Claude), (address, key));
                AssertSentIsShown(shown, body, item.CommentText.ReplaceLineEndings("\n"));

                // The caret is at the suggestion's beginning; Enter is a new
                // line and Esc takes back what was typed, and neither saves,
                // cancels or uses anything.
                TextBox box = Shown<TextBox>(panel, "StartingPointBox");
                Assert.AreSame(box, window.Focused, $"The keyboard is on {window.Focused}, not in the suggestion.");
                Assert.AreEqual(("AI suggestion to edit", 0), (AutomationProperties.GetName(box), box.CaretIndex));
                string suggested = box.Text!;
                window.Press(Key.Enter);
                Settle();
                Assert.AreEqual(Environment.NewLine + suggested, box.Text);
                window.Press(Key.Escape);
                Settle();
                Assert.AreEqual((suggested, StageStep.Review), (box.Text, model.Step));
                Assert.AreEqual(started, field.Text);
                box.Text = used;
                Picture(window, "startingpoint-review");
                Assert.IsFalse(Everything(window).Contains(MadeUpKeys.Claude, StringComparison.Ordinal), "The key shows.");
                Assert.AreEqual("Replace Draft", Shown<Button>(panel, "ApplyButton").Content);
                Press(window, panel.GetVisualDescendants().OfType<Button>().Single(action => action.IsEffectivelyVisible && action.Content as string == "Add Below"));
                Assert.IsTrue(BoardWindow.WaitFor(() => !model.IsOpen, StageMachineTests.Limit), model.StatusLine);
                Settle();
                Settle();
                Assert.AreSame(field, window.Focused, $"The keyboard is on {window.Focused}, not in the response.");
                Assert.AreEqual((kept + used, kept.Length), (field.Text, field.CaretIndex));
                Assert.Contains("Claude", window.Part<TextBlock>("ResponseOriginLine").Text!);
                Picture(window, "startingpoint-used");
                Press(window, window.Part<Button>("ResponseSave"));
                Assert.IsNull(section.Responses.Editor);
                window.Click(window.Part<Button>("Save"));
                window.WaitForSave();
                Settle();
                return true;
            });
        }

        ReviewerResponseItem saved = ReadBack(paper, submission).ReviewerResponses.Single(response => response.Id == item.Id);
        Assert.AreEqual((kept + used).ReplaceLineEndings("\n"), saved.ResponseText.ReplaceLineEndings("\n"));
        Assert.AreEqual(("draft-response", "Claude", "claude-opus-5-5"), (saved.ResponseSuggestion.Feature, saved.ResponseSuggestion.Provider, saved.ResponseSuggestion.Model));
    }

    [TestMethod]
    public void EscGoesBackAStepAtATimeAndToTheButton()
    {
        Store().Save(ProtectedKeyStore.Anthropic, MadeUpKeys.Claude);
        var web = new FakeAssistantServer { Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        OnlineAccess.InnerHandlerFactory = () => web;
        using DiskLibrarySession session = OpenWith(on: true);
        Headless.Run(() =>
        {
            using PageWindow window = Show(session, ResponsesSurfaces.WithComments(session).Id);
            var section = (SubmissionsSection)window.Page.SelectedSection!;
            Button button = window.Part<Button>("ReadLetterButton");
            Press(window, button);
            StageViewModel model = section.Decisions.Letter.Panel!;
            StagePanel panel = window.Part<AssistantPanel>("LetterPanel").Stage;
            Shown<TextBox>(panel, "LetterBox").Text = LetterText.Letter;
            Press(window, Shown<Button>(panel, "RunButton"));
            Wait(model, StageStep.Consent);
            window.Press(Key.Escape);
            Settle();
            Assert.AreEqual((StageStep.Input, "Nothing was sent."), (model.Step, model.StatusLine));
            Press(window, Shown<Button>(panel, "RunButton"));
            Wait(model, StageStep.Consent);
            Press(window, Shown<Button>(panel, "SendButton"));
            Assert.IsTrue(BoardWindow.WaitFor(() => web.Requests.Count == 1, StageMachineTests.Limit), model.StatusLine);
            window.Press(Key.Escape);
            Wait(model, StageStep.Input);
            Assert.AreEqual(("Stopped. Nothing was changed.", LetterText.Letter), (model.StatusLine, Shown<TextBox>(panel, "LetterBox").Text));
            window.Press(Key.Escape);
            Settle();
            Assert.IsFalse(section.Decisions.Letter.IsOpen || window.Page.HasUnsavedWork);
            Assert.AreSame(button, window.Focused, $"The keyboard is on {window.Focused}, not back on the button.");
            return true;
        });
    }

    // A letter too long to send cannot be read, and the panel says why. The
    // service refuses the next one: its own reason shows, it is asked once,
    // and the letter stays to try again. Its answer to that stops at its
    // length limit, and the review says that comments may be missing.
    [TestMethod]
    public void TheServicesOwnReasonAndACutAnswerShowInThePanel()
    {
        Store().Save(ProtectedKeyStore.Anthropic, MadeUpKeys.Claude);
        var web = new FakeAssistantServer
        {
            Answer = () => FakeAssistantServer.Json("""{"type":"error","error":{"type":"invalid_request_error","message":"Your credit balance is too low"}}""", HttpStatusCode.BadRequest),
        };
        OnlineAccess.InnerHandlerFactory = () => web;
        using DiskLibrarySession session = OpenWith(on: true);
        Headless.Run(() =>
        {
            using PageWindow window = Show(session, ResponsesSurfaces.WithComments(session).Id);
            var section = (SubmissionsSection)window.Page.SelectedSection!;
            Press(window, window.Part<Button>("ReadLetterButton"));
            StageViewModel model = section.Decisions.Letter.Panel!;
            StagePanel panel = window.Part<AssistantPanel>("LetterPanel").Stage;
            TextBox paste = Shown<TextBox>(panel, "LetterBox");
            paste.Text = string.Join(' ', Enumerable.Repeat("comment", 7600));
            Settle();
            Assert.IsFalse(Shown<Button>(panel, "RunButton").IsEffectivelyEnabled, "A letter that is too long can be sent.");
            Assert.Contains(DecisionLetterInput.TooLong, BoardWindow.ShownText(panel));

            paste.Text = LetterText.Letter;
            Settle();
            Assert.IsFalse(BoardWindow.ShownText(panel).Contains(DecisionLetterInput.TooLong, StringComparison.Ordinal));
            Press(window, Shown<Button>(panel, "RunButton"));
            Wait(model, StageStep.Consent);
            Press(window, Shown<Button>(panel, "SendButton"));
            Wait(model, StageStep.Input);
            Assert.AreEqual("Claude couldn't accept the request (HTTP 400). It said: Your credit balance is too low. Nothing was changed.", Shown<TextBlock>(panel, "StageStatus").Text);
            Assert.HasCount(1, web.Requests, "A refused letter was sent again.");
            Assert.AreEqual(LetterText.Letter, Shown<TextBox>(panel, "LetterBox").Text);

            web.Answer = () => FakeAssistantServer.Claude(LetterText.Answer, "max_tokens");
            Press(window, Shown<Button>(panel, "RunButton"));
            Wait(model, StageStep.Consent);
            Press(window, Shown<Button>(panel, "SendButton"));
            Wait(model, StageStep.Review);
            Assert.AreEqual("The answer was cut short, so some comments may be missing.", Shown<TextBlock>(panel, "LetterCutShort").Text);
            Assert.HasCount(4, model.Review!.Rows);
            return true;
        });
    }

    [TestMethod]
    public void WithTheAssistantOffTheSectionShowsNothingOfIt()
    {
        using DiskLibrarySession session = OpenWith(on: false);
        Headless.Run(() =>
        {
            using PageWindow window = Show(session, ResponsesSurfaces.WithComments(session).Id);
            Assert.IsFalse(window.Part<StackPanel>("ReadLetterRow").IsEffectivelyVisible);
            Assert.IsTrue(window.Part<Button>("AddDecisionButton").IsEffectivelyVisible);
            ((SubmissionsSection)window.Page.SelectedSection!).DetailTab = SubmissionsSection.ResponsesTab;
            Settle();
            Assert.IsTrue(window.Part<Button>("AddResponseButton").IsEffectivelyVisible);
            Assert.IsFalse(window.Part<Button>("AddFromLetterButton").IsEffectivelyVisible);
            Press(window, window.Part<Button>("AddResponseButton"));
            Assert.IsTrue(window.Part<TextBox>("ResponseDraftBox").IsEffectivelyVisible);
            Assert.IsFalse(window.Part<StackPanel>("SuggestRow").IsEffectivelyVisible || window.Part<TextBlock>("ResponseOriginLine").IsEffectivelyVisible);
            Assert.IsFalse(BoardWindow.ShownText(window.View).Contains("assistant", StringComparison.OrdinalIgnoreCase));
            return true;
        });
    }

    // Every state in the window at 1000 x 700, in Light, Dark and a contrast
    // theme: nothing is cut at a side, and every part that takes the keyboard
    // has a name and is at least 24 px high.
    [TestMethod]
    public void ThePanelsFitAThousandBySevenHundred()
    {
        foreach ((string state, Func<ILibrarySession?, Control> create) in s_states)
        {
            foreach (ThemeCase themeCase in (ThemeCase[])[ThemeCase.Light, ThemeCase.Dark, ThemeCase.Hcblack])
            {
                List<string> wrong = Sweep.Show(new SweepSubject("Assistant-" + state, TargetSurfaceCatalog.ExampleLibrary, 1000, 700, create), themeCase, (window, view) =>
                {
                    Control part = view.GetVisualDescendants().OfType<StagePanel>().FirstOrDefault(panel => panel.IsEffectivelyVisible)
                        ?? (Control?)view.GetVisualDescendants().OfType<Border>().FirstOrDefault(border => border is { Name: "DecisionEditorHost", IsEffectivelyVisible: true })
                        ?? throw new AssertFailedException(state + ": no panel shows.");
                    Easing.WaitUntilSteady(window);
                    Pictures.Save(window, $"assistletters-1000x700-{state}-{themeCase.Name.ToLowerInvariant()}", TestContext);
                    return WrongIn(part, window, state + ", " + themeCase);
                });
                Assert.IsEmpty(wrong, string.Join(Environment.NewLine, wrong));
            }
        }
    }

    private static readonly (string State, Func<ILibrarySession?, Control> Create)[] s_states =
    [
        ("letter-before", AssistantSurfaces.LetterBefore),
        ("letter-review", AssistantSurfaces.LetterReview),
        ("letter-none", AssistantSurfaces.LetterWithoutComments),
        ("letter-decision", AssistantSurfaces.LetterDecision),
        ("letter-recorded", AssistantSurfaces.LetterRecorded),
        ("startingpoint-asks", AssistantSurfaces.StartingPointAsks),
        ("startingpoint-review", AssistantSurfaces.StartingPointReview),
    ];

    private static List<string> WrongIn(Control part, Window window, string state)
    {
        double right = part.TranslatePoint(new Point(part.Bounds.Width, 0), window)!.Value.X;
        Assert.IsLessThanOrEqualTo(window.ClientSize.Width, right, "The panel is wider than the window.");
        List<string> found = [];
        foreach (Control control in part.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible))
        {
            string what = $"{state}: {control.GetType().Name} {control.Name} {(control as TextBlock)?.Text}";
            if (control is Button or TextBlock or TextBox or CheckBox or ComboBox or NumericUpDown or StageUseItem
                && control.FindAncestorOfType<TextBox>() is null
                && control.TranslatePoint(new Point(control.Bounds.Width, 0), window) is { } edge && edge.X > right + 0.5)
            {
                found.Add(what + " is cut at the side");
            }

            if (control is TextBlock { TextWrapping: Avalonia.Media.TextWrapping.NoWrap } line && line.FindAncestorOfType<ComboBox>() is null
                && line.TextLayout.WidthIncludingTrailingWhitespace > line.Bounds.Width + 1)
            {
                found.Add(what + " is clipped");
            }

            if (control is Button or TextBox or CheckBox or ComboBox or NumericUpDown or StageUseItem && control.Focusable && control.TemplatedParent is null)
            {
                string name = AutomationProperties.GetName(control) ?? (control as ContentControl)?.Content as string ?? string.Empty;
                if (string.IsNullOrWhiteSpace(name) || control.Bounds.Height < 24)
                {
                    found.Add($"{what} has the name \"{name}\" and is {control.Bounds.Height} high");
                }
            }
        }

        return found;
    }

    // What the request holds is what Before Sending showed: PaperRoute's
    // instructions and the person's text.
    private static void AssertSentIsShown(string shown, string body, string text)
    {
        using JsonDocument sent = JsonDocument.Parse(body);
        string[] all = [.. Strings(sent.RootElement)];
        Assert.IsTrue(all.Any(item => item.Contains(text, StringComparison.Ordinal)), "The text did not go as it was shown.");
        Assert.Contains(text, shown);
        foreach (string item in all.Where(item => item.Length > 200))
        {
            Assert.Contains(item, shown, "Something was sent that Before Sending does not show.");
        }

        Assert.IsFalse(body.Contains(MadeUpKeys.Claude, StringComparison.Ordinal), "The key is in the request's body.");
    }

    private static IEnumerable<string> Strings(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => [element.GetString()!],
        JsonValueKind.Object => element.EnumerateObject().SelectMany(property => Strings(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Strings),
        _ => [],
    };

    // Every text drawn or in a box.
    private static string Everything(PageWindow window) =>
        string.Join('\n', new[] { BoardWindow.ShownText(window.View) }.Concat(window.View.GetVisualDescendants().OfType<TextBox>().Select(box => box.Text ?? string.Empty)));

    private static void Press(PageWindow window, Button button)
    {
        button.BringIntoView();
        Settle();
        Assert.IsTrue(button.IsEffectivelyVisible && button.IsEffectivelyEnabled, $"{button.Name} cannot be pressed.");
        button.Focus(NavigationMethod.Tab);
        window.Press(Key.Enter);
        Settle();
    }

    private static void Wait(StageViewModel model, StageStep step)
    {
        Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == step, StageMachineTests.Limit), $"The panel stayed at {model.Step}: {model.StatusLine}");
        Settle();
    }

    private void Picture(PageWindow window, string name)
    {
        Easing.WaitUntilSteady(window.Window);
        Pictures.Save(window.Window, name, TestContext);
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    private DiskLibrarySession OpenWith(bool on)
    {
        DiskLibrarySession session = OpenExample();
        session.Settings.OnlineServices.Assistant.Enabled = on;
        session.Settings.OnlineServices.Assistant.Provider = AssistantProvider.Claude;
        return session;
    }

    private JournalSubmission ReadBack(Guid paper, Guid submission)
    {
        using DiskLibrarySession again = OpenExample();
        return again.Manuscripts.Single(item => item.Id == paper).Submissions.Single(item => item.Id == submission);
    }

    private static PageWindow Show(DiskLibrarySession session, Guid paper)
    {
        PageWindow window = PageWindow.Show(session, null, ThemeVariant.Light, 1000, 700);
        window.Go(new PageRequest(PageKey.Manuscript, paper, SubmissionsSection.SectionKey));
        Settle();
        return window;
    }

    private static T Shown<T>(Control within, string name)
        where T : Control =>
        within.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name && control.IsEffectivelyVisible)
        ?? throw new AssertFailedException($"The panel shows no {typeof(T).Name} named {name}.");
}
