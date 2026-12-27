using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.Release;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.LibrarySaveTests;

namespace PaperRoute.Desktop.Tests.Shell;

// The library save in the window (library save window design SV3a, SV3b and
// SV3c; build issues #422 and #423): while a save runs the status line says
// "Saving your library...", keys, clicks and page changes wait without
// greying, an ordinary close is refused and a shutdown waits; afterwards the
// line says "Saved locally - h:mm tt" with the save's warning, or the failure
// sentence with a standing warning until a good save. Every save here runs
// on a real DiskLibrarySession over a temporary copy of the example library,
// in a folder of the test's own, and is held on its worker through
// WorkerStarting (LibrarySaveTests.HeldWork) where it must be caught while it
// runs; nothing waits a fixed time.
[TestClass]
public sealed class LibrarySaveWindowTests : StorageCheckedTests
{
    private const string LoadedLine = "Loaded 7 manuscripts from local storage.";

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialSaveWindow-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    // Today's words (Form1.vb:76-77, 1609, 1625-1639, 1649, 3932-3934), and
    // the failure box's two lines as one status line (map row 26).
    [TestMethod]
    public void TheLibrarySaveWordsAreTodays()
    {
        Assert.AreEqual("Saving your library...", LibrarySaveReport.SavingText);
        Assert.AreEqual("Warning: latest changes were not saved.", LibrarySaveReport.NotSavedWarning);
        Assert.AreEqual("save-failed", LibrarySaveReport.FailedNoticeKey);
        Assert.AreEqual("PaperRoute could not save your data.", LibrarySaveReport.CouldNotSaveText);
        Assert.AreEqual("PaperRoute could not save your data: The disk is full.", LibrarySaveReport.CouldNotSave("The disk is full."));
        Assert.AreEqual("PaperRoute could not save your data.", LibrarySaveReport.CouldNotSave(" "), "A failure with no message says the first line alone.");
        Assert.AreEqual("Marked published. A folder was kept.", LibrarySaveReport.WithWarning("Marked published.", "A folder was kept."));
        Assert.AreEqual("Marked published.", LibrarySaveReport.WithWarning("Marked published.", string.Empty));

        StandingNotice notice = LibrarySaveReport.NotSavedNotice;
        Assert.AreEqual(("save-failed", "Warning: latest changes were not saved.", NoticeKind.Failure, 0), (notice.Key, notice.Text, notice.Kind, notice.Actions.Count));
    }

