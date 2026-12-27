using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.Stage;

// Read Author Instructions (#422, build 7, ASSISTBASE; target map row 78;
// AuthorInstructionsForm.vb) as a stage over an open checklist: what it asks,
// says and proposes, and that the checklist changes only by the rows a person
// checked and added. The assistant is the test's own.
[TestClass]
public sealed class AuthorInstructionsStageTests
{
    private static string Pasted => FakeAssistant.Texts.Instructions.Replace("\n", "\r\n", StringComparison.Ordinal);

    [TestMethod]
    public void TheInputSaysWhatIsMissingAndCountsTheText()
    {
        var input = new AuthorInstructionsInput("Example Letters", "https://journals.example.org/authors", null);
        Assert.AreEqual("Copy the part of the journal's instructions for authors that lists what to prepare, and paste it here.", input.Problem);
        Assert.AreEqual($"0 of {20000:N0} characters. Paste one section at a time.", input.CountLine);
        input.Text = "  Two\nlines \r\n";
        Assert.AreEqual(("Two\r\nlines", (string?)null), (input.Pasted, input.Problem));
        Assert.AreEqual($"10 of {20000:N0} characters. Paste one section at a time.", input.CountLine);
        input.Text = new string('a', 20000);
        Assert.IsNull(input.Problem);
        input.Text = new string('a', 20001);
        Assert.AreEqual("The text is longer than PaperRoute sends at once. Paste one section at a time.", input.Problem);
    }

    // The journal's own page is opened, never read; nothing but a web address is.
    [TestMethod]
    public async Task TheLinkOpensTheJournalsPage()
    {
        List<string> opened = [];
        var input = new AuthorInstructionsInput(" Example Letters ", " https://journals.example.org/authors ", address =>
        {
            opened.Add(address);
            return Task.FromResult(opened.Count == 1);
        });
        Assert.AreEqual((true, "Open the author instructions for Example Letters"), (input.HasLink, input.LinkText));
        await input.OpenLinkCommand.ExecuteAsync(null);
        Assert.IsFalse(input.HasLinkProblem);
        await input.OpenLinkCommand.ExecuteAsync(null);
        Assert.AreEqual("PaperRoute could not open the link.", input.LinkProblem);
        CollectionAssert.AreEqual(new[] { "https://journals.example.org/authors", "https://journals.example.org/authors" }, opened);

        Assert.IsFalse(new AuthorInstructionsInput(string.Empty, "file:///c:/notes.txt", null).HasLink);
        Assert.AreEqual("Open the author instructions", new AuthorInstructionsInput(string.Empty, string.Empty, null).LinkText);
    }

    // Before anything is sent, the panel says what goes to whom and shows the
    // exact text; the request the assistant gets is that text.
    [TestMethod]
    public void ItSaysWhatIsSentAndSendsThat()
    {
        var shown = new Shown();
        Assert.AreEqual("Read Author Instructions", shown.Machine.Texts.Title);
        Assert.AreEqual(
            "Read Instructions sends only the text you paste here, and the article type if you give one, to Claude at api.anthropic.com, with PaperRoute's instructions. Nothing from your library is sent.",
            shown.Machine.Lead);
        Assert.IsFalse(shown.Machine.RunCommand.CanExecute(null), "Read Instructions is on with nothing pasted.");

        // More than can be sent: it is off, the panel says why, and pressing
        // it all the same sends nothing.
        shown.Input.Text = new string('a', AssistantService.MaximumInstructionsLength + 1);
        Assert.AreEqual((false, AuthorInstructionsInput.TooLong), (shown.Machine.RunCommand.CanExecute(null), shown.Machine.InputProblems.Single().Message));
        shown.Press(shown.Machine.RunCommand);
        Assert.AreEqual(StageStep.Input, shown.Machine.Step);

        shown.Input.Text = "  " + FakeAssistant.Texts.Instructions + "\n";
        shown.Input.ArticleType = " Research   article ";
        Assert.IsTrue(shown.Machine.RunCommand.CanExecute(null));
        shown.Press(shown.Machine.RunCommand);
        Assert.AreEqual(StageStep.Consent, shown.Machine.Step);
        BeforeSending asked = shown.Machine.Asked!;
        Assert.AreEqual("PaperRoute will send this to Claude at api.anthropic.com, using your Anthropic key:", asked.Intro);
        Assert.AreEqual("Don't ask again before Read Author Instructions sends to api.anthropic.com", asked.RememberText);
        Assert.Contains("Article type: Research article", asked.SentText);
        Assert.Contains(Pasted, asked.SentText);
        Assert.StartsWith("PaperRoute's instructions:", asked.SentText);
        Assert.IsEmpty(shown.Assistant.Asked, "Something was sent before Send.");

        shown.Press(shown.Machine.SendCommand);
        shown.WaitForReview();
        AssistantRequest sent = shown.Assistant.Asked.Single();
        Assert.AreEqual(AssistantService.WhatIsSent(sent), asked.SentText, "What was sent is not what was shown.");
        Assert.IsFalse(sent.Content.Contains("Example Letters", StringComparison.Ordinal) || sent.Content.Contains("Cover letter", StringComparison.Ordinal), "The library's own words were sent.");
    }

