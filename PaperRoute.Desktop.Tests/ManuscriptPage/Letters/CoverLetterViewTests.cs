using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Stage;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Letters;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Letters;

// Draft Cover Letter in the real window, headless, on the example written to
// the test's own temporary folder (#422, build 7, ASSISTCOVER): by keyboard
// from the button to the letter copied and saved to a file, through the
// core's own client and gate over a handler that answers for the service (no
// request leaves the process), with a made-up key in the test's own key
// store; Esc over a changed letter; and nothing of it while the assistant is
// off.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class CoverLetterViewTests : KeyStoreDoubleTests
{
    private const string Doi = "10.5555/example.anchoring";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void ByKeyboardFromTheButtonToTheFile()
    {
        Store().Save(ProtectedKeyStore.Anthropic, MadeUpKeys.Claude);
        var web = new FakeAssistantServer { Answer = () => FakeAssistantServer.Claude(CoverLetterStageTests.Letter) };
        OnlineAccess.InnerHandlerFactory = () => web;
        string file = Path.Combine(Root, "Saved letter.txt");
        string before;
        string said;
        Guid id;
        using (DiskLibrarySession session = OpenOn(out Manuscript record))
        {
            id = record.Id;
            before = JsonSerializer.Serialize(record);
            said = Headless.Run(() =>
            {
                var text = new StringBuilder();
                using PageWindow window = Show(session, record, ThemeVariant.Light);
                window.Board.Shell.WindowDialogs = new SavePicker(file);
                Button button = window.Part<Button>("DraftCoverLetter");
                Assert.IsTrue(button.IsEffectivelyVisible && button.IsEffectivelyEnabled, Drafting(window).WhyOff);
                Assert.AreEqual("Draft Cover Letter...", button.Content);
                button.Focus(NavigationMethod.Tab);
                window.Press(Key.Enter);
                Settle();

                StagePanel panel = window.Part<StagePanel>("CoverLetterPanel");
                StageViewModel model = Drafting(window).Panel!;
                Assert.IsTrue(BoardWindow.WaitFor(() => model.StatusLine.Length == 0, StageMachineTests.Limit), model.StatusLine);
                Assert.AreEqual("CoverLetter.Journal", window.FocusedId, "The keyboard is not in the journal's box.");
                Assert.AreEqual((record.TargetJournal, record.Title), (Shown<TextBox>(panel, "JournalBox").Text, Shown<TextBox>(panel, "LetterTitleBox").Text));
                foreach ((string name, string words) in new[] { ("JournalBox", "Journal"), ("LetterTitleBox", "Title"), ("KeywordsBox", "Keywords (comma-separated)"), ("AbstractBox", "Abstract"), ("SentBox", "What Draft will send") })
                {
                    Assert.AreEqual(words, AutomationProperties.GetName(Shown<TextBox>(panel, name)));
                }

                // The labels' letters go to their boxes; Enter in the abstract is a new line.
                foreach ((Key key, PhysicalKey physical, string box) in new[] { (Key.T, PhysicalKey.T, "LetterTitleBox"), (Key.K, PhysicalKey.K, "KeywordsBox"), (Key.J, PhysicalKey.J, "JournalBox"), (Key.A, PhysicalKey.A, "AbstractBox") })
                {
                    Alt(window, key, physical);
                    Assert.AreSame(Shown<TextBox>(panel, box), window.Focused, $"Alt+{key} went to {window.FocusedId}.");
                }

                window.Press(Key.Enter);
                Assert.AreEqual(StageStep.Input, model.Step, "Enter in the abstract ran it.");
                Shown<TextBox>(panel, "AbstractBox").Text = "Typed for this letter.";
                Picture(window, "coverletter-before");
                text.AppendLine(Everything(window, model));

                // Enter in a box of one line drafts; Before Sending asks first.
                Shown<TextBox>(panel, "JournalBox").Focus(NavigationMethod.Tab);
                window.Press(Key.Enter);
                Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Consent, StageMachineTests.Limit), model.StatusLine);
                Settle();
                string shown = Shown<TextBox>(panel, "ConsentBox").Text!;
                Assert.Contains("Typed for this letter.", shown);
                Assert.AreEqual("PaperRoute will send this to Claude at api.anthropic.com, using your Anthropic key:", Shown<TextBlock>(panel, "StageStatus").Text);
                Assert.AreEqual("Stage.CancelSend", window.FocusedId);
                AssertInSight(panel, "ConsentHeading", "StageStatus", "CancelSendButton", "SendButton");
                Assert.IsEmpty(web.Requests, "Something was sent before Send.");
                Picture(window, "coverletter-asking");
                text.AppendLine(Everything(window, model));

                window.Press(Key.Tab);
                window.Press(Key.Enter);
                Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
                Settle();
                (string address, string body, string key) sent = web.Requests.Single();
                Assert.AreEqual(("POST https://api.anthropic.com/v1/messages", MadeUpKeys.Claude), (sent.address, sent.key));
                AssertSentIsShown(shown, sent.body);

                // The letter has the keyboard, its caret at the start, and is
                // read as a text to edit.
                TextBox letter = Shown<TextBox>(panel, "LetterBox");
                Assert.AreSame(letter, window.Focused, $"The keyboard is on {window.FocusedId}, not in the letter.");
                Assert.AreEqual((0, string.Empty), (letter.CaretIndex, letter.SelectedText));
                AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(letter);
                Assert.AreEqual(("Cover letter to edit", AutomationControlType.Edit), (peer.GetName(), peer.GetAutomationControlType()));
                Assert.IsFalse(peer.GetProvider<IValueProvider>()!.IsReadOnly);
                Assert.AreEqual("AI suggestion from Claude (claude-opus-5-5): a starting point to rewrite. Fill in the [bracketed] parts.", peer.GetHelpText());
                Keyboard.Type(window.Window, "Draft. ");
                window.Press(Key.Enter);
                Assert.StartsWith("Draft. " + Environment.NewLine, letter.Text!);
                Picture(window, "coverletter-letter");
                text.AppendLine(Everything(window, model));

                // Tab to Copy, then to Save As...; each keeps the keyboard.
                window.Press(Key.Tab);
                Assert.AreEqual("CoverLetter.Copy", window.FocusedId);
                window.Press(Key.Enter);
                Assert.IsTrue(BoardWindow.WaitFor(() => LetterLine(panel) == "Copied.", StageMachineTests.Limit), LetterLine(panel));
                Settle();
                AssertInSight(panel, "LetterLine", "CopyLetter");
                Assert.AreEqual((letter.Text, "CoverLetter.Copy"), (Clipboard(window), window.FocusedId));
                window.Press(Key.Tab);
                Assert.AreEqual("CoverLetter.Save", window.FocusedId);
                window.Press(Key.Enter);
                Assert.IsTrue(BoardWindow.WaitFor(() => LetterLine(panel) == "Saved as Saved letter.txt.", StageMachineTests.Limit), LetterLine(panel));
                Settle();
                Assert.AreEqual((letter.Text, "CoverLetter.Save"), (File.ReadAllText(file), window.FocusedId));
                text.AppendLine(Everything(window, model));

                window.Press(Key.Escape);
                Settle();
                Assert.IsFalse(Drafting(window).IsOpen, "Esc did not close a letter that was saved.");
                Assert.AreSame(button, window.Focused, $"The keyboard is on {window.FocusedId}, not back on the button.");
                Assert.IsFalse(window.Page.HasUnsavedWork);
                return text.AppendLine(window.Board.Shell.Notice).ToString();
            });
        }

        // The key: not in the window, and in no file as text; the record as it was.
        Assert.IsFalse(said.Contains(MadeUpKeys.Claude, StringComparison.Ordinal), "The key is shown.");
        IReadOnlyList<string> files = FilesHolding(MadeUpKeys.Claude);
        Assert.IsEmpty(files, "A file holds the key as text: " + string.Join(", ", files));
        using DiskLibrarySession again = OpenExample();
        Assert.AreEqual(before, JsonSerializer.Serialize(again.Manuscripts.Single(item => item.Id == id)), "The manuscript changed.");
    }

    // Esc in the letter or on any button of the panel, over changes neither
    // copied nor saved, says so and closes nothing; Close closes. The page's Save, from
    // another section, leads back to the letter.
    [TestMethod]
    public void EscKeepsAChangedLetterAndSaveLeadsToIt()
    {
        using DiskLibrarySession session = OpenOn(out Manuscript record);
        Headless.Run(() =>
        {
            using PageWindow window = Show(session, record, ThemeVariant.Dark);
            StageViewModel model = Draft(window);
            StagePanel panel = window.Part<StagePanel>("CoverLetterPanel");
            TextBox letter = Shown<TextBox>(panel, "LetterBox");
            Keyboard.Type(window.Window, "Kept. ");
            var draft = (CoverLetterDraft)model.Review!.ExtraPart!;
            foreach (Control at in (Control[])[letter, .. new[] { "CloseReviewButton", "BackButton", "SaveLetter", "CopyLetter" }.Select(name => Shown<Button>(panel, name))])
            {
                draft.Line = string.Empty;
                at.Focus(NavigationMethod.Tab);
                window.Press(Key.Escape);
                Settle();
                Assert.AreEqual(
                    (true, "Your changes to the letter are not copied or saved. Copy or save it, or choose Close to close it without them."),
                    (model.IsOpen, LetterLine(panel)));
                Assert.StartsWith("Kept. ", letter.Text!);
                AssertInSight(panel, "LetterLine");
            }

            Picture(window, "coverletter-notkept-dark");
            draft.Line = string.Empty;
            window.ClickTab("Overview");
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Settle();
            Settle();
            Assert.AreEqual((ReadinessSection.SectionKey, "CoverLetter.Letter"), (window.Page.SelectedSection!.Key, window.FocusedId));
            Assert.StartsWith("Your changes to the letter", LetterLine(panel));
            AssertInSight(panel, "LetterLine");

            Button close = Shown<Button>(panel, "CloseReviewButton");
            Assert.AreEqual("Close", close.Content);
            close.Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            Settle();
            Assert.IsFalse(Drafting(window).IsOpen || window.Page.HasUnsavedWork);
            Assert.AreEqual(CoverLetterDrafting.Opener, window.FocusedId);
            return true;
        });
    }

    // Draft Again: the details as they were left, the keyboard on Draft; the
    // button pressed again while the panel is open leads into it.
    [TestMethod]
    public void DraftAgainKeepsTheDetails()
    {
        using DiskLibrarySession session = OpenOn(out Manuscript record);
        Headless.Run(() =>
        {
            using PageWindow window = Show(session, record, ThemeVariant.Light);
            StageViewModel model = Draft(window, title: "Typed in the panel");
            StagePanel panel = window.Part<StagePanel>("CoverLetterPanel");
            Button again = Shown<Button>(panel, "BackButton");
            Assert.AreEqual("Draft Again", AutomationProperties.GetName(again));
            again.Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            Settle();
            Assert.AreEqual((StageStep.Input, "Change any details if you like, then choose Draft.", "Stage.Run"), (model.Step, model.StatusLine, window.FocusedId));
            Assert.AreEqual("Typed in the panel", Shown<TextBox>(panel, "LetterTitleBox").Text);
            Assert.AreEqual(record.Title, window.Page.Copy.Working.Title, "The page's title changed.");

            window.Part<Button>("DraftCoverLetter").Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            Settle();
            Assert.AreEqual("CoverLetter.Journal", window.FocusedId);
            Assert.AreSame(model, Drafting(window).Panel);
            return true;
        });
    }

    // What the panel says is in sight at 1000 x 700, where its steps are
    // taller than the page shows: who drafted a long letter, a file that
    // could not be written, and why a run failed. Alt+C and Alt+S copy and
    // save from the letter, and Alt+A drafts again.
    [TestMethod]
    public void WhatThePanelSaysIsInSight()
    {
        using DiskLibrarySession session = OpenOn(out Manuscript record);
        Headless.Run(() =>
        {
            using PageWindow window = Show(session, record, ThemeVariant.Light);
            window.Board.Shell.WindowDialogs = new SavePicker(Path.Combine(Root, "no such folder", "Letter.txt"));
            string answer = string.Join("\n\n", Enumerable.Range(1, 30).Select(number => $"Paragraph {number}."));
            var assistant = new FakeAssistant { Answer = _ => Task.FromResult(new AssistantReply { Text = answer, Truncated = true }) };
            StageViewModel model = Draft(window, assistant: assistant);
            StagePanel panel = window.Part<StagePanel>("CoverLetterPanel");
            Assert.AreEqual("The answer was cut short.", model.StatusLine);
            AssertInSight(panel, "StageStatus", "LetterIntro");

            Alt(window, Key.S, PhysicalKey.S);
            Assert.IsTrue(BoardWindow.WaitFor(() => LetterLine(panel).Length > 0, StageMachineTests.Limit), "Alt+S did not save.");
            Settle();
            Assert.StartsWith("The letter couldn't be saved. ", LetterLine(panel));
            AssertInSight(panel, "LetterLine");
            Alt(window, Key.C, PhysicalKey.C);
            Assert.IsTrue(BoardWindow.WaitFor(() => LetterLine(panel) == "Copied.", StageMachineTests.Limit), LetterLine(panel));

            Alt(window, Key.A, PhysicalKey.A);
            Assert.AreEqual((StageStep.Input, "Stage.Run"), (model.Step, window.FocusedId));
            AssertInSight(panel, "StageStatus");
            assistant.Answer = _ => Task.FromException<AssistantReply>(new AssistantException("The service said no."));
            window.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => model.StatusLine == "The service said no.", StageMachineTests.Limit), $"{model.Step}: {model.StatusLine}");
            Settle();
            Assert.AreEqual((StageStep.Input, "Stage.Run"), (model.Step, window.FocusedId));
            AssertInSight(panel, "StageStatus");
            Picture(window, "coverletter-failed");
            return true;
        });
    }

    [TestMethod]
    public void WithTheAssistantOffThePageShowsNothingOfIt()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript record = session.Manuscripts.Single(item => item.Metadata.Doi == Doi);
        Headless.Run(() =>
        {
            using PageWindow window = Show(session, record, ThemeVariant.Light);
            Assert.IsFalse(window.Part<Button>("DraftCoverLetter").IsEffectivelyVisible || window.Part<TextBlock>("CoverLetterWhyOff").IsEffectivelyVisible);
            Assert.IsFalse(window.View.GetVisualDescendants().OfType<StagePanel>().Any(panel => panel.IsEffectivelyVisible));
            Assert.IsTrue(window.Part<TextBlock>("TabSummary").IsEffectivelyVisible);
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
            ("before", CoverLetterSurfaces.Before),
            ("asking", CoverLetterSurfaces.Asking),
            ("letter", CoverLetterSurfaces.Letter),
        })
        {
            foreach (ThemeCase themeCase in (ThemeCase[])[ThemeCase.Light, ThemeCase.Dark, ThemeCase.Hcblack])
            {
                List<string> wrong = Sweep.Show(new SweepSubject("Stage/CoverLetter-" + step, TargetSurfaceCatalog.ExampleLibrary, 1000, 700, create), themeCase, (window, view) =>
                {
                    StagePanel panel = view.GetVisualDescendants().OfType<StagePanel>().Single(shown => shown.IsEffectivelyVisible);
                    Easing.WaitUntilSteady(window);
                    Pictures.Save(window, $"coverletter-1000x700-{step}-{themeCase.Name.ToLowerInvariant()}", TestContext);
                    double right = panel.TranslatePoint(new Point(panel.Bounds.Width, 0), window)!.Value.X;
                    Assert.IsLessThanOrEqualTo(window.ClientSize.Width, right, "The panel is wider than the window.");
                    List<string> found = [];
                    foreach (Control control in panel.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible && control.FindAncestorOfType<TextBox>() is null))
                    {
                        string what = $"{step}, {themeCase}: {control.GetType().Name} {control.Name} {(control as TextBlock)?.Text}";
                        if (control is Button or TextBlock or TextBox && control.TranslatePoint(new Point(control.Bounds.Width, 0), window) is { } edge && edge.X > right + 0.5)
                        {
                            found.Add(what + " is cut at the side");
                        }

                        if (control is Button or TextBox && control.Focusable && control.TemplatedParent is null)
                        {
                            string name = ControlAutomationPeer.CreatePeerForElement(control).GetName();
                            if (string.IsNullOrWhiteSpace(name) || name.Contains('_', StringComparison.Ordinal) || control.Bounds.Height < 24)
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

    // What the request holds is what Before Sending showed, and nothing else
    // of the library: no author's name, and not the key.
    private static void AssertSentIsShown(string shown, string body)
    {
        using JsonDocument sent = JsonDocument.Parse(body);
        string instructions = Strings(sent.RootElement).Single(text => text.StartsWith("You draft", StringComparison.Ordinal) || text.Contains("cover letter", StringComparison.OrdinalIgnoreCase));
        string details = Strings(sent.RootElement).Single(text => text.StartsWith("Journal: ", StringComparison.Ordinal));
        Assert.Contains(instructions, shown, "Instructions were sent that Before Sending does not show.");
        Assert.Contains(details, shown, "Details were sent that Before Sending does not show.");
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
    private static string Everything(PageWindow window, StageViewModel model) =>
        string.Join('\n', new[] { BoardWindow.ShownText(window.View), model.WhatIsSent, model.StatusLine, model.Lead }
            .Concat(window.View.GetVisualDescendants().OfType<TextBox>().Select(box => box.Text)));

    private void Picture(PageWindow window, string name)
    {
        Easing.WaitUntilSteady(window.Window);
        Pictures.Save(window.Window, name, TestContext);
    }

    private static void Alt(PageWindow window, Key key, PhysicalKey physical)
    {
        window.Window.KeyPress(key, RawInputModifiers.Alt, physical, key.ToString().ToLowerInvariant());
        window.Window.KeyRelease(key, RawInputModifiers.Alt, physical, key.ToString().ToLowerInvariant());
        Settle();
    }

    private static string LetterLine(StagePanel panel) => Shown<TextBlock>(panel, "LetterLine").Text ?? string.Empty;

    // Each part named lies whole in what the page's section shows.
    private static void AssertInSight(StagePanel panel, params string[] names)
    {
        ScrollViewer pane = panel.FindAncestorOfType<ScrollViewer>() ?? throw new AssertFailedException("The section does not scroll.");
        foreach (string name in names)
        {
            Control part = Shown<Control>(panel, name);
            double top = part.TranslatePoint(default, pane)!.Value.Y;
            Assert.IsTrue(top >= -0.5 && top + part.Bounds.Height <= pane.Viewport.Height + 0.5, $"{name} is at {top:0} to {top + part.Bounds.Height:0} of {pane.Viewport.Height:0}.");
        }
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    private static string? Clipboard(PageWindow window)
    {
        Task<string?> text = window.Window.Clipboard!.TryGetTextAsync();
        Assert.IsTrue(BoardWindow.WaitFor(() => text.IsCompleted, StageMachineTests.Limit), "The clipboard did not answer.");
        return text.Result;
    }

    private static CoverLetterDrafting Drafting(PageWindow window) => window.Page.Sections.OfType<ReadinessSection>().Single().CoverLetter;

    // The panel opened and a letter drafted by a model on this computer, the
    // test's own, which is not asked about.
    private static StageViewModel Draft(PageWindow window, string? title = null, FakeAssistant? assistant = null)
    {
        assistant ??= new FakeAssistant { Answer = _ => Task.FromResult(new AssistantReply { Text = CoverLetterStageTests.Letter }) };
        Drafting(window).AssistantSource = () => assistant;
        AssistantSettings setup = window.Board.Shell.Navigator is Navigator navigator ? navigator.Services.Session.Settings.OnlineServices.Assistant : throw new AssertFailedException("The navigator is not the app's.");
        setup.Provider = AssistantProvider.Compatible;
        setup.Endpoint = "http://localhost:11434/v1";
        setup.EndpointModel = "example-model";
        Task<bool> kept = navigator.Services.Online.SaveSettingsAsync();
        Assert.IsTrue(BoardWindow.WaitFor(() => kept.IsCompleted, StageMachineTests.Limit) && kept.Result, "The gate did not take the settings.");
        window.Part<Button>("DraftCoverLetter").Focus(NavigationMethod.Tab);
        window.Press(Key.Enter);
        Settle();
        StageViewModel model = Drafting(window).Panel ?? throw new AssertFailedException("The panel did not open: " + Drafting(window).WhyOff);
        if (title is not null)
        {
            Shown<TextBox>(window.Part<StagePanel>("CoverLetterPanel"), "LetterTitleBox").Text = title;
        }

        window.Press(Key.Enter);
        Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), $"{model.Step}: {model.StatusLine}");
        Settle();
        Assert.AreEqual("CoverLetter.Letter", window.FocusedId);
        return model;
    }

    // The example with the assistant on, as Claude.
    private DiskLibrarySession OpenOn(out Manuscript record)
    {
        DiskLibrarySession session = OpenExample();
        session.Settings.OnlineServices.Assistant.Enabled = true;
        session.Settings.OnlineServices.Assistant.Provider = AssistantProvider.Claude;
        record = session.Manuscripts.Single(item => item.Metadata.Doi == Doi);
        return session;
    }

    private static PageWindow Show(ILibrarySession session, Manuscript record, ThemeVariant theme)
    {
        PageWindow window = PageWindow.Show(session, variant: theme, width: 1000, height: 700);
        window.Go(new PageRequest(PageKey.Manuscript, record.Id, ReadinessSection.SectionKey));
        Settle();
        return window;
    }

    private static T Shown<T>(Control within, string name)
        where T : Control =>
        within.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name && control.IsEffectivelyVisible)
        ?? throw new AssertFailedException($"The panel shows no {typeof(T).Name} named {name}.");

    // The window's save picker, which gives the path set.
    private sealed class SavePicker(string path) : IWindowDialogs
    {
        public Task<string?> ChooseCoverLetterFileAsync(string suggestedName) => Task.FromResult<string?>(path);
    }
}