    // While a save runs the status line says so; once it has ended the line
    // it replaced comes back, then the save's own line follows. A line shown
    // during the save (another result) stays: the busy line is given back
    // only if it still shows.
    [TestMethod]
    public void SavingYourLibraryShowsAndGivesTheTextBack()
    {
        using DiskLibrarySession session = OpenExample();

        (string before, string during, string drawn, string[] first, string[] second) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            var lines = new List<string>();
            board.Shell.NoticeStrip.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(NoticeStripViewModel.Status))
                {
                    lines.Add(board.Shell.NoticeStrip.Status);
                }
            };

            string shownBefore = board.Shell.Notice;
            string shownDuring;
            string drawnDuring;
            using (var held = new HeldWork(session))
            {
                Task<SaveOutcome> save = StartSave(board, session, held);
                shownDuring = board.Shell.Notice;
                drawnDuring = NoticeStripViewTests.StatusLine(board.Window).Text ?? string.Empty;
                Finish(held, save);
            }

            string[] firstLines = [.. lines];
            lines.Clear();
            using (var held = new HeldWork(session))
            {
                Task<SaveOutcome> save = StartSave(board, session, held);
                ((IInteractions)board.Shell).Notice("Another result during the save.");
                Finish(held, save);
            }

            return (shownBefore, shownDuring, drawnDuring, firstLines, lines.ToArray());
        });

        Assert.AreEqual(LoadedLine, before);
        Assert.AreEqual(LibrarySaveReport.SavingText, during, "The status line while the save runs.");
        Assert.AreEqual(LibrarySaveReport.SavingText, drawn, "The window's status line while the save runs.");
        Assert.HasCount(3, first, string.Join(" | ", first));
        Assert.AreEqual(LibrarySaveReport.SavingText, first[0]);
        Assert.AreEqual(LoadedLine, first[1], "The line the busy line replaced did not come back.");
        StringAssert.StartsWith(first[2], "Saved locally - ", "The save's own line did not follow.");
        Assert.HasCount(3, second, string.Join(" | ", second));
        Assert.AreEqual("Another result during the save.", second[1], "A line shown during the save was replaced by the old one.");
        StringAssert.StartsWith(second[2], "Saved locally - ");
    }

    // Text that a dictation or accessibility tool sets through a box's
    // automation peer waits as a typed letter does (#636): the box keeps its
    // text, the caret and the keyboard stay, and the save's end leaves
    // nothing unsaved. Before and after the save the tool's text is taken.
    [TestMethod]
    [DataRow("TitleBox")]
    [DataRow("TagBox")]
    public void TextSetByAToolDuringAPageSaveIsRefused(string boxName)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);

        (string[] facts, string saved) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            Control box = window.Part<Control>(boxName);
            IValueProvider tool = ControlAutomationPeer.CreatePeerForElement(box).GetProvider<IValueProvider>()
                ?? throw new AssertFailedException($"{boxName} has no value for a tool.");
            var facts = new List<string>();
            tool.SetValue("set before");
            Dispatcher.UIThread.RunJobs();
            facts.Add($"before: {tool.Value}");
            if (box is AutoCompleteBox)
            {
                // A tag not yet added is no part of this.
                tool.SetValue(string.Empty);
            }

            window.TypeInTitle(" (typed)");
            string title = window.TitleBox.Text ?? string.Empty;
            int caret = window.TitleBox.CaretIndex;

            using (var held = new HeldWork(session))
            {
                window.Press(Key.S, RawInputModifiers.Control);
                held.WaitUntilHeld();
                Dispatcher.UIThread.RunJobs();
                Assert.IsTrue(window.Board.Shell.IsWindowHeld, "The window is not held while the page saves.");
                tool.SetValue("set during");
                facts.Add($"during: {tool.Value != "set during"}");
                Dispatcher.UIThread.RunJobs();
                facts.Add($"drawn: {tool.Value != "set during"}, title kept {window.TitleBox.Text == title}, caret kept {window.TitleBox.CaretIndex == caret}, keyboard kept {window.TitleBox.IsFocused}");
                held.Release();
                window.WaitForSave();
                window.Settle();
            }

            facts.Add($"after: title kept {window.TitleBox.Text == title}, unsaved {window.Page.HasUnsavedWork}");
            tool.SetValue("set after");
            Dispatcher.UIThread.RunJobs();
            facts.Add($"then: {tool.Value}");
            return (facts.ToArray(), title);
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "before: set before",
                "during: True",
                "drawn: True, title kept True, caret kept True, keyboard kept True",
                "after: title kept True, unsaved False",
                "then: set after",
            },
            facts,
            string.Join(" | ", facts));
        using var reread = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(reread.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The load was refused.");
        Assert.AreEqual(saved, reread.Manuscripts.Single(manuscript => manuscript.Id == paper.Id).Title, "The save did not write the typed title.");
    }

    // Keys, clicks and the wheel wait while a save runs (design W-2): each
    // row acts during the held save and changes nothing the Board shows,
    // moves no keyboard, opens no page and no menu, scrolls nothing. The
    // window's keys (Ctrl+2, Alt+Left) wait too. Nothing is replayed after
    // the save, and the keyboard is where it was, taking keys again.
    [TestMethod]
    public void KeysAndClicksWaitWhileTheLibraryIsSaving()
    {
        using DiskLibrarySession session = OpenExample();

        (Dictionary<string, string> rows, string busyLine, string searchAfter, bool keyboardKept, string typedAfter) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            TextBox search = board.Find<TextBox>("SearchBox");
            Assert.IsTrue(search.Focus(NavigationMethod.Tab), "The search box took no keyboard.");
            Dispatcher.UIThread.RunJobs();
            CardView card = board.Cards("PipelineShelf")[0];
            ShelfView shelf = board.Shelf("PipelineShelf");

            var results = new Dictionary<string, string>();
            using var held = new HeldWork(session);
            Task<SaveOutcome> save = StartSave(board, session, held);
            string state = Describe(board, card);
            object? focused = board.Focused();

            void Row(string name, Action act)
            {
                act();
                Dispatcher.UIThread.RunJobs();
                string now = Describe(board, card);
                results[name] = (now == state ? string.Empty : "changed: " + now) + (ReferenceEquals(board.Focused(), focused) ? string.Empty : " keyboard moved");
            }

            Row("a letter typed in the search", () => Keyboard.Type(board.Window, "q"));
            Row("text set in the search by a tool", () => ControlAutomationPeer.CreatePeerForElement(search).GetProvider<IValueProvider>()!.SetValue("q"));
            Row("Tab", () => board.Press(Key.Tab));
            Row("a click on a card's title", () => board.Click(card.Part<Button>("Title")));
            Row("a click on the card's More", () => board.Click(card.Part<Button>("More")));
            Row("a right-click on the card", () =>
            {
                Border body = card.Part<Border>("Card");
                board.ClickAt(body, new Point(body.Bounds.Width / 2, 5), MouseButton.Right);
            });
            Row("the wheel over the shelf", () =>
            {
                Point over = shelf.TranslatePoint(new Point(shelf.Bounds.Width / 2, shelf.Bounds.Height / 2), board.Window)
                    ?? throw new AssertFailedException("The shelf is not in the window.");
                board.Window.MouseWheel(over, new Vector(0, -3));
            });
            Row("the window's page key", () => board.Press(Key.D2, RawInputModifiers.Control));
            Row("the window's Back key", () => board.Press(Key.Left, RawInputModifiers.Alt));
            Row("the menu key", () => board.Press(Key.Apps));

            string line = board.Shell.Notice;
            Finish(held, save);
            string searched = board.Board.SearchText;
            bool kept = ReferenceEquals(board.Focused(), search);
            Keyboard.Type(board.Window, "q");
            Dispatcher.UIThread.RunJobs();
            return (results, line, searched, kept, board.Board.SearchText);
        });

        foreach ((string row, string outcome) in rows)
        {
            Assert.AreEqual(string.Empty, outcome, $"{row} acted while the library was saving.");
        }

        Assert.HasCount(10, rows);
        Assert.AreEqual(LibrarySaveReport.SavingText, busyLine, "The busy line was replaced by an input during the save.");
        Assert.AreEqual(string.Empty, searchAfter, "A letter typed during the save was replayed after it.");
        Assert.IsTrue(keyboardKept, "The keyboard did not stay in the search box across the save.");
        Assert.AreEqual("q", typedAfter, "The search box takes no keys after the save.");
    }

    // The window's keys cannot act while a save runs (design W-2): every key
    // binding of the window and of its views answers CanExecute false, read
    // live; before and after the save the page keys can act.
    [TestMethod]
    public void NoKeyBindingCanActWhileTheLibraryIsSaving()
    {
        using DiskLibrarySession session = OpenExample();

        (int bindings, int beforeCan, string[] duringCan, int afterCan) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            List<KeyBinding> all = [.. board.Window.KeyBindings, .. board.Window.GetVisualDescendants().OfType<InputElement>().SelectMany(element => element.KeyBindings)];
            int CanAct() => all.Count(binding => binding.Command?.CanExecute(binding.CommandParameter) == true);

            int before = CanAct();
            using var held = new HeldWork(session);
            Task<SaveOutcome> save = StartSave(board, session, held);
            string[] during = [.. all.Where(binding => binding.Command?.CanExecute(binding.CommandParameter) == true).Select(binding => binding.Gesture?.ToString() ?? "no gesture")];
            Finish(held, save);
            return (all.Count, before, during, CanAct());
        });

        Assert.IsGreaterThan(0, bindings, "The window has no key bindings.");
        Assert.IsGreaterThan(0, beforeCan, "No window key can act before the save.");
        Assert.IsEmpty(duringCan, "Keys that can act while the library is saving: " + string.Join(", ", duringCan));
        Assert.AreEqual(beforeCan, afterCan, "The window's keys did not come back after the save.");
    }

    // No page change while a save runs (design W-3): a rail click, a direct
    // call of the navigator and Forward are refused, the rail stays on the
    // Board; once the save has ended the same moves go through.
    [TestMethod]
    public void NoPageChangeWhileTheLibraryIsSaving()
    {
        using DiskLibrarySession session = OpenExample();

        (string during, string after) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            INavigator navigator = board.Shell.Navigator;
            Assert.IsTrue(navigator.GoAsync(new PageRequest(PageKey.Library)).GetAwaiter().GetResult(), "The Library did not open.");
            Assert.IsTrue(navigator.GoBackAsync().GetAwaiter().GetResult(), "Back did not return to the Board.");
            Dispatcher.UIThread.RunJobs();
            RadioButton library = RailItem(board, PageKey.Library);

            using var held = new HeldWork(session);
            Task<SaveOutcome> save = StartSave(board, session, held);
            board.Click(library);
            string rail = $"rail click: {board.Shell.CurrentPage.Title}, Board item checked {board.Shell.BoardItem.IsSelected}";
            bool direct = navigator.GoAsync(new PageRequest(PageKey.Deadlines)).GetAwaiter().GetResult();
            bool forward = navigator.GoForwardAsync().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            string shownDuring = $"{rail}; direct {direct}; forward {forward}; shown {board.Shell.CurrentPage.Title}";
            Finish(held, save);

            bool forwardAfter = navigator.GoForwardAsync().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            return (shownDuring, $"forward {forwardAfter}; shown {board.Shell.CurrentPage.Title}");
        });

        Assert.AreEqual("rail click: Board, Board item checked True; direct False; forward False; shown Board", during);
        Assert.AreEqual("forward True; shown Library", after);
    }

    // Two more inputs of design W-2's list: a button pressed before a save
    // and released while it runs does not act, then or after, and does not
    // stay pressed; an arrow on the rail while a save runs moves neither the
    // keyboard nor the page, and moves both once the save has ended.
    [TestMethod]
    public void ARailArrowAndAPressHeldAcrossASaveDoNothing()
    {
        using DiskLibrarySession session = OpenExample();

        (string press, string rail, string railAfter) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            Button title = board.Cards("PipelineShelf")[0].Part<Button>("Title");
            Point centre = title.TranslatePoint(new Point(title.Bounds.Width / 2, title.Bounds.Height / 2), board.Window)
                ?? throw new AssertFailedException("The card's title is not in the window.");
            board.Window.MouseMove(centre, RawInputModifiers.None);
            board.Window.MouseDown(centre, MouseButton.Left, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            bool pressedBefore = title.IsPressed;
            string pressed;
            using (var held = new HeldWork(session))
            {
                Task<SaveOutcome> save = StartSave(board, session, held);
                board.Window.MouseUp(centre, MouseButton.Left, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                string during = board.Shell.CurrentPage.Title;
                Finish(held, save);
                pressed = $"pressed before {pressedBefore}; shown during {during}; shown after {board.Shell.CurrentPage.Title}; still pressed {title.IsPressed}";
            }

            RadioButton boardItem = RailItem(board, PageKey.Board);
            Assert.IsTrue(boardItem.Focus(NavigationMethod.Tab), "The rail's Board item took no keyboard.");
            Dispatcher.UIThread.RunJobs();
            string arrow;
            using (var held = new HeldWork(session))
            {
                Task<SaveOutcome> save = StartSave(board, session, held);
                board.Press(Key.Down);
                arrow = $"shown {board.Shell.CurrentPage.Title}; keyboard on the Board item {ReferenceEquals(board.Focused(), boardItem)}";
                Finish(held, save);
            }

            board.Press(Key.Down);
            return (pressed, arrow, $"shown {board.Shell.CurrentPage.Title}; keyboard on the Board item {ReferenceEquals(board.Focused(), boardItem)}");
        });

        Assert.AreEqual("pressed before True; shown during Board; shown after Board; still pressed False", press);
        Assert.AreEqual("shown Board; keyboard on the Board item True", rail, "An arrow on the rail acted while the library was saving.");
        Assert.AreEqual("shown Library; keyboard on the Board item False", railAfter, "The rail's arrow does not act after the save.");
    }

    // A move whose page question is still open when a save starts (the
    // page's own Save among the answers) waits, after the answer, for that
    // save, and moves once it has ended, right after a check that no work
    // runs (design W-3; today's disabled window held the move the same way).
    [TestMethod]
    public void APageChangeWaitsForASaveThatStartedDuringItsQuestion()
    {
        using DiskLibrarySession session = OpenExample();
        var page = new FakePage(PageKey.Library) { HeldAnswer = new TaskCompletionSource<bool>() };

        (string asked, string answered, string ended) = Headless.Run(() =>
        {
            ShellViewModel shell = ShellShowing(session, page);
            using var held = new HeldWork(session);
            try
            {
                Task<bool> move = shell.Navigator.GoAsync(new PageRequest(PageKey.Deadlines));
                Dispatcher.UIThread.RunJobs();
                string question = $"asked {page.LeaveQuestions}; shown {shell.Navigator.Current?.Page.Name}";
                Task<SaveOutcome> save = LibrarySaveReport.SaveAndReportAsync(session, shell, CancellationToken.None);
                held.WaitUntilHeld();
                Dispatcher.UIThread.RunJobs();
                page.HeldAnswer.SetResult(true);
                Dispatcher.UIThread.RunJobs();
                string answer = $"move ended {move.IsCompleted}; shown {shell.Navigator.Current?.Page.Name}; hidden {page.HiddenCount}";

                held.Release();
                Assert.IsTrue(BoardWindow.WaitFor(() => move.IsCompleted && save.IsCompleted, TimeSpan.FromSeconds(60)), "The move or the save did not end.");
                Dispatcher.UIThread.RunJobs();
                return (question, answer, $"moved {move.Result}; shown {shell.Navigator.Current?.Page.Name}; saved {save.Result.Kind}; asked {page.LeaveQuestions}");
            }
            finally
            {
                page.HeldAnswer.TrySetResult(true);
                held.Release();
                BoardWindow.WaitFor(() => !session.IsWorking, TimeSpan.FromSeconds(60));
            }
        });

        Assert.AreEqual("asked 1; shown Library", asked);
        Assert.AreEqual("move ended False; shown Library; hidden 0", answered, "The page changed while the save started during its question still ran.");
        Assert.AreEqual("moved True; shown Deadlines; saved Saved; asked 1", ended);
    }

    // No production view acts on an input the wait cannot hold (design W-2):
    // a gesture (Tapped, DoubleTapped, Holding and the like, raised by the
    // toolkit after a pointer route even when the window has handled it) or
    // a handler of a held event that runs for handled events too, except
    // those listed with their reasons. The app's own views and code only;
    // comments and string literals are skipped.
    [TestMethod]
    public void NoViewActsOnAGestureTheWaitCannotHold()
    {
        var allowed = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["PaperRoute.Desktop/ArrowChoiceKeeper.cs"] = "notes the item the keyboard is on; acts on nothing",
            ["PaperRoute.Desktop/HiddenShelfPreparer.cs"] = "arms its preparation timer only",
            ["PaperRoute.Desktop/Shell/ReaderKeyboard.cs"] = "notes when a key came, for VoiceOver; acts on nothing",
        };
        var gesture = new Regex(@"\b(?:Double|Right)?Tapped(?:Event)?\b|\bHolding(?:Event)?\b|\bPinch(?:Ended)?(?:Event)?\b|\bPullGesture(?:Ended)?(?:Event)?\b|\bScrollGesture\w*\b|\bGestureRecognizers\b|\bGestures\.", RegexOptions.CultureInvariant);
        var handledToo = new Regex(@"AddHandler\s*\((?<arguments>[^;]*?(?:KeyDown|KeyUp|TextInput|PointerPressed|PointerReleased|PointerWheelChanged)Event[^;]*?(?:handledEventsToo\s*:\s*true|,\s*true\s*\)))", RegexOptions.CultureInvariant | RegexOptions.Singleline);
        string root = ReleaseMatrix.RepositoryRoot();
        string desktop = Path.Combine(root, "PaperRoute.Desktop");
        var found = new List<string>();
        int read = 0;
        foreach (string file in Directory.EnumerateFiles(desktop, "*.*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".axaml", StringComparison.OrdinalIgnoreCase)))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal))
            {
                continue;
            }

            read++;
            string text = File.ReadAllText(file);
            text = file.EndsWith(".axaml", StringComparison.OrdinalIgnoreCase)
                ? Regex.Replace(text, "<!--.*?-->", string.Empty, RegexOptions.Singleline | RegexOptions.CultureInvariant)
                : Regex.Replace(Regex.Replace(text, "\"(?:\\\\.|[^\"\\\\])*\"", "\"\"", RegexOptions.CultureInvariant), "//[^\n]*", string.Empty, RegexOptions.CultureInvariant);
            found.AddRange(gesture.Matches(text).Select(match => $"{relative}: {match.Value}"));
            if (!allowed.ContainsKey(relative))
            {
                found.AddRange(handledToo.Matches(text).Select(match => $"{relative}: a held input handled too, AddHandler({match.Groups["arguments"].Value.Trim()})"));
            }
        }

        Assert.IsGreaterThan(20, read, "The scan read too few of the app's files.");
        foreach (string file in allowed.Keys)
        {
            Assert.IsTrue(File.Exists(Path.Combine(root, file)), $"An allowed file no longer exists: {file}.");
        }

        Assert.IsEmpty(found, "Views act on input the library save's wait cannot hold:\n" + string.Join("\n", found));
    }

    // A close while a save runs is refused at once (design W-4;
    // Form1.ManuscriptPage.vb:1451-1456), with no new text: the busy line
    // says what runs, and the page is not asked. Once the save has ended the
    // window closes.
    [TestMethod]
    public void AWindowWithASaveRunningDoesNotClose()
    {
        using DiskLibrarySession session = OpenExample();
        var page = new FakePage(PageKey.Library);

        (bool closedDuring, bool shownDuring, string line, int asked, bool closedAfter) = Headless.Run(() =>
        {
            ShellViewModel shell = ShellShowing(session, page);
            var window = new MainWindow { DataContext = shell };
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            window.Show();
            using var held = new HeldWork(session);
            try
            {
                Task<SaveOutcome> save = LibrarySaveReport.SaveAndReportAsync(session, shell, CancellationToken.None);
                held.WaitUntilHeld();
                window.Close();
                Dispatcher.UIThread.RunJobs();
                (bool during, bool shown, string notice, int questions) = (closed, window.IsVisible, shell.Notice, page.LeaveQuestions);

                held.Release();
                Assert.IsTrue(BoardWindow.WaitFor(() => save.IsCompleted, TimeSpan.FromSeconds(60)), "The save did not end once released.");
                window.Close();
                Dispatcher.UIThread.RunJobs();
                return (during, shown, notice, questions, closed);
            }
            finally
            {
                held.Release();
                if (!closed)
                {
                    BoardWindow.WaitFor(() => !session.IsWorking, TimeSpan.FromSeconds(60));
                    window.Close();
                }
            }
        });

        Assert.IsFalse(closedDuring, "The window closed while the save ran.");
        Assert.IsTrue(shownDuring, "The window is no longer shown after the refused close.");
        Assert.AreEqual(LibrarySaveReport.SavingText, line, "The refused close showed a text of its own.");
        Assert.AreEqual(0, asked, "The page was asked while the save ran.");
        Assert.IsTrue(closedAfter, "The window did not close once the save had ended.");
    }

    // A close whose page question is still open when a save starts (the
    // page's own Save among the answers) waits, after the answer, for that
    // save, and closes once it has ended (design W-4). A second close
    // meanwhile asks nothing.
    [TestMethod]
    public void ACloseWaitsForASaveThatStartedDuringItsQuestion()
    {
        using DiskLibrarySession session = OpenExample();
        var page = new FakePage(PageKey.Library) { HeldAnswer = new TaskCompletionSource<bool>() };

        bool workingAtClose = true;
        (bool closedAfterAnswer, int asked, bool closed) = Headless.Run(() =>
        {
            ShellViewModel shell = ShellShowing(session, page);
            var window = new MainWindow { DataContext = shell };
            bool isClosed = false;
            window.Closed += (_, _) =>
            {
                isClosed = true;
                workingAtClose = session.IsWorking;
            };
            window.Show();
            using var held = new HeldWork(session);
            try
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
                Task<SaveOutcome> save = LibrarySaveReport.SaveAndReportAsync(session, shell, CancellationToken.None);
                held.WaitUntilHeld();
                page.HeldAnswer.SetResult(true);
                Dispatcher.UIThread.RunJobs();
                bool early = isClosed;

                held.Release();
                BoardWindow.WaitFor(() => isClosed && save.IsCompleted, TimeSpan.FromSeconds(60));
                return (early, page.LeaveQuestions, isClosed);
            }
            finally
            {
                page.HeldAnswer.TrySetResult(true);
                held.Release();
                if (!isClosed)
                {
                    BoardWindow.WaitFor(() => !session.IsWorking, TimeSpan.FromSeconds(60));
                    page.HeldAnswer = null;
                    window.Close();
                }
            }
        });

        Assert.IsFalse(closedAfterAnswer, "The window closed while the save started during the question still ran.");
        Assert.AreEqual(1, asked, "The page was asked more than once.");
        Assert.IsTrue(closed, "The window did not close once the save had ended.");
        Assert.IsFalse(workingAtClose, "The window closed while the save still ran.");
    }

    // An operating-system shutdown (design W-7, W-9): the platform's close
    // request reaches the window while a save runs; it is not refused, asks
    // nothing, blocks until the save's worker has ended, and says so on
    // standard error. The worker is released from a thread of the test's
    // own once the interface thread is blocked, as WindowFrameTests does.
    [TestMethod]
    public void AShutdownWaitsForTheSave()
    {
        using DiskLibrarySession session = OpenExample();
        var page = new FakePage(PageKey.Library) { AllowsLeave = false };
        TextWriter standardError = Console.Error;
        using var error = new StringWriter(CultureInfo.InvariantCulture);

        (bool cancelled, bool closed, bool sawBlocked, bool workerRunningAfter, int asked, bool savedLater) = Headless.Run(() =>
        {
            ShellViewModel shell = ShellShowing(session, page);
            var window = new MainWindow { DataContext = shell };
            bool isClosed = false;
            window.Closed += (_, _) => isClosed = true;
            window.Show();
            using var held = new HeldWork(session);
            Task<SaveOutcome> save = LibrarySaveReport.SaveAndReportAsync(session, shell, CancellationToken.None);
            held.WaitUntilHeld();

            using var calling = new ManualResetEventSlim();
            bool blocked = false;
            Thread releaser = ReleaseOnceBlocked(held, Thread.CurrentThread, calling, seen => blocked = seen);
            Console.SetError(error);
            bool refused;
            try
            {
                calling.Set();
                refused = PlatformClose(window, WindowCloseReason.OSShutdown);
            }
            finally
            {
                Console.SetError(standardError);
            }

            bool workerRunning = session.WaitForWork();
            Assert.IsTrue(releaser.Join(TimeSpan.FromSeconds(30)), "The releasing thread did not end.");
            BoardWindow.WaitFor(() => save.IsCompleted, TimeSpan.FromSeconds(60));
            return (refused, isClosed, blocked, workerRunning, page.LeaveQuestions, save.IsCompletedSuccessfully && save.Result.Kind == SaveOutcomeKind.Saved);
        });

        Assert.IsFalse(cancelled, "The shutdown's close was refused.");
        Assert.IsTrue(closed, "The window did not close at the shutdown.");
        Assert.IsTrue(sawBlocked, "The interface thread never blocked for the save.");
        Assert.IsFalse(workerRunningAfter, "The close returned while the save's worker still ran.");
        Assert.AreEqual(0, asked, "The shutdown asked the page.");
        Assert.IsTrue(savedLater, "The save waited for did not end as saved.");
        Assert.AreEqual(MainWindow.ShutdownLine(WindowCloseReason.OSShutdown, SaveOutcomeKind.Saved, retry: null), error.ToString().Trim(), "The shutdown close's line on standard error: the save it waited for ended there as saved.");
        StringAssert.Contains(error.ToString(), "OSShutdown");
    }

    // Which closes are session ends (design W-5): OSShutdown everywhere; on
    // Windows also ApplicationShutdown the platform asks for (a log-off, a
    // Restart Manager close, a forced end), as today's window took them;
    // the program's own lifetime close stays ordinary, and so does every
    // close on macOS and Linux but OSShutdown.
    [TestMethod]
    public void AWindowsLogOffClosesAsAShutdown()
    {
        var rows = new List<string>();
        foreach (WindowCloseReason reason in Enum.GetValues<WindowCloseReason>())
        {
            foreach (bool programmatic in new[] { false, true })
            {
                foreach (bool onWindows in new[] { false, true })
                {
                    if (MainWindow.KindOf(reason, programmatic, onWindows) == CloseKind.Shutdown)
                    {
                        rows.Add($"{reason}{(programmatic ? " programmatic" : string.Empty)}{(onWindows ? " on Windows" : string.Empty)}");
                    }
                }
            }
        }

        CollectionAssert.AreEqual(
            new[]
            {
                "OSShutdown", "OSShutdown on Windows", "OSShutdown programmatic", "OSShutdown programmatic on Windows",
                "ApplicationShutdown on Windows",
            }.Order(StringComparer.Ordinal).ToArray(),
            rows.Order(StringComparer.Ordinal).ToArray(),
            "The closes taken as a session end: " + string.Join(", ", rows));
    }

    // A window the main window owns that refuses its close (a question, the
    // Delete window) cannot hold the main window open at a shutdown (design
    // W-6).
    [TestMethod]
    public void AnOwnedWindowCannotHoldTheMainWindowOpen()
    {
        using DiskLibrarySession session = OpenExample();

        (WindowClosingBehavior behavior, bool cancelled, bool closed) = Headless.Run(() =>
        {
            ShellViewModel shell = App.CreateShell(session);
            var window = new MainWindow { DataContext = shell };
            bool isClosed = false;
            window.Closed += (_, _) => isClosed = true;
            window.Show();
            var owned = new Window { Width = 200, Height = 100 };
            owned.Closing += (_, e) => e.Cancel = !isClosed;
            owned.Show(window);
            Dispatcher.UIThread.RunJobs();
            bool refused = PlatformClose(window, WindowCloseReason.OSShutdown);
            Dispatcher.UIThread.RunJobs();
            if (!isClosed)
            {
                owned.Closing += (_, e) => e.Cancel = false;
                window.Close();
            }

            return (window.ClosingBehavior, refused, isClosed);
        });

        Assert.AreEqual(WindowClosingBehavior.OwnerWindowOnly, behavior);
        Assert.IsFalse(cancelled, "The owned window's refusal refused the shutdown's close.");
        Assert.IsTrue(closed, "The main window did not close at the shutdown.");
    }

    // Today's success line (Form1.vb:1625-1639) in en-US with a fixed clock:
    // "Saved locally - " and the time as h:mm tt, then ". " and the
    // repository's warning when a file in use kept a removed version's folder
    // in place. The save is held while the busy line shows, then released.
    [TestMethod]
    public void SavedLocallyShowsTheTimeAndTheWarning()
    {
        var at = new DateTime(2026, 12, 10, 14, 5, 0, DateTimeKind.Local);
        CultureInfo culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            Assert.AreEqual("Saved locally - 2:05 PM", LibrarySaveReport.SavedLocally(at, string.Empty));
            Assert.AreEqual("Saved locally - 9:30 AM", LibrarySaveReport.SavedLocally(new DateTime(2026, 12, 10, 9, 30, 0, DateTimeKind.Local), null));
            Assert.AreEqual("Saved locally - 2:05 PM. A folder was kept.", LibrarySaveReport.SavedLocally(at, "A folder was kept."));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        string root = Path.Combine(_root, "warned");
        LargeLibraryFixture.Create(root, 3);
        using var session = new DiskLibrarySession(Path.Combine(root, "data"), Path.Combine(root, "library"), root, LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The load was refused.");
        (Manuscript manuscript, ManuscriptVersion draft, string folder) = FirstDraft(session, Path.Combine(root, "library"));
        ManuscriptVersionService.DeleteVersion(manuscript, draft.Id);

        (string busy, SaveOutcome outcome, string line, string drawn) = Headless.Run(() =>
        {
            CultureInfo before = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            try
            {
                using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
                using IDisposable inPlace = HoldInPlace(folder, draft.LocalFilePath);
                using var held = new HeldWork(session);
                Task<SaveOutcome> save = StartSave(board, session, held, () => at);
                string during = board.Shell.Notice;
                SaveOutcome result = Finish(held, save);
                return (during, result, board.Shell.Notice, NoticeStripViewTests.StatusLine(board.Window).Text ?? string.Empty);
            }
            finally
            {
                CultureInfo.CurrentCulture = before;
            }
        });

        Assert.AreEqual(LibrarySaveReport.SavingText, busy);
        Assert.AreEqual(SaveOutcomeKind.Saved, outcome.Kind, outcome.Message);
        StringAssert.Contains(outcome.Warning, folder, "The save carried no warning naming the folder kept in place.");
        Assert.AreEqual("Saved locally - 2:05 PM. " + outcome.Warning, line);
        Assert.AreEqual(line, drawn, "The window's status line.");
    }

    // A failed save (a folder in the way of its temporary file) shows the
    // failure sentence with the exception's message in the status line, and
    // the standing Failure notice "Warning: latest changes were not saved."
    // in the strip (design W-10, W-11). Pictures of the strip in Light, Dark
    // and the hc1 contrast theme.
    [TestMethod]
    public void AFailedSaveShowsItsMessageAndTheStandingWarning()
    {
        using DiskLibrarySession session = OpenExample();
        BlockTheSave();

        (SaveOutcome outcome, string line, string[] notices, string strip, string[] pictures) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            try
            {
                SaveOutcome result = SaveThroughTheReport(board, session);
                string stripText = BoardWindow.ShownText(NoticeStripViewTests.Strip(board.Window));
                var saved = new List<string>();
                foreach (ThemeCase theme in new[] { ThemeCase.Light, ThemeCase.Dark, ThemeCase.Hc1 })
                {
                    theme.Apply(Application.Current!);
                    Easing.WaitUntilSteady(board.Window);
                    saved.Add(Pictures.Save(board.Window, "library-save-failed-" + theme.Name.ToLowerInvariant(), TestContext));
                }

                return (result, board.Shell.Notice, board.Shell.NoticeStrip.StandingNotices.Select(notice => $"{notice.Kind} {notice.Key}: {notice.Text}").ToArray(), stripText, saved.ToArray());
            }
            finally
            {
                ThemeCase.Light.Apply(Application.Current!);
            }
        });

        Assert.AreEqual(SaveOutcomeKind.Failed, outcome.Kind);
        Assert.IsFalse(string.IsNullOrWhiteSpace(outcome.Message), "The failure carries no message.");
        Assert.AreEqual("PaperRoute could not save your data: " + outcome.Message, line);
        CollectionAssert.AreEqual(new[] { "Failure save-failed: Warning: latest changes were not saved." }, notices);
        StringAssert.Contains(strip, LibrarySaveReport.NotSavedWarning, "The strip does not draw the standing warning.");
        StringAssert.Contains(strip, line, "The strip does not draw the failure line.");
        foreach (string picture in pictures)
        {
            Assert.IsTrue(File.Exists(picture), $"No picture at {picture}.");
        }
    }

    // The standing warning stays while results come and go, is shown once
    // for a run of failures (a screen reader hears it once), and is withdrawn
    // by the first good save, whose line is today's (design W-11).
    [TestMethod]
    public void TheFailureNoticeStaysInTheWindowUntilAGoodSave()
    {
        using DiskLibrarySession session = OpenExample();
        string blocker = BlockTheSave();

        (int afterFirst, int afterResult, int afterSecond, int shown, int afterGood, string line) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            int added = 0;
            ((INotifyCollectionChanged)board.Shell.NoticeStrip.StandingNotices).CollectionChanged += (_, e) =>
            {
                if (e.Action == NotifyCollectionChangedAction.Add)
                {
                    added++;
                }
            };

            Assert.AreEqual(SaveOutcomeKind.Failed, SaveThroughTheReport(board, session).Kind);
            int first = board.Shell.NoticeStrip.StandingNotices.Count;
            ((IInteractions)board.Shell).Notice("Another result.");
            int result = board.Shell.NoticeStrip.StandingNotices.Count;
            Assert.AreEqual(SaveOutcomeKind.Failed, SaveThroughTheReport(board, session).Kind);
            int second = board.Shell.NoticeStrip.StandingNotices.Count;

            Directory.Delete(blocker);
            Assert.AreEqual(SaveOutcomeKind.Saved, SaveThroughTheReport(board, session).Kind);
            return (first, result, second, added, board.Shell.NoticeStrip.StandingNotices.Count, board.Shell.Notice);
        });

        Assert.AreEqual(1, afterFirst, "No standing warning after the failure.");
        Assert.AreEqual(1, afterResult, "Another result took the standing warning away.");
        Assert.AreEqual(1, afterSecond, "A second failure changed the standing warning.");
        Assert.AreEqual(1, shown, "The standing warning was shown again for the second failure.");
        Assert.AreEqual(0, afterGood, "The good save did not withdraw the standing warning.");
        StringAssert.StartsWith(line, "Saved locally - ");
    }

    // A listener of the session's StateChanged that throws as the save ends
    // stops the listeners after it, the shell's among them (design W-1,
    // W-10): the shell reads the state again on LibraryChanged and in the
    // report, so the busy flag falls, input is not held, and the line comes
    // from the session's state; the fault still reaches the writer.
    [TestMethod]
    public void AListenerThatThrowsDoesNotLeaveTheWindowWaiting()
    {
        using DiskLibrarySession session = OpenExample();
        var thrown = new InvalidOperationException("A listener failed.");
        session.StateChanged += (_, _) =>
        {
            if (!session.IsWorking)
            {
                throw thrown;
            }
        };

        (Exception? fault, bool busy, string line, string typed) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            TextBox search = board.Find<TextBox>("SearchBox");
            Assert.IsTrue(search.Focus(NavigationMethod.Tab), "The search box took no keyboard.");
            using var held = new HeldWork(session);
            Task<SaveOutcome> save = StartSave(board, session, held);
            held.Release();
            BoardWindow.WaitFor(() => save.IsCompleted, TimeSpan.FromSeconds(60));
            Keyboard.Type(board.Window, "q");
            Dispatcher.UIThread.RunJobs();
            return (save.Exception?.InnerException, board.Shell.Busy.IsLibraryBusy, board.Shell.Notice, board.Board.SearchText);
        });

        Assert.AreSame(thrown, fault, "The listener's fault did not reach the writer.");
        Assert.IsFalse(busy, "The busy flag stayed up after the save.");
        StringAssert.StartsWith(line, "Saved locally - ", "The line from the session's state.");
        Assert.AreEqual("q", typed, "Input is still held after the save.");
    }

    // The same fault after a save that failed (design W-10): the line is the
    // failure's first line, read from the session's SaveFailed, and the
    // standing warning shows though the shell missed StateChanged.
    [TestMethod]
    public void ASaveThatFaultsInAListenerStillShowsItsLine()
    {
        using DiskLibrarySession session = OpenExample();
        BlockTheSave();
        var thrown = new InvalidOperationException("A listener failed.");
        session.StateChanged += (_, _) =>
        {
            if (!session.IsWorking)
            {
                throw thrown;
            }
        };

        (Exception? fault, bool failed, bool busy, string line, string[] notices) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            Task<SaveOutcome> save = LibrarySaveReport.SaveAndReportAsync(session, board.Shell, CancellationToken.None);
            Assert.IsTrue(BoardWindow.WaitFor(() => save.IsCompleted, TimeSpan.FromSeconds(60)), "The save did not end.");
            Dispatcher.UIThread.RunJobs();
            return (save.Exception?.InnerException, session.SaveFailed, board.Shell.Busy.IsLibraryBusy, board.Shell.Notice,
                board.Shell.NoticeStrip.StandingNotices.Select(notice => $"{notice.Kind} {notice.Key}").ToArray());
        });

        Assert.AreSame(thrown, fault, "The listener's fault did not reach the writer.");
        Assert.IsTrue(failed, "The blocked save did not fail.");
        Assert.IsFalse(busy, "The busy flag stayed up after the save.");
        Assert.AreEqual(LibrarySaveReport.CouldNotSaveText, line, "The line from the session's state.");
        CollectionAssert.AreEqual(new[] { "Failure save-failed" }, notices);
    }

    // The example over a temporary copy, loaded.
    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The load was refused.");
        return session;
    }

    // A folder where the save writes its temporary file: the save fails
    // before it replaces manuscripts.json (LibrarySaveTests.BlockTheSave).
    private string BlockTheSave()
    {
        string blocker = Path.Combine(_root, "data", "manuscripts.tmp");
        Directory.CreateDirectory(blocker);
        return blocker;
    }

    // Starts a save through the report, as a writer does, and returns once
    // its worker is held. Call inside Headless.Run.
    private static Task<SaveOutcome> StartSave(BoardWindow board, ILibrarySession session, HeldWork held, Func<DateTime>? clock = null)
    {
        Task<SaveOutcome> save = LibrarySaveReport.SaveAndReportAsync(session, board.Shell, CancellationToken.None, clock);
        held.WaitUntilHeld();
        Dispatcher.UIThread.RunJobs();
        return save;
    }

    // Releases the held save and runs the interface thread until it has
    // published and its line shows.
    private static SaveOutcome Finish(HeldWork held, Task<SaveOutcome> save)
    {
        held.Release();
        Assert.IsTrue(BoardWindow.WaitFor(() => save.IsCompleted, TimeSpan.FromSeconds(60)), "The save did not end once released.");
        Dispatcher.UIThread.RunJobs();
        return save.GetAwaiter().GetResult();
    }

    // A save through the report, not held, run to its end.
    private static SaveOutcome SaveThroughTheReport(BoardWindow board, ILibrarySession session)
    {
        Task<SaveOutcome> save = LibrarySaveReport.SaveAndReportAsync(session, board.Shell, CancellationToken.None);
        Assert.IsTrue(BoardWindow.WaitFor(() => save.IsCompleted, TimeSpan.FromSeconds(60)), "The save did not end.");
        Dispatcher.UIThread.RunJobs();
        return save.GetAwaiter().GetResult();
    }

    // What an input could change on the Board, in one line: its state, the
    // page shown, the card's menus and every scroll offset.
    private static string Describe(BoardWindow board, CardView card) =>
        $"{board.State()}; page {board.Shell.CurrentPage.Title}; menus {card.MoreMenu.IsOpen}/{card.RightClickMenu.IsOpen}; scroll " +
        string.Join(",", board.Window.GetVisualDescendants().OfType<ScrollViewer>().Select(viewer => viewer.Offset.ToString()));

    private static RadioButton RailItem(BoardWindow board, PageKey page) =>
        (board.Window.FindControl<Border>("Rail") ?? throw new AssertFailedException("The window has no rail."))
            .GetVisualDescendants().OfType<RadioButton>()
            .First(item => item.DataContext is RailItemViewModel { Page: { } key } && key == page);

    // The platform's close request as a session end or a title bar's close
    // reaches the window (not programmatic): Window.HandleClosing, the
    // handler of the platform object's Closing, which Avalonia keeps to
    // itself, so it is reached by reflection. True when the close was refused.
    private static bool PlatformClose(Window window, WindowCloseReason reason)
    {
        MethodInfo handler = typeof(Window).GetMethod("HandleClosing", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, [typeof(WindowCloseReason)])
            ?? throw new AssertFailedException("Window has no HandleClosing(WindowCloseReason).");
        return handler.Invoke(window, [reason]) is true;
    }

    // A thread of the test's own that releases the held work once the
    // interface thread is blocked after calling is set, and says whether it
    // saw it blocked.
    private static Thread ReleaseOnceBlocked(HeldWork held, Thread ui, ManualResetEventSlim calling, Action<bool> seen)
    {
        using var started = new ManualResetEventSlim();
        var releaser = new Thread(() =>
        {
            started.Set();
            calling.Wait();
            var limit = Stopwatch.StartNew();
            while ((ui.ThreadState & System.Threading.ThreadState.WaitSleepJoin) == 0 && limit.Elapsed < TimeSpan.FromSeconds(30))
            {
                Thread.Yield();
            }

            seen((ui.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0);
            held.Release();
        })
        { IsBackground = true, Name = "Shutdown test releaser" };
        releaser.Start();
        Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(30)), "The releasing thread did not start.");
        return releaser;
    }

    // The app's shell with the test's page shown, reached through the
    // navigator, as WindowFrameTests shows one.
    private static ShellViewModel ShellShowing(ILibrarySession session, FakePage page)
    {
        ShellViewModel shell = App.CreateShell(
            session,
            new PageCatalog(PageCatalog.Standard.Rows.Select(row => row.Key == page.Key ? row with { Make = _ => page } : row)));
        Assert.IsTrue(shell.Navigator.GoAsync(new PageRequest(page.Key)).GetAwaiter().GetResult(), "The navigator did not leave the Board for the test's page.");
        return shell;
    }
}