    // The statuses, what starts checked, and the review's words, as in 1.0.x.
    [TestMethod]
    public void EachRequirementIsShownWithWhatTheTextSays()
    {
        var shown = new Shown();
        shown.RunToReview();
        Assert.AreEqual(
            "AI suggestion from Claude (claude-opus-5-5): check each requirement before adding. The assistant can miss requirements, including ones on other pages, so read the journal's instructions too.",
            shown.Machine.Lead);
        CollectionAssert.AreEqual(
            new[]
            {
                (true, "Main text of at most 8,000 words", "In the text"),
                (true, "Structured abstract of at most 250 words", "In the text"),
                (false, "Up to 5 keywords", "Numbers differ"),
                (false, "Data availability statement", "Already listed"),
                (true, "Follow a reporting guideline", "In the text"),
                (false, "One-page cover letter", "Not in the text"),
            },
            shown.Rows.Select(row => (row.IsChecked, row.Text, row.Status!)).ToArray());
        Assert.AreEqual("Category: Manuscript  ·  Required: Yes  ·  Applies to: Research articles", shown.Rows[0].FactsLine);
        Assert.AreEqual("Category: Manuscript  ·  Required: Yes", shown.Rows[1].FactsLine);
        Assert.AreEqual("Category: Compliance  ·  Required: No", shown.Rows[4].FactsLine);
        Assert.AreEqual(("Add 3 Requirements", "3 requirements to add. They join the checklist, and are kept when you save the journal."), (shown.Machine.ApplyLabel, shown.Machine.SummaryLine));
        Assert.AreEqual(("Read Again", "Cancel", true), (shown.Machine.Texts.BackLabel, shown.Machine.CloseLabel, shown.Machine.CanGoBack));

        // The first is selected, with its words marked in the text as sent.
        Assert.AreSame(shown.Rows[0], shown.Machine.SelectedRow);
        ProposedRequirement first = shown.At(0);
        Assert.AreEqual(Pasted, first.Source);
        Assert.AreEqual("Research articles should not exceed 8,000 words, including references.", first.Source.Substring(first.SourceStart, first.SourceLength));
        Assert.AreEqual(first.Source.Substring(first.SourceStart, first.SourceLength) + Environment.NewLine + Environment.NewLine + "Applies to: Research articles.", first.Quote);
        Assert.Contains("A number in the requirement isn't in this sentence. Correct the requirement, or uncheck it.", shown.At(2).Quote);
        Assert.Contains("The checklist already has a requirement with this title.", shown.At(3).Quote);
        Assert.StartsWith("The assistant's quote isn't in the text, so it may be invented. Check the journal's instructions before you add it:", shown.At(5).Quote);
        Assert.AreEqual(0, shown.At(5).SourceLength);
        Assert.HasCount(1, shown.Checklist.Rows, "The checklist changed before Add.");
    }

