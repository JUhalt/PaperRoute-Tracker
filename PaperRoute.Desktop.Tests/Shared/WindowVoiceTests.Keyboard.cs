using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Errors;
using PaperRoute.Desktop.Modal.DeleteManuscript;
using PaperRoute.Desktop.Modal.Question;
using PaperRoute.Desktop.Shared;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.Startup;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Board.CardActions;
using PaperRoute.ViewModels.Errors;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Shared;

// After the first listening with VoiceOver, 2026-12-26, and the faults of #629:
// words that come as the keyboard moves, or as a window opens, are said after
// the control on macOS; a drop-down list says what a key made of it; nothing is
// said of a line that has gone, and no count twice. What a reader then speaks is
// for the ear on each system.
// Limits of headless: HeadlessLimits.md
public sealed partial class WindowVoiceTests
{
    // Each window that asks or warns says its words once on macOS, not to be
    // talked over, and nothing where NVDA or Orca read its help text.
    [TestMethod]
    public void AWindowThatAsksSaysItsWordsOnMacOSAlone()
    {
        var ask = new AskedQuestion("Unsaved Changes", "Save your changes?", [new QuestionChoice("_Yes"), new QuestionChoice("_No")], 0, 1);
        var delete = new DeleteManuscriptViewModel("A paper");
        var restore = new RestoreConfirmationViewModel(new BackupInspection { ManuscriptCount = 3 });
        var error = new UnexpectedErrorViewModel(new InvalidOperationException("Made up."), true, "logs", true, "9.9.9", new DateTime(2026, 12, 26, 9, 0, 0));
        Func<Window>[] windows =
        [
            () => new QuestionWindow(ask),
            () => new DeleteManuscriptWindow(delete),
            () => new RestoreConfirmationWindow(restore),
            () => new UnexpectedErrorWindow(error, new RecordingOpenActions()),
        ];
        (string[] mac, string settings, string[] others) = Headless.Run(() =>
        {
            var shown = new List<Window>();
            List<string>[] Heard(bool afterControl) =>
            [
                .. windows.Select(make =>
                {
                    Window window = make();
                    shown.Add(window);
                    WindowVoice voice = window.FindControl<WindowVoice>("Voice")!;
                    voice.SaysLines = true;
                    voice.SaysAfterControl = afterControl;
                    List<string> heard = Listen(voice);
                    ControlAutomationPeer.CreatePeerForElement(voice).GetAutomationControlType();
                    window.Show();
                    return heard;
                }),
            ];

            try
            {
                List<string>[] other = Heard(afterControl: false);
                List<string>[] first = Heard(afterControl: true);
                Dispatcher.UIThread.RunJobs();
                Assert.IsTrue(first.All(heard => heard.Count == 0), "The words came with the window's title.");
                BoardWindow.WaitFor(() => first.All(heard => heard.Count > 0), s_limit);
                string live = string.Join(" ", shown.Skip(windows.Length).Select(window => AutomationProperties.GetLiveSetting(window.FindControl<WindowVoice>("Voice")!)).Distinct());
                return (first.Select(heard => string.Join(" | ", heard)).ToArray(), live, other.SelectMany(heard => heard).ToArray());
            }
            finally
            {
                shown.ForEach(window => window.Close());
            }
        });

        CollectionAssert.AreEqual(new[] { ask.Text, delete.Description, restore.Description, error.Description }, mac, string.Join(Environment.NewLine, mac));
        Assert.AreEqual("Assertive", settings);
        Assert.IsEmpty(others, "Said a second time with NVDA: " + string.Join(" | ", others));
    }

    // VoiceOver is told of nothing in a window it has not read yet: the words
    // wait a little for it, and are not lost.
    [TestMethod]
    public void AQuestionWaitsForAReaderThatIsLate()
    {
        (int early, string late) = Headless.Run(() =>
        {
            var ask = new AskedQuestion("Unsaved Changes", "Save your changes?", [new QuestionChoice("_Yes")], 0, 0);
            Window[] windows = [new QuestionWindow(ask), new QuestionWindow(ask)];
            try
            {
                List<string>[] heard = [.. windows.Select(window =>
                {
                    WindowVoice voice = window.FindControl<WindowVoice>("Voice")!;
                    voice.SaysLines = true;
                    voice.SaysAfterControl = true;
                    window.Show();
                    return Listen(voice);
                })];
                ControlAutomationPeer.CreatePeerForElement(windows[0].FindControl<WindowVoice>("Voice")!).GetAutomationControlType();
                BoardWindow.WaitFor(() => heard[0].Count > 0, s_limit);
                int unread = heard[1].Count;
                BoardWindow.WaitFor(() => heard[1].Count > 0, s_limit);
                return (unread, string.Join(" | ", heard[1]));
            }
            finally
            {
                Array.ForEach(windows, window => window.Close());
            }
        });

        Assert.AreEqual(0, early, "The question was said to a reader that had not come yet.");
        Assert.AreEqual("Save your changes?", late);
    }

