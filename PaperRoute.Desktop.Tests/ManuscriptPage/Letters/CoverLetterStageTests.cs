using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Letters;

// Draft Cover Letter (#422, build 7, ASSISTCOVER; target map row 89;
// CoverLetterForm.vb) as a stage: what it asks, says and sends, and the
// letter a person edits, copies and saves. The assistant is the test's own,
// and each file is written under the test's own temporary folder.
[TestClass]
public sealed class CoverLetterStageTests : StorageCheckedTests
{
    internal const string Letter = "Dear [editor's name],\n\nPlease consider \"Anchoring in the Everyday\".\n\nSincerely,\n[your names]";

    private const string Facts = "Open access · double-anonymous review";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "PaperRoute-CoverLetter-" + Guid.NewGuid().ToString("N"));

    [TestInitialize]
    public void MakeTheFolder() => Directory.CreateDirectory(_folder);

    [TestCleanup]
    public void DeleteTheFolder() => Directory.Delete(_folder, recursive: true);

    // The page's values as given; the facts follow the journal typed, and the
    // keywords are read as 1.0.x reads them.
    [TestMethod]
    public void TheDetailsStartAsThePageHasThem()
    {
        var shown = new Shown(_folder);
        CoverLetterInput input = shown.Input;
        Assert.AreEqual(("Example Letters", "Anchoring in the Everyday", "anchoring, judgment", "Article"), (input.Journal, input.Title, input.Keywords, input.WorkType));
        Assert.AreEqual("First line." + Environment.NewLine + "Second line.", input.Abstract);
        Assert.AreEqual("From your Journal Library: " + Facts, input.FactsLine);
        int told = 0;
        shown.Machine.PropertyChanged += (_, e) => told += e.PropertyName == nameof(StageViewModel.WhatIsSent) ? 1 : 0;
        input.Journal = "Another Letters";
        Assert.AreEqual((false, string.Empty), (input.HasFacts, input.FactsLine));
        Assert.AreEqual(1, told, "What will be sent did not follow the journal typed.");

        input.Keywords = " anchoring;Judgment\r\n, anchoring ,,\"halo\"";
        CollectionAssert.AreEqual(new[] { "anchoring", "Judgment", "\"halo\"" }, input.Sent.Keywords.ToArray());
        var bare = new CoverLetterInput(new CoverLetterPage(string.Empty, string.Empty, string.Empty, [], string.Empty), _ => string.Empty);
        Assert.AreEqual(("Not specified", string.Empty, "Enter the title first."), (bare.WorkType, bare.Sent.WorkType, bare.Problem));
    }

    // Before anything is sent, the panel says what goes to whom and shows the
    // exact text; the request the assistant gets is that text.
    [TestMethod]
    public void ItSaysWhatIsSentAndSendsThat()
    {
        var shown = new Shown(_folder);
        Assert.AreEqual(AssistantService.FeatureName(AssistantService.CoverLetterFeature), shown.Machine.Texts.Title);
        Assert.AreEqual(
            "Draft sends only these details to Claude at api.anthropic.com, with PaperRoute's instructions. Author names and your notes are never sent.",
            shown.Machine.Lead);
        shown.Input.Title = "   ";
        Assert.IsFalse(shown.Machine.RunCommand.CanExecute(null), "Draft is on with no title.");
        Assert.AreEqual("Enter the title first.", shown.Machine.InputProblems.Single().Message);
        shown.Input.Title = "Anchoring in the Everyday, Revised";

        shown.Press(shown.Machine.RunCommand);
        Assert.AreEqual(StageStep.Consent, shown.Machine.Step);
        BeforeSending asked = shown.Machine.Asked!;
        Assert.AreEqual("PaperRoute will send this to Claude at api.anthropic.com, using your Anthropic key:", asked.Intro);
        Assert.AreEqual("Don't ask again before Draft Cover Letter sends to api.anthropic.com", asked.RememberText);
        foreach (string part in (string[])["Journal: Example Letters", "About the journal: " + Facts, "Type of work: Article", "Title: Anchoring in the Everyday, Revised", "Keywords: anchoring, judgment", "First line."])
        {
            Assert.Contains(part, asked.SentText);
        }

        Assert.IsEmpty(shown.Assistant.Asked, "Something was sent before Send.");

        // Cancel sends nothing and keeps the details.
        shown.Press(shown.Machine.CancelBeforeSendingCommand);
        Assert.AreEqual((StageStep.Input, "Nothing was sent.", "Anchoring in the Everyday, Revised"), (shown.Machine.Step, shown.Machine.StatusLine, shown.Input.Title));
        Assert.IsEmpty(shown.Assistant.Asked);

        shown.Draft();
        AssistantRequest sent = shown.Assistant.Asked.Single();
        Assert.AreEqual(AssistantService.WhatIsSent(sent), asked.SentText, "What was sent is not what was shown.");
    }

    // Stopped, failed or empty: the words of 1.0.x, and the details as typed.
    [TestMethod]
    public void ARunThatEndsBadlyKeepsTheDetails()
    {
        var shown = new Shown(_folder);
        shown.Input.Abstract = "Typed here.";
        var held = new TaskCompletionSource<AssistantReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        shown.Assistant.Answer = cancel => held.Task.WaitAsync(cancel);
        shown.Send();
        Assert.IsTrue(shown.Ui.RunUntil(() => shown.Machine.StatusLine.Length > 0, StageMachineTests.Limit));
        Assert.AreEqual("Asking Claude at api.anthropic.com for a starting point...", shown.Machine.StatusLine);
        shown.Press(shown.Machine.StopCommand);
        Assert.AreEqual((StageStep.Input, "Stopped. Nothing was changed.", "Typed here."), (shown.Machine.Step, shown.Machine.StatusLine, shown.Input.Abstract));

        shown.Assistant.Answer = _ => Task.FromException<AssistantReply>(new AssistantException("The service said no."));
        Assert.AreEqual(FakeOnlineServices.WordsPrefix + "The service said no.", shown.SendToFailure());
        shown.Assistant.Answer = _ => Task.FromResult(new AssistantReply { Text = "  \n" });
        Assert.AreEqual(FakeOnlineServices.WordsPrefix + "The answer was empty. Nothing was changed.", shown.SendToFailure());
        Assert.AreEqual(("Typed here.", "Example Letters"), (shown.Input.Abstract, shown.Input.Journal));
        Assert.IsNull(shown.Adapter.Letter);
    }

    // The letter, its words and its buttons; Draft Again goes back to the
    // details as they were left, and there is nothing to apply.
    [TestMethod]
    public void TheLetterIsAStartingPointToEdit()
    {
        var shown = new Shown(_folder);
        shown.Input.Keywords = "typed";
        shown.Assistant.Answer = _ => Task.FromResult(new AssistantReply { Text = "```text\n" + Letter + "\n```", Truncated = true });
        CoverLetterDraft letter = shown.Draft();
        Assert.AreEqual(Letter.ReplaceLineEndings(), letter.Text, "The answer's fence was not taken off.");
        Assert.AreEqual("AI suggestion from Claude (claude-opus-5-5): a starting point to rewrite. Fill in the [bracketed] parts.", letter.Intro);
        Assert.AreEqual("The answer was cut short.", shown.Machine.StatusLine);
        Assert.AreEqual((false, true, "Close"), (shown.Machine.IsApplyShown, shown.Machine.CanGoBack, shown.Machine.CloseLabel));
        letter.Text = "  ";
        Assert.IsFalse(letter.CopyCommand.CanExecute(null) || letter.SaveCommand.CanExecute(null), "A blank letter can be copied or saved.");
        letter.Text = "Dear editor";
        Assert.IsTrue(letter.CopyCommand.CanExecute(null) && letter.SaveCommand.CanExecute(null));

        shown.Press(shown.Machine.BackCommand);
        Assert.AreEqual((StageStep.Input, "Change any details if you like, then choose Draft.", "typed"), (shown.Machine.Step, shown.Machine.StatusLine, shown.Input.Keywords));
        Assert.IsNull(shown.Adapter.Letter);
        Assert.AreEqual(Letter.ReplaceLineEndings(), shown.Draft().Text);
        shown.Press(shown.Machine.CloseCommand);
        Assert.IsFalse(shown.Machine.IsOpen);
    }

    // Copy: the letter as edited; a busy clipboard keeps it and says so.
    [TestMethod]
    public void CopyPutsTheEditedLetterOnTheClipboard()
    {
        var shown = new Shown(_folder);
        CoverLetterDraft letter = shown.Draft();
        Assert.IsFalse(letter.HasUnkeptChanges);
        letter.Text = "Dear Dr. Trial,";
        Assert.IsTrue(letter.HasUnkeptChanges);
        shown.ClipboardTakes = false;
        shown.Press(letter.CopyCommand);
        Assert.AreEqual(("The clipboard is busy; try Copy again.", true, "Dear Dr. Trial,"), (letter.Line, letter.HasUnkeptChanges, letter.Text));
        shown.ClipboardTakes = true;
        shown.Press(letter.CopyCommand);
        Assert.AreEqual(("Copied.", false), (letter.Line, letter.HasUnkeptChanges));
        CollectionAssert.AreEqual(new[] { "Dear Dr. Trial,", "Dear Dr. Trial," }, shown.Copied);
        letter.Text += " again";
        Assert.IsTrue(letter.HasUnkeptChanges);
        Assert.AreEqual(StageStep.Review, shown.Machine.Step, "Copy left the letter.");
    }

    // Save As...: UTF-8 without a byte order mark under the name chosen; none
    // chosen says nothing.
    [TestMethod]
    public void SaveAsWritesTheEditedLetter()
    {
        var shown = new Shown(_folder);
        CoverLetterDraft letter = shown.Draft();
        letter.Text = "Dear Zoë," + Environment.NewLine + "Hello.";
        shown.Press(letter.SaveCommand);
        Assert.AreEqual((string.Empty, true), (letter.Line, letter.HasUnkeptChanges));
        CollectionAssert.AreEqual(new[] { "Cover letter.txt" }, shown.Suggested);

        // None chosen again: what was said last stays, here why the letter stayed open.
        letter.SayNotKept();
        shown.Press(letter.SaveCommand);
        Assert.AreEqual(CoverLetterStage.NotKept, letter.Line);

        shown.File = Path.Combine(_folder, "Letter to the editor.txt");
        shown.Press(letter.SaveCommand);
        Assert.IsTrue(shown.Ui.RunUntil(() => letter.Line.Length > 0, StageMachineTests.Limit));
        Assert.AreEqual(string.Empty, shown.Machine.StatusLine, "The panel says it too.");
        Assert.AreEqual(("Saved as Letter to the editor.txt.", false), (letter.Line, letter.HasUnkeptChanges));
        CollectionAssert.AreEqual(new System.Text.UTF8Encoding(false).GetBytes(letter.Text), File.ReadAllBytes(shown.File));
    }

    // A file that cannot be written: the draft stays, unkept, with the reason.
    [TestMethod]
    public void ASaveThatFailsKeepsTheLetterAndSaysSo()
    {
        var shown = new Shown(_folder);
        CoverLetterDraft letter = shown.Draft();
        letter.Text = "Dear editor";
        shown.File = Path.Combine(_folder, "no such folder", "Cover letter.txt");
        shown.Press(letter.SaveCommand);
        Assert.IsTrue(shown.Ui.RunUntil(() => letter.Line.Length > 0, StageMachineTests.Limit));
        Assert.StartsWith("The letter couldn't be saved. ", letter.Line);
        Assert.AreEqual((true, "Dear editor", StageStep.Review), (letter.HasUnkeptChanges, letter.Text, shown.Machine.Step));

        shown.File = Path.Combine(_folder, "Cover letter.txt");
        File.WriteAllText(shown.File, "Another letter");
        using (new FileStream(shown.File, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            shown.Press(letter.SaveCommand);
            Assert.IsTrue(shown.Ui.RunUntil(() => letter.Line.Length > 0, StageMachineTests.Limit));
            Assert.AreEqual("The letter couldn't be saved. Cover letter.txt is open in another program. Close it there, then try again.", letter.Line);
        }

        Assert.AreEqual("Another letter", File.ReadAllText(shown.File));
        shown.PickerFails = true;
        shown.Press(letter.SaveCommand);
        Assert.AreEqual("The letter couldn't be saved. No picker.", letter.Line);
        Assert.IsTrue(letter.HasUnkeptChanges);
    }

    // The panel over a page's values of the test's own.
    private sealed class Shown
    {
        public Shown(string folder)
        {
            Folder = folder;
            Services.CurrentAssistant = FakeOnlineServices.Claude;
            Services.AsksBeforeSending.Add(AssistantService.CoverLetterFeature);
            Assistant.Answer = _ => Task.FromResult(new AssistantReply { Text = Letter });
            Input = new CoverLetterInput(
                new CoverLetterPage(" Anchoring in the Everyday ", " Example Letters ", "Article", ["anchoring", " ", " judgment "], " First line.\nSecond line.\r\n"),
                name => name == "Example Letters" ? Facts : string.Empty);
            Adapter = new CoverLetterStage(
                Services,
                Input,
                text =>
                {
                    Copied.Add(text);
                    return Task.FromResult(ClipboardTakes);
                },
                name =>
                {
                    Suggested.Add(name);
                    return PickerFails ? throw new InvalidOperationException("No picker.") : Task.FromResult(File);
                },
                () => Assistant);
            Machine = Ui.Enter(() => new StageViewModel(Adapter, Services, new ManualTicker(), new ManualDebouncer()));
            Adapter.Attach(Machine);
        }

        public string Folder { get; }

        public InterfaceThread Ui { get; } = new();

        public FakeOnlineServices Services { get; } = new();

        public FakeAssistant Assistant { get; } = new();

        public CoverLetterInput Input { get; }

        public CoverLetterStage Adapter { get; }

        public StageViewModel Machine { get; }

        public List<string> Copied { get; } = [];

        public List<string> Suggested { get; } = [];

        public bool ClipboardTakes { get; set; } = true;

        public string? File { get; set; }

        public bool PickerFails { get; set; }

        public void Press(System.Windows.Input.ICommand command) => Ui.Do(() => command.Execute(null));

        public void Send()
        {
            Press(Machine.RunCommand);
            Press(Machine.SendCommand);
        }

        public CoverLetterDraft Draft()
        {
            Send();
            Assert.IsTrue(Ui.RunUntil(() => Machine.Step == StageStep.Review, StageMachineTests.Limit), $"{Machine.Step}: {Machine.StatusLine}");
            Assert.AreSame(Adapter.Letter, Machine.Review!.ExtraPart);
            return Adapter.Letter!;
        }

        public string SendToFailure()
        {
            Send();
            Assert.IsTrue(Ui.RunUntil(() => Machine.Step == StageStep.Input, StageMachineTests.Limit), $"{Machine.Step}: {Machine.StatusLine}");
            return Machine.StatusLine;
        }
    }
}