    // Only the checked rows, as edited, in their order, marked as an AI
    // suggestion with the text's own words; then the journal's Save has them.
    [TestMethod]
    public void OnlyTheCheckedRowsJoinTheChecklist()
    {
        var shown = new Shown();
        shown.RunToReview();
        ProposedRequirement keywords = shown.At(2);
        keywords.Title = "Up to 6   keywords";
        Assert.AreEqual(("In the text", "Up to 6 keywords", false), (keywords.Status, shown.Rows[2].Text, shown.Rows[2].IsChecked));
        keywords.Category = " Editorial ";
        keywords.IsRequired = false;
        Assert.AreEqual("Category: Editorial  ·  Required: No", shown.Rows[2].FactsLine);
        shown.Rows[2].IsChecked = true;
        shown.Rows[1].IsChecked = false;
        shown.Rows[4].IsChecked = false;
        shown.Rows[5].IsChecked = true;
        Assert.AreEqual("Add 3 Requirements", shown.Machine.ApplyLabel);
        Assert.IsFalse(shown.Checklist.IsEdited);

        shown.Press(shown.Machine.ApplyCommand);
        shown.Ui.RunUntil(() => shown.IsClosed, StageMachineTests.Limit);
        Assert.IsTrue(shown.IsClosed && shown.Checklist.IsEdited, shown.Machine.StatusLine);
        List<JournalChecklistTemplateItem> kept = shown.Checklist.Result();
        CollectionAssert.AreEqual(
            new[]
            {
                ("Data availability statement", "Compliance", true, "Kept by hand.", 10),
                ("Main text of at most 8,000 words", "Manuscript", true, "Research articles should not exceed 8,000 words, including references." + Environment.NewLine + "Applies to: Research articles.", 20),
                ("Up to 6 keywords", "Editorial", false, "Provide up to six keywords.", 30),
                ("One-page cover letter", "Editorial", true, string.Empty, 40),
            },
            kept.Select(item => (item.Title, item.Category, item.IsRequired, item.Description, item.SortOrder)).ToArray());
        Assert.IsNull(kept[0].Suggestion);
        AssistantSuggestion from = kept[1].Suggestion!;
        Assert.AreEqual((AssistantService.AuthorInstructionsFeature, "Claude", "claude-opus-5-5", "Research articles should not exceed 8,000 words, including references."), (from.Feature, from.Provider, from.Model, from.SourceText));
        Assert.IsNotNull(from.SuggestedUtc);
        Assert.AreEqual(string.Empty, kept[3].Suggestion!.SourceText, "Words that are not in the text are kept as the journal's.");
        Assert.EndsWith("Main text of at most 8,000 words  •  AI suggestion", shown.Checklist.Rows[1].Line);
    }

    // A title edited to one the checklist has says so; an empty one is not added.
    [TestMethod]
    public void AnEmptyRequirementIsNotAddedAndARepeatIsNamed()
    {
        var shown = new Shown();
        shown.RunToReview();
        shown.At(0).Title = "data   AVAILABILITY statement";
        Assert.AreEqual("Already listed", shown.Rows[0].Status);
        shown.At(1).Title = "   ";
        shown.Press(shown.Machine.ApplyCommand);
        shown.Ui.RunUntil(() => shown.Machine.Step == StageStep.Review && !shown.Machine.IsInputBlocked, StageMachineTests.Limit);
        Assert.AreEqual((StageStep.Review, "Enter each requirement you add, or uncheck it."), (shown.Machine.Step, shown.Machine.StatusLine));
        Assert.AreSame(shown.Rows[1], shown.Machine.SelectedRow, "The empty requirement is not the one selected.");
        Assert.HasCount(1, shown.Checklist.Rows);

        // Cancel from the review: what was proposed goes, the checklist stays.
        shown.Press(shown.Machine.CloseCommand);
        Assert.IsTrue(shown.IsClosed && !shown.Checklist.IsEdited);
        Assert.HasCount(1, shown.Checklist.Rows);
    }

    [TestMethod]
    public void NothingFoundAndACutAnswerAreSaid()
    {
        var shown = new Shown();
        shown.Assistant.Answer = _ => Task.FromResult(new AssistantReply { Text = "{\"requirements\":[]}" });
        shown.RunToReview();
        Assert.AreEqual((0, "No requirements were found in the text.", true, false), (shown.Rows.Count, shown.Machine.StatusLine, shown.Machine.CanGoBack, shown.Machine.IsApplyShown));

        // Read Again goes back to the text as it was pasted.
        shown.Press(shown.Machine.BackCommand);
        Assert.AreEqual((StageStep.Input, FakeAssistant.Texts.Instructions), (shown.Machine.Step, shown.Input.Text));
        shown.Assistant.Answer = _ => Task.FromResult(new AssistantReply { Text = FakeAssistant.Texts.Answer, Truncated = true });
        shown.RunToReview();
        Assert.AreEqual("The answer was cut short, so some requirements may be missing.", shown.Machine.StatusLine);
        Assert.HasCount(6, shown.Rows);
    }