    // A manuscript that opens moves the keyboard to its tab, and VoiceOver said
    // the tab alone: the name comes after it. With the keyboard where it was,
    // the name is all there is to say, and it is said at once.
    [TestMethod]
    public void OnMacOSAPagesNameComesAfterTheControl()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        (string atOnce, string focus, string later, string stayed) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            WindowVoice voice = Voice(board.Window);
            voice.SaysAfterControl = true;
            ControlAutomationPeer.CreatePeerForElement(voice).GetAutomationControlType();
            List<string> heard = Listen(voice);
            Go(board, PageKey.Manuscript, paper.Id);
            string first = string.Join(" | ", heard);
            string tab = PageWindow.Id(board.Focused() as Control);
            BoardWindow.WaitFor(() => heard.Count > 0, s_limit);
            string second = $"{string.Join(" | ", heard)}, {AutomationProperties.GetLiveSetting(voice)}";
            Id<Control>(board.Window, "Rail.Library").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            heard.Clear();
            Go(board, PageKey.Library);
            return (first, tab, second, $"{string.Join(" | ", heard)}, {AutomationProperties.GetLiveSetting(voice)}");
        });

        Assert.AreEqual("Manuscript.Section.Overview", focus);
        Assert.AreEqual(string.Empty, atOnce, "Said with the control the keyboard moved to.");
        Assert.AreEqual($"Manuscript: {paper.Title}, Assertive", later);
        Assert.AreEqual("Library, Polite", stayed);
    }

    // An arrow key on the navigation bar moves the keyboard to a page's item,
    // which says the name, and opens the page: the voice says it no second
    // time, and the item's help is its key alone. With the keyboard already
    // there, or on another item, the page that opens is said.
    [TestMethod]
    public void AnArrowStepOnTheNavigationBarSaysThePageOnce()
    {
        using DiskLibrarySession session = OpenExample();
        string said = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            List<string> heard = Listen(Voice(board.Window));
            var steps = new List<string>();
            void Step(Action move)
            {
                heard.Clear();
                string before = board.Shell.CurrentPage.Title;
                move();
                Assert.IsTrue(BoardWindow.WaitFor(() => board.Shell.CurrentPage.Title != before, s_limit), "No other page opened.");
                Dispatcher.UIThread.RunJobs();
                var item = (Control)board.Focused()!;
                steps.Add($"{board.Shell.CurrentPage.Title}, on {ControlAutomationPeer.CreatePeerForElement(item).GetName()} \"{ControlAutomationPeer.CreatePeerForElement(item).GetHelpText()}\": {string.Join(" | ", heard)}");
            }

            Id<Control>(board.Window, "Rail.Board").Focus(NavigationMethod.Tab);
            Step(() => board.Press(Key.Down));
            Step(() => board.Press(Key.Down));
            Step(() => Go(board, PageKey.Library));
            Step(() => Go(board, PageKey.Journals));
            Step(() => board.Press(Key.Up));
            return string.Join(Environment.NewLine, steps);
        });

        Assert.AreEqual(
            string.Join(
                Environment.NewLine,
                "Library, on Library \"Ctrl+2\": ",
                "Journals, on Journals \"Ctrl+3\": ",
                "Library, on Journals \"Ctrl+3\": Library",
                "Journals, on Journals \"Ctrl+3\": Journals",
                "Library, on Library \"Ctrl+2\": "),
            said);
    }

    // An arrow step that opens no page (its page shows already, or the page
    // left asks and stays) silences no later page: the next one is said.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APageIsSaidAfterAnArrowStepThatOpenedNone(bool refused)
    {
        using DiskLibrarySession session = OpenExample();
        Guid paper = Editable(session).Id;
        (string on, int asked, string page, string[] said) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            var answers = new LeaveAnswers();
            if (refused)
            {
                Go(board, PageKey.Manuscript, paper);
                ((ManuscriptEditorViewModel)board.Shell.CurrentPage).PageInteractions = answers;
                Id<TextBox>(board.Window, "Manuscript.Title").Text = "A title not saved";
                Id<Control>(board.Window, "Rail.Library").Focus(NavigationMethod.Tab);
            }
            else
            {
                Go(board, PageKey.Library);
                Id<Control>(board.Window, "Rail.Board").Focus(NavigationMethod.Tab);
            }

            List<string> heard = Listen(Voice(board.Window));
            string before = board.Shell.CurrentPage.Title;
            board.Press(Key.Down);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(before, board.Shell.CurrentPage.Title, "The arrow step opened a page.");
            string item = ControlAutomationPeer.CreatePeerForElement((Control)board.Focused()!).GetName();
            int asked = answers.Asked;

            answers.Answer = SaveChoice.No;
            heard.Clear();
            Go(board, PageKey.Deadlines);
            return (item, asked, board.Shell.CurrentPage.Title, heard.ToArray());
        });

        Assert.AreEqual(refused ? "Journals" : "Library", on);
        Assert.AreEqual(refused ? 1 : 0, asked, "questions on leaving");
        CollectionAssert.AreEqual(new[] { page }, said);
    }

    // The question on leaving with unsaved changes, answered by the test.
    private sealed class LeaveAnswers : IPageInteractions
    {
        public int Asked { get; private set; }

        public SaveChoice Answer { get; set; } = SaveChoice.Cancel;

        public Task<SaveChoice> AskToSaveAsync(string title, string hint)
        {
            Asked++;
            return Task.FromResult(Answer);
        }
    }

    // Opening a second manuscript said which journal it is linked to as well:
    // the line changes while the page is out of sight, and is part of the page.
    // A link cleared on the page is news, and its line says so itself.
    [TestMethod]
    public void ASecondManuscriptSaysItsNameAlone()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript[] papers = LinkedToTwoJournals(session);
        (string[] said, string line, string[] cleared) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Go(board, PageKey.Manuscript, papers[0].Id);
            Go(board, PageKey.Library);
            WindowVoice voice = Voice(board.Window);
            List<string> heard = Listen(voice);
            Go(board, PageKey.Manuscript, papers[1].Id);
            (string[] opened, string shown) = (heard.ToArray(), LinkLineOf(board.Window));
            heard.Clear();
            List<string> changes = Listen(LinkLine(board.Window));
            Id<Button>(board.Window, "Manuscript.ClearJournalLink").Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            return (opened, shown, AutomationProperties.GetLiveSetting(LinkLine(board.Window)) == AutomationLiveSetting.Off ? heard.ToArray() : changes.ToArray());
        });

        Assert.AreEqual($"Linked to {papers[1].TargetJournal} in the Journal Library", line);
        CollectionAssert.AreEqual(new[] { "Manuscript: " + papers[1].Title }, said, string.Join(" | ", said));
        CollectionAssert.AreEqual(new[] { OverviewSection.NotLinked }, cleared, string.Join(" | ", cleared));
    }

    // An arrow key in a closed list says the new value once; a key that changes
    // nothing, an open list and a value the page sets say nothing.
    [TestMethod]
    public void AClosedDropDownListSaysWhatAKeyMadeOfIt()
    {
        string[] steps = Headless.Run(() =>
        {
            ChosenValue.SayWhenKeyed<KeyedBox>();
            var box = new KeyedBox { ItemsSource = new[] { "Idea", "Draft", "Submitted" }, SelectedIndex = 0 };
            var voice = new WindowVoice { SaysLines = true, SaysAfterControl = false };
            var window = new Window { Width = 300, Height = 200, Content = new StackPanel { Children = { box, voice } } };
            window.Show();
            try
            {
                box.Focus(NavigationMethod.Tab);
                Dispatcher.UIThread.RunJobs();
                List<string> heard = Listen(voice);
                string Said(string step, Action act)
                {
                    heard.Clear();
                    act();
                    Dispatcher.UIThread.RunJobs();
                    return step + ": " + string.Join(" | ", heard);
                }

                return new[]
                {
                    Said("down", () => Keyboard.Press(window, Key.Down)),
                    Said("the page", () => box.SelectedIndex = 2),
                    Said("down at the end", () => Keyboard.Press(window, Key.Down)),
                    Said("up", () => Keyboard.Press(window, Key.Up)),
                    Said("open", () => box.IsDropDownOpen = true),
                    Said("down in the list", () => Keyboard.Press(window, Key.Down)),
                };
            }
            finally
            {
                window.Close();
            }
        });

        CollectionAssert.AreEqual(
            new[] { "down: Draft", "the page: ", "down at the end: ", "up: Draft", "open: ", "down in the list: " }, steps, string.Join(Environment.NewLine, steps));
    }

    // A save that takes a while says "Saving...", and as the bar goes its hint
    // is what it was before. A reader hears nothing of that, and nothing as the
    // bar comes again; the next "Saving..." is said.
    [TestMethod]
    public void TheSaveBarsHintIsNotSaidOnceTheBarIsGone()
    {
        using DiskLibrarySession session = OpenExample();
        (string[] saving, string[] gone, string again) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, Editable(session).Id);
            window.TypeInTitle("x");
            TextBlock hint = window.Part<TextBlock>("SaveHint");
            List<string> heard = Listen(Voice(window.Window));
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(hint);
            peer.PropertyChanged += (_, e) =>
            {
                if (e.Property == AutomationElementIdentifiers.NameProperty && peer.GetLiveSetting() != AutomationLiveSetting.Off)
                {
                    heard.Add("the line: " + e.NewValue);
                }
            };
            hint.SetCurrentValue(TextBlock.TextProperty, ManuscriptEditorViewModel.SavingHint);
            Dispatcher.UIThread.RunJobs();
            string[] first = heard.ToArray();
            heard.Clear();
            Keyboard.Chord(window.Window, "Ctrl+S");
            Assert.IsTrue(BoardWindow.WaitFor(() => !window.Page.ShowsSaveBar && !window.Page.IsSaving, s_limit), "The page was not saved.");
            hint.SetCurrentValue(TextBlock.TextProperty, ManuscriptEditorViewModel.EditedHint);
            Dispatcher.UIThread.RunJobs();
            window.TypeInTitle("y");
            string[] second = heard.ToArray();
            hint.SetCurrentValue(TextBlock.TextProperty, ManuscriptEditorViewModel.SavingHint);
            Dispatcher.UIThread.RunJobs();
            return (first, second, string.Join(" | ", heard.Skip(second.Length)));
        });

        CollectionAssert.AreEqual(new[] { "the line: Saving..." }, saving, string.Join(" | ", saving));
        Assert.IsEmpty(gone, string.Join(" | ", gone));
        Assert.AreEqual("Saving...", again);
    }

    // Two counts from one word typed quickly: the last one is told, once. A
    // reader that reads late still finds the count it was told of, not the next,
    // and the same count is not told again.
    [TestMethod]
    public void ACountThatChangesQuicklyIsSaidOnce()
    {
        (string[] told, string late) = Headless.Run(() =>
        {
            var count = new SpokenText();
            var window = new Window { Width = 300, Height = 200, Content = new StackPanel { Children = { count, new WindowVoice { SaysLines = true } } } };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                List<string> heard = Listen(count);
                AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(count);
                count.Text = "3 of 7 manuscripts.";
                Dispatcher.UIThread.RunJobs();
                count.Text = "2 of 7 manuscripts.";
                BoardWindow.WaitFor(() => heard.Count > 0, s_limit);
                count.Text = "1 of 7 manuscripts.";
                string read = peer.GetName();
                BoardWindow.WaitFor(() => heard.Count > 1, s_limit);
                count.Text = string.Empty;
                count.Text = "1 of 7 manuscripts.";
                BoardWindow.WaitFor(() => heard.Count > 2, TimeSpan.FromSeconds(1));
                return (heard.ToArray(), read);
            }
            finally
            {
                window.Close();
            }
        });

        CollectionAssert.AreEqual(new[] { "2 of 7 manuscripts.", "1 of 7 manuscripts." }, told, string.Join(" | ", told));
        Assert.AreEqual("2 of 7 manuscripts.", late);
    }

    private sealed class KeyedBox : ComboBox
    {
        protected override Type StyleKeyOverride => typeof(ComboBox);
    }
}
