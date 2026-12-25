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
using PaperRoute.Desktop.Journals;
using PaperRoute.Desktop.Stage;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.Journals;

// Read Author Instructions and Before Sending in the real window, headless,
// on the example written to the test's own temporary folder (#422, build 7,
// ASSISTBASE): by keyboard from the checklist's button to the disk, through
// the core's own client and gate over a handler that answers for the service
// (no request leaves the process), with a made-up key in the test's own key
// store; nothing before Send; and nothing of it while the assistant is off.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class AuthorInstructionsViewTests : KeyStoreDoubleTests
{
    private const string Name = "Example Instructions Letters";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void ByKeyboardFromTheChecklistToTheDisk()
    {
        Store().Save(ProtectedKeyStore.Anthropic, MadeUpKeys.Claude);
        var web = new FakeAssistantServer();
        OnlineAccess.InnerHandlerFactory = () => web;
        Guid id;
        string said;
        using (DiskLibrarySession session = OpenWith(out id, on: true))
        {
            said = Headless.Run(() =>
            {
                var text = new StringBuilder();
                using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1000, 700);
                (JournalsView view, JournalsViewModel page) = Show(board);
                page.Editor.Publisher = "Typed Society";
                Button button = Find<Button>(view, "ReadAuthorInstructions");
                Assert.IsTrue(button.IsEffectivelyVisible && button.IsEffectivelyEnabled, page.WhyNoReadInstructions);
                Assert.AreEqual("Read Author Instructions...", button.Content);
                button.Focus(NavigationMethod.Tab);
                board.Press(Key.Enter);
                Settle();

                StagePanel panel = Find<StagePanel>(view, "StagePanel");
                StageViewModel model = page.Stage.Panel ?? throw new AssertFailedException("The panel did not open: " + page.WhyNoReadInstructions);
                Assert.IsTrue(BoardWindow.WaitFor(() => model.StatusLine.Length == 0, StageMachineTests.Limit), model.StatusLine);
                TextBox paste = Shown<TextBox>(panel, "PasteBox");
                Assert.AreSame(paste, board.Focused(), $"The keyboard is on {board.Focused()}, not in the box to paste in.");
                Assert.AreEqual("Paste the author instructions", AutomationProperties.GetName(paste));
                Assert.AreEqual("Article type", AutomationProperties.GetName(Shown<TextBox>(panel, "ArticleTypeBox")));
                Assert.AreEqual("Open the author instructions for " + Name, AutomationProperties.GetName(Shown<Button>(panel, "OpenInstructions")));
                Assert.IsFalse(panel.FindControl<Button>("RunButton")!.IsEffectivelyEnabled, "Read Instructions is on with nothing pasted.");
                paste.Text = FakeAssistant.Texts.Instructions;

                // The labels' letters go to their boxes; Enter is a new line.
                board.Window.KeyPress(Key.T, RawInputModifiers.Alt, PhysicalKey.T, "t");
                Settle();
                Assert.AreSame(Shown<TextBox>(panel, "ArticleTypeBox"), board.Focused(), $"Alt+T went to {board.Focused()}.");
                board.Window.KeyTextInput("Research article");
                board.Window.KeyPress(Key.P, RawInputModifiers.Alt, PhysicalKey.P, "p");
                Settle();
                Assert.AreSame(paste, board.Focused(), $"Alt+P went to {board.Focused()}.");
                board.Press(Key.Enter);
                Settle();
                Assert.AreEqual(StageStep.Input, model.Step, "Enter in the pasted text ran it.");
                paste.Text = FakeAssistant.Texts.Instructions;
                Picture(board, "authorinstructions-before");
                text.AppendLine(Everything(view, model));

                Shown<Button>(panel, "RunButton").Focus(NavigationMethod.Tab);
                board.Press(Key.Enter);
                Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Consent, StageMachineTests.Limit), model.StatusLine);
                Settle();
                TextBox sentBox = Shown<TextBox>(panel, "ConsentBox");
                string shown = sentBox.Text!;
                Assert.Contains("Article type: Research article", shown);
                Assert.AreSame(panel.FindControl<Button>("CancelSendButton"), board.Focused(), $"The keyboard is on {board.Focused()}, not on Cancel.");
                Assert.AreEqual("PaperRoute will send this to Claude at api.anthropic.com, using your Anthropic key:", Shown<TextBlock>(panel, "StageStatus").Text);
                Assert.IsEmpty(web.Requests, "Something was sent before Send.");
                Picture(board, "authorinstructions-asking");
                text.AppendLine(Everything(view, model));

                board.Press(Key.Tab);
                Assert.AreSame(panel.FindControl<Button>("SendButton"), board.Focused(), $"Tab went to {board.Focused()}, not to Send.");
                board.Press(Key.Enter);
                Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
                Settle();
                (string address, string body, string key) = web.Requests.Single();
                Assert.AreEqual(("POST https://api.anthropic.com/v1/messages", MadeUpKeys.Claude), (address, key));
                AssertSentIsShown(shown, body);

                UseRow? first = (board.Focused() as StageUseItem)?.DataContext as UseRow;
                Assert.AreEqual("Main text of at most 8,000 words", first?.Text, $"The keyboard is on {board.Focused()}.");
                TextBox source = Shown<TextBox>(panel, "SourceBox");
                Assert.AreEqual("Research articles should not exceed 8,000 words, including references.", source.SelectedText, "The requirement's words are not marked in the text.");
                board.Press(Key.Space);
                board.Press(Key.Down);
                Settle();
                Assert.AreEqual("Structured abstract of at most 250 words", Shown<TextBox>(panel, "RequirementBox").Text);
                Assert.AreEqual("Each manuscript must include a structured abstract of no more than 250 words.", Shown<TextBox>(panel, "SourceBox").SelectedText);
                Shown<TextBox>(panel, "RequirementBox").Text = "Structured abstract, 250 words";
                Picture(board, "authorinstructions-review");
                text.AppendLine(Everything(view, model));
                Assert.IsEmpty(page.Editor.Requirements.Rows, "The checklist changed before Add.");

                Button apply = Shown<Button>(panel, "ApplyButton");
                Assert.AreEqual("Add 3 Requirements", apply.Content);
                apply.Focus(NavigationMethod.Tab);
                board.Press(Key.Enter);
                Assert.IsTrue(BoardWindow.WaitFor(() => !page.Stage.IsOpen, StageMachineTests.Limit), model.StatusLine);
                Settle();
                Assert.HasCount(3, page.Editor.Requirements.Rows);
                Assert.IsTrue(board.Focused() is Button { Name: "EditRequirement", DataContext: RequirementRow row } && row == page.Editor.Requirements.Rows[0], $"The keyboard is on {board.Focused()}, not on the first requirement added.");
                Assert.IsEmpty(session.AuthorLibrary!.Journals.Single(journal => journal.Id == id).ReadinessChecklistTemplate, "The library changed before the journal's Save.");
                Assert.AreEqual("Typed Society", page.Editor.Publisher);

                page.SaveJournalCommand.Execute(null);
                Assert.IsTrue(BoardWindow.WaitFor(() => !session.IsWorking && !page.Editor.IsEdited, StageMachineTests.Limit), "The journal was not saved.");
                Settle();
                Picture(board, "authorinstructions-saved");
                return text.AppendLine(board.Shell.Notice).ToString();
            });
        }

        // The key: not in the window, and in no file as text.
        Assert.IsFalse(said.Contains(MadeUpKeys.Claude, StringComparison.Ordinal), "The key is shown.");
        IReadOnlyList<string> files = FilesHolding(MadeUpKeys.Claude);
        Assert.IsEmpty(files, "A file holds the key as text: " + string.Join(", ", files));

        using DiskLibrarySession again = OpenExample();
        JournalRecord saved = again.AuthorLibrary!.Journals.Single(journal => journal.Id == id);
        Assert.AreEqual("Typed Society", saved.Publisher);
        CollectionAssert.AreEqual(
            new[]
            {
                ("Structured abstract, 250 words", "Manuscript", true, "Each manuscript must include a structured abstract of no more than 250 words.", 10),
                ("Data availability statement", "Compliance", true, "A data availability statement is required for all articles.", 20),
                ("Follow a reporting guideline", "Compliance", false, "Authors are encouraged to follow the relevant reporting guideline, such as CONSORT or PRISMA.", 30),
            },
            saved.ReadinessChecklistTemplate.Select(item => (item.Title, item.Category, item.IsRequired, item.Description, item.SortOrder)).ToArray());
        AssistantSuggestion from = saved.ReadinessChecklistTemplate[0].Suggestion!;
        Assert.AreEqual(("author-instructions", "Claude", "claude-opus-5-5"), (from.Feature, from.Provider, from.Model));
    }

    // Esc goes back from Before Sending, stops a run and closes the panel at
    // rest; the text stays until then, and nothing is added. "Don't ask
    // again" sends the next one at once.
    [TestMethod]
    public void EscGoesBackAndNothingIsLost()
    {
        Store().Save(ProtectedKeyStore.Anthropic, MadeUpKeys.Claude);
        var web = new FakeAssistantServer { Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        OnlineAccess.InnerHandlerFactory = () => web;
        using DiskLibrarySession session = OpenWith(out _, on: true);
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Dark, 1000, 700);
            (JournalsView view, JournalsViewModel page) = Show(board);
            Button button = Find<Button>(view, "ReadAuthorInstructions");
            button.Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            Settle();
            StageViewModel model = page.Stage.Panel!;
            StagePanel panel = Find<StagePanel>(view, "StagePanel");
            Shown<TextBox>(panel, "PasteBox").Text = FakeAssistant.Texts.Instructions;
            void Ask()
            {
                model.RunCommand.Execute(null);
                Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Consent, StageMachineTests.Limit), model.StatusLine);
                Settle();
            }

            Ask();
            Picture(board, "authorinstructions-asking-dark");
            board.Press(Key.Escape);
            Settle();
            Assert.AreEqual((StageStep.Input, "Nothing was sent."), (model.Step, model.StatusLine));
            Assert.IsEmpty(web.Requests);
            Assert.AreEqual(FakeAssistant.Texts.Instructions, Shown<TextBox>(panel, "PasteBox").Text);

            Ask();
            Shown<CheckBox>(panel, "DontAskBox").IsChecked = true;
            model.SendCommand.Execute(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => web.Requests.Count == 1, StageMachineTests.Limit), "Send sent nothing: " + model.StatusLine);
            Settle();
            Assert.AreEqual("Reading the instructions with Claude at api.anthropic.com...", model.StatusLine);
            board.Press(Key.Escape);
            Settle();
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Input, StageMachineTests.Limit));
            Assert.AreEqual("Stopped. Nothing was changed.", model.StatusLine);

            // A failure in 1.0.x's words; the text is still there.
            web.Hold = null;
            web.Answer = () => FakeAssistantServer.Json("{}", System.Net.HttpStatusCode.Unauthorized);
            model.RunCommand.Execute(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => web.Requests.Count == 2 && model.Step == StageStep.Input, StageMachineTests.Limit), "It asked again after Don't ask again: " + model.Step);
            Settle();
            Assert.AreEqual("Claude didn't accept the key. Check it in Settings > AI assistant. Nothing was changed.", model.StatusLine);
            Assert.AreEqual(FakeAssistant.Texts.Instructions, Shown<TextBox>(panel, "PasteBox").Text);

            board.Press(Key.Escape);
            Settle();
            Assert.IsFalse(page.Stage.IsOpen || page.Editor.IsEdited);
            Assert.AreSame(button, board.Focused(), $"The keyboard is on {board.Focused()}, not back on the button.");
            return true;
        });
    }

    // Enter and Esc in the boxes under the list are the edit's, as in the
    // grid's cells: a review half done is neither added nor closed by them.
    [TestMethod]
    public void EnterAndEscInARequirementsBoxesAreTheEdits()
    {
        Store().Save(ProtectedKeyStore.Anthropic, MadeUpKeys.Claude);
        using DiskLibrarySession session = OpenWith(out _, on: true);
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1000, 700);
            (JournalsView view, JournalsViewModel page) = Show(board);
            page.AssistantSource = () => new FakeAssistant();
            Find<Button>(view, "ReadAuthorInstructions").Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            Settle();
            StageViewModel model = page.Stage.Panel!;
            StagePanel panel = Find<StagePanel>(view, "StagePanel");
            Shown<TextBox>(panel, "PasteBox").Text = FakeAssistant.Texts.Instructions;
            model.RunCommand.Execute(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Consent, StageMachineTests.Limit), model.StatusLine);
            model.SendCommand.Execute(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
            Settle();

            foreach ((string name, Func<ProposedRequirement, string> kept) in new (string, Func<ProposedRequirement, string>)[]
            {
                ("RequirementBox", requirement => requirement.Title),
                ("CategoryBox", requirement => requirement.Category),
            })
            {
                var requirement = (ProposedRequirement)model.Review!.Rows[0].Detail!;
                TextBox box = Shown<TextBox>(panel, name);
                box.Focus(NavigationMethod.Tab);
                box.Text = "Kept 8,000";
                board.Press(Key.Enter);
                Settle();
                Assert.AreEqual((StageStep.Review, 0), (model.Step, page.Editor.Requirements.Rows.Count), $"Enter in {name} added the requirements.");
                Assert.AreSame(model.Review.Rows[0], (board.Focused() as StageUseItem)?.DataContext, $"Enter in {name} left the keyboard on {board.Focused()}.");
                Assert.AreEqual("Kept 8,000", kept(requirement));

                box.Focus(NavigationMethod.Tab);
                box.Text = "Typed by mistake";
                board.Press(Key.Escape);
                Settle();
                Assert.IsTrue(page.Stage.IsOpen, $"Esc in {name} closed the panel over an edit.");
                Assert.AreEqual(("Kept 8,000", "Kept 8,000"), (box.Text, kept(requirement)), $"Esc in {name} kept what was typed.");
                Assert.AreSame(box, board.Focused());
            }

            // With nothing to take back, Esc closes, and nothing is added.
            board.Press(Key.Escape);
            Settle();
            Assert.IsFalse(page.Stage.IsOpen || page.Editor.IsEdited);
            return true;
        });
    }

    [TestMethod]
    public void WithTheAssistantOffThePageShowsNothingOfIt()
    {
        using DiskLibrarySession session = OpenWith(out _, on: false);
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1000, 700);
            (JournalsView view, _) = Show(board);
            Assert.IsFalse(Find<Button>(view, "ReadAuthorInstructions").IsEffectivelyVisible || Find<TextBlock>(view, "ReadInstructionsLine").IsEffectivelyVisible);
            Assert.IsTrue(Find<Button>(view, "AddRequirement").IsEffectivelyVisible);
            return true;
        });
    }

    // The three steps in the window at 1000 x 700, in Light, Dark and a
    // contrast theme: nothing is cut at a side, and every part that takes the
    // keyboard has a name and is at least 24 px high.
    [TestMethod]
    public void TheStepsFitAThousandBySevenHundred()
    {
        foreach ((string step, Func<ILibrarySession?, Control> create) in new (string, Func<ILibrarySession?, Control>)[]
        {
            ("before", AuthorInstructionsSurfaces.Before),
            ("asking", AuthorInstructionsSurfaces.Asking),
            ("review", AuthorInstructionsSurfaces.Review),
        })
        {
            foreach (ThemeCase themeCase in (ThemeCase[])[ThemeCase.Light, ThemeCase.Dark, ThemeCase.Hcblack])
            {
                List<string> wrong = Sweep.Show(new SweepSubject("Stage/AuthorInstructions-" + step, TargetSurfaceCatalog.ExampleLibrary, 1000, 700, create), themeCase, (window, view) =>
                {
                    StagePanel panel = view.GetVisualDescendants().OfType<StagePanel>().Single();
                    Easing.WaitUntilSteady(window);
                    Pictures.Save(window, $"authorinstructions-1000x700-{step}-{themeCase.Name.ToLowerInvariant()}", TestContext);
                    double right = panel.TranslatePoint(new Point(panel.Bounds.Width, 0), window)!.Value.X;
                    Assert.IsLessThanOrEqualTo(window.ClientSize.Width, right, "The panel is wider than the window.");
                    List<string> found = [];
                    foreach (Control control in panel.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible))
                    {
                        string what = $"{step}, {themeCase}: {control.GetType().Name} {control.Name} {(control as TextBlock)?.Text}";
                        if (control is Button or TextBlock or TextBox or CheckBox or StageUseItem
                            && control.FindAncestorOfType<TextBox>() is null
                            && control.TranslatePoint(new Point(control.Bounds.Width, 0), window) is { } edge && edge.X > right + 0.5)
                        {
                            found.Add(what + " is cut at the side");
                        }

                        if (control is TextBlock { TextWrapping: Avalonia.Media.TextWrapping.NoWrap } line && line.TextLayout.WidthIncludingTrailingWhitespace > line.Bounds.Width + 1)
                        {
                            found.Add(what + " is clipped");
                        }

                        if (control is Button or TextBox or CheckBox or StageUseItem && control.Focusable && control.TemplatedParent is null)
                        {
                            string name = AutomationProperties.GetName(control) ?? (control as ContentControl)?.Content as string ?? string.Empty;
                            if (string.IsNullOrWhiteSpace(name) || control.Bounds.Height < 24)
                            {
                                found.Add($"{what} has the name \"{name}\" and is {control.Bounds.Height} high");
                            }
                        }
                    }

                    return found;
                });
                Assert.IsEmpty(wrong, string.Join(Environment.NewLine, wrong));
            }
        }
    }

    // What the request holds is what Before Sending showed: PaperRoute's
    // instructions and the person's text, and nothing else of the library.
    private static void AssertSentIsShown(string shown, string body)
    {
        using JsonDocument sent = JsonDocument.Parse(body);
        string all = string.Join("\n", Strings(sent.RootElement));
        string pasted = "Article type: Research article\n\n" + FakeAssistant.Texts.Instructions.Replace("\n", "\r\n", StringComparison.Ordinal);
        Assert.Contains(pasted, all, "The pasted text did not go as it was shown.");
        Assert.Contains(pasted, shown);
        string instructions = Strings(sent.RootElement).Single(text => text.StartsWith("You read the instructions for authors", StringComparison.Ordinal));
        Assert.Contains(instructions, shown, "Instructions were sent that Before Sending does not show.");
        Assert.IsFalse(all.Contains(Name, StringComparison.Ordinal) || all.Contains("Typed Society", StringComparison.Ordinal), "The journal's own record was sent.");
        Assert.IsFalse(body.Contains(MadeUpKeys.Claude, StringComparison.Ordinal), "The key is in the request's body.");
    }

    private static IEnumerable<string> Strings(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => [element.GetString()!],
        JsonValueKind.Object => element.EnumerateObject().SelectMany(property => Strings(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Strings),
        _ => [],
    };

    // Every text drawn or in a box, and the panel's own lines.
    private static string Everything(JournalsView view, StageViewModel model) =>
        string.Join('\n', new[] { BoardWindow.ShownText(view), model.WhatIsSent, model.StatusLine, model.Lead }
            .Concat(view.GetVisualDescendants().OfType<TextBox>().Select(box => box.Text)));

    private void Picture(BoardWindow board, string name)
    {
        Easing.WaitUntilSteady(board.Window);
        Pictures.Save(board.Window, name, TestContext);
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    // The example with one journal of the test's own, saved; the AI assistant
    // is Claude when it is on.
    private DiskLibrarySession OpenWith(out Guid id, bool on)
    {
        DiskLibrarySession session = OpenExample();
        var journal = new JournalRecord { Name = Name, AuthorInstructionsUrl = "https://journals.example.org/authors" };
        id = journal.Id;
        session.AuthorLibrary!.Journals.Add(journal);
        Assert.AreEqual(SaveOutcomeKind.Saved, session.SaveAuthorLibraryAsync(CancellationToken.None).GetAwaiter().GetResult().Kind, "The test's journal was not saved.");
        session.Settings.OnlineServices.Assistant.Enabled = on;
        session.Settings.OnlineServices.Assistant.Provider = AssistantProvider.Claude;
        return session;
    }

    private static (JournalsView View, JournalsViewModel Page) Show(BoardWindow board)
    {
        Task<bool> going = board.Shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Journals));
        Assert.IsTrue(BoardWindow.WaitFor(() => going.IsCompleted, StageMachineTests.Limit) && going.Result, "The page did not open.");
        Settle();
        JournalsView view = board.Window.GetVisualDescendants().OfType<JournalsView>().Single(shown => shown.IsEffectivelyVisible);
        var page = (JournalsViewModel)view.DataContext!;
        page.SelectedRow = page.Rows.Single(row => row.Text.EndsWith(Name, StringComparison.Ordinal));
        Settle();
        return (view, page);
    }

    private static T Find<T>(JournalsView view, string name)
        where T : Control =>
        view.FindControl<T>(name) ?? throw new AssertFailedException($"The Journals page has no {typeof(T).Name} named {name}.");

    private static T Shown<T>(Control within, string name)
        where T : Control =>
        within.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name && control.IsEffectivelyVisible)
        ?? throw new AssertFailedException($"The panel shows no {typeof(T).Name} named {name}.");
}