    // A run that fails, is stopped or is not sent keeps the text, and the
    // next try works.
    [TestMethod]
    public void ThePastedTextStaysAndTryAgainWorks()
    {
        var shown = new Shown();
        shown.Input.Text = FakeAssistant.Texts.Instructions;
        shown.Input.ArticleType = "Research article";
        void Kept(string line)
        {
            Assert.AreEqual((StageStep.Input, line), (shown.Machine.Step, shown.Machine.StatusLine));
            Assert.AreEqual((FakeAssistant.Texts.Instructions, "Research article"), (shown.Input.Text, shown.Input.ArticleType));
            Assert.HasCount(1, shown.Checklist.Rows);
        }

        shown.Press(shown.Machine.RunCommand);
        shown.Press(shown.Machine.CancelBeforeSendingCommand);
        Kept("Nothing was sent.");
        Assert.IsEmpty(shown.Assistant.Asked);

        shown.Assistant.Answer = _ => Task.FromException<AssistantReply>(new HttpRequestException("No such host."));
        shown.Send();
        shown.Ui.RunUntil(() => shown.Machine.Step == StageStep.Input, StageMachineTests.Limit);
        Kept(FakeOnlineServices.WordsPrefix + "No such host.");

        shown.Assistant.Answer = async cancel =>
        {
            await Task.Delay(Timeout.Infinite, cancel);
            return new AssistantReply();
        };
        shown.Send();
        Assert.AreEqual(StageStep.Running, shown.Machine.Step);
        shown.Press(shown.Machine.StopCommand);
        shown.Ui.RunUntil(() => shown.Machine.Step == StageStep.Input, StageMachineTests.Limit);
        Kept("Stopped. Nothing was changed.");

        shown.Assistant.Answer = _ => Task.FromResult(new AssistantReply { Text = FakeAssistant.Texts.Answer });
        shown.Send();
        shown.WaitForReview();
        Assert.HasCount(6, shown.Rows);
    }

    // An answer with a requirement in the checklist's own category; and a
    // checklist that cannot take rows says so and keeps the review.
    [TestMethod]
    public void TheChecklistsOwnCategoriesAreUsedAndAClosedOneRefuses()
    {
        var shown = new Shown("Artwork");
        shown.Assistant.Answer = _ => Task.FromResult(new AssistantReply { Text = """{"requirements":[{"title":"Separate figure files","category":"artwork","required":true,"applies_to":"","quote":"Figures must be uploaded as separate TIFF or EPS files at 300 dpi or higher."}]}""" });
        shown.RunToReview();
        Assert.AreEqual(("Artwork", "Add 1 Requirement"), (shown.At(0).Category, shown.Machine.ApplyLabel));
        Assert.IsFalse(shown.Assistant.Asked.Single().Instructions.Contains("Artwork", StringComparison.Ordinal), "The checklist's own category was sent.");

        shown.Checklist.CanChange = false;
        shown.Press(shown.Machine.ApplyCommand);
        shown.Ui.RunUntil(() => shown.Machine.StatusLine == ChecklistDoor.NotNow, StageMachineTests.Limit);
        Assert.AreEqual((StageStep.Review, ChecklistDoor.NotNow, 1), (shown.Machine.Step, shown.Machine.StatusLine, shown.Checklist.Rows.Count));
    }

    // The panel over a checklist with one requirement of the person's.
    private sealed class Shown
    {
        public Shown(string category = "Compliance")
        {
            Checklist.Load([new JournalChecklistTemplateItem { Title = "Data availability statement", Category = category, Description = "Kept by hand.", SortOrder = 10 }]);
            Checklist.CanChange = true;
            Services.CurrentAssistant = FakeOnlineServices.Claude;
            Services.AsksBeforeSending.Add(AssistantService.AuthorInstructionsFeature);
            Input = new AuthorInstructionsInput("Example Letters", "https://journals.example.org/authors", null);
            var adapter = new AuthorInstructionsStage(Services, new ChecklistDoor(Checklist), Input, () => Assistant);
            Machine = Ui.Enter(() => new StageViewModel(adapter, Services, new ManualTicker(), new ManualDebouncer()));
            adapter.Attach(Machine);
            Machine.Closed += (_, _) => IsClosed = true;
        }

        public InterfaceThread Ui { get; } = new();

        public FakeOnlineServices Services { get; } = new();

        public FakeAssistant Assistant { get; } = new();

        public RequirementsEditor Checklist { get; } = new();

        public AuthorInstructionsInput Input { get; }

        public StageViewModel Machine { get; }

        public bool IsClosed { get; private set; }

        public IReadOnlyList<UseRow> Rows => Machine.Review!.Rows;

        public ProposedRequirement At(int row) => (ProposedRequirement)Rows[row].Detail!;

        public void Press(System.Windows.Input.ICommand command) => Ui.Do(() => command.Execute(null));

        public void Send()
        {
            Press(Machine.RunCommand);
            Press(Machine.SendCommand);
        }

        public void RunToReview()
        {
            Input.Text = FakeAssistant.Texts.Instructions;
            Send();
            WaitForReview();
        }

        public void WaitForReview() =>
            Assert.IsTrue(Ui.RunUntil(() => Machine.Step == StageStep.Review && !Machine.IsInputBlocked, StageMachineTests.Limit), $"{Machine.Step}: {Machine.StatusLine}");
    }
}
