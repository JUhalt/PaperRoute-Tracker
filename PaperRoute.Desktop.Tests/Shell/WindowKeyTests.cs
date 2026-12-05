using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// The window's keys (shell design B7, 3.3, 5.1): the key map's bindings,
// pressed as real key events through the headless window, each with the
// physical key a keyboard reports for it. Today all 13 shortcuts are in
// Form1.ProcessCmdKey (Form1.vb:2539-2600), which runs before the control
// that has the keyboard, so each works from a text box too; here the
// bindings run before any control's KeyDown. F1 keeps the trial's notice
// until the Help panel (B9).
//
// Stand-ins carry part of the acceptance (the maintainer's answer to the
// shell's question 2): five pages and Settings are pages being built, and
// Ctrl+S is shown on a test page until a page that saves arrives.
[TestClass]
public sealed partial class WindowKeyTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-WindowKeys-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        LargeLibraryFixture.WriteExample(_root);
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

    // Was TheOtherPageKeysDoNothingInTheTrial (d1 1.2), the trial's stub.
    // Ctrl+1 to Ctrl+6, above the letters and on the number pad, open the
    // page of the catalog's row with that digit (Form1.vb:2562-2580; 3.3):
    // the page shown, the rail's checked item, and the key consumed. Pressed
    // from the Board's search box, a text box, except Ctrl+1, pressed while
    // Library shows with the keyboard on its rail item.
    [TestMethod]
    [DataRow(Key.D1, 1)]
    [DataRow(Key.D2, 2)]
    [DataRow(Key.D3, 3)]
    [DataRow(Key.D4, 4)]
    [DataRow(Key.D5, 5)]
    [DataRow(Key.D6, 6)]
    [DataRow(Key.NumPad1, 1)]
    [DataRow(Key.NumPad2, 2)]
    [DataRow(Key.NumPad3, 3)]
    [DataRow(Key.NumPad4, 4)]
    [DataRow(Key.NumPad5, 5)]
    [DataRow(Key.NumPad6, 6)]
    public void CtrlDigitsOpenTheirPages(Key key, int digit)
    {
        using DiskLibrarySession session = OpenSession();
        PageCatalogRow row = PageCatalog.Standard.Rows.Single(page => page.Digit == digit);

        (string before, string shown, string checkedItems, bool handled) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Control start = row.Key == PageKey.Board ? OnTheRail(board, 1) : InTheSearchBox(board, caret: 2);
            string page = board.Shell.Navigator.Current?.Page.Name ?? "nothing";
            bool consumed = HandledOnArrival(start, key, () => board.Press(key, RawInputModifiers.Control));
            return (page, board.Shell.Navigator.Current?.Page.Name ?? "nothing", CheckedItems(board.Window), consumed);
        });

        Assert.AreNotEqual(row.Key.Name, before, "The page asked for shows before the key.");
        Assert.AreEqual(row.Key.Name, shown, $"Ctrl+{key} opened another page.");
        Assert.AreEqual(row.Label, checkedItems, $"The rail's checked items after Ctrl+{key}.");
        Assert.IsTrue(handled, $"Ctrl+{key} reached the control that has the keyboard.");
    }

    // Two rows of a catalog on one digit would give one Ctrl+digit two pages,
    // so the shell refuses such a catalog and names the digit.
    [TestMethod]
    public void ACatalogWithTwoPagesOnOneDigitIsRefused()
    {
        using DiskLibrarySession session = OpenSession();
        var catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row => row.Key == PageKey.Library ? row with { Digit = 1 } : row));

        string message = Headless.Run(() => Assert.ThrowsExactly<ArgumentException>(() => App.CreateShell(session, catalog)).Message);

        Assert.Contains("Two pages of the catalog have the digit 1.", message);
    }

    // Alt+Left and Alt+Right walk the history (Form1.vb:2582-2587; 3.1 row
    // 19): Back and Forward through Board, Library and Deadlines, the keys
    // pressed from the Board's search box whenever the Board shows; Forward
    // with nowhere to go does nothing.
    [TestMethod]
    public void AltLeftAndAltRightWalkTheHistory() =>
        Assert.AreEqual(ExpectedWalk, Walk(Key.Left, Key.Right, RawInputModifiers.Alt));

    // A keyboard's Back and Forward keys do the same (Form1.vb:2582-2587),
    // sent with both the logical and the physical key set, as Windows and
    // X11 both deliver them (X11 fills the logical key from the physical one
    // when no key symbol matches).
    [TestMethod]
    public void BrowserKeysWalkTheHistory() =>
        Assert.AreEqual(ExpectedWalk, Walk(Key.BrowserBack, Key.BrowserForward, RawInputModifiers.None));

    // Today Alt+Left and Alt+Right return True whatever history holds
    // (Form1.vb:2582-2587; critic S10): with the keyboard in the Board's
    // search box and history empty, each key is consumed before the box sees
    // it, so the caret does not move, and nothing else changes.
    [TestMethod]
    public void AltLeftWithNoHistoryIsConsumed()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session);
            board.Board.SearchText = "memory";
            Dispatcher.UIThread.RunJobs();
            if (board.Shell.Navigator.BackHistory.Count + board.Shell.Navigator.ForwardHistory.Count != 0)
            {
                found.Add("History is not empty at the start");
            }

            string notice = board.Shell.Notice;
            foreach (Key key in new[] { Key.Left, Key.Right })
            {
                TextBox search = (TextBox)InTheSearchBox(board, caret: 3);
                bool handled = HandledOnArrival(search, key, () => board.Press(key, RawInputModifiers.Alt));
                if (!handled)
                {
                    found.Add($"Alt+{key} reached the search box");
                }

                if (search.CaretIndex != 3 || !string.IsNullOrEmpty(search.SelectedText))
                {
                    found.Add($"Alt+{key} moved the caret to {search.CaretIndex} or selected \"{search.SelectedText}\"");
                }

                if (!ReferenceEquals(board.Shell.CurrentPage, board.Board) || board.Shell.Notice != notice || board.Board.SearchText != "memory")
                {
                    found.Add($"Alt+{key} changed the page ({board.Shell.Navigator.Current}), the notice (\"{board.Shell.Notice}\") or the search (\"{board.Board.SearchText}\")");
                }
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // Ctrl+F (Form1.vb:2553-2560) from a page being built (Library, the
    // keyboard on its rail item) and from Settings: the Board shows, and the
    // Board's view, asked by the Board, puts the keyboard in its search box
    // with the text selected; the window no longer finds the Board's view.
    [TestMethod]
    public void CtrlFOpensTheBoardAndSelectsTheSearch()
    {
        using DiskLibrarySession session = OpenSession();

        (List<string> problems, int requests) = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session);
            int asked = 0;
            board.Board.SearchFocusRequested += (_, _) => asked++;
            board.Board.SearchText = "memory";
            Dispatcher.UIThread.RunJobs();
            TextBox search = board.Find<TextBox>("SearchBox");
            foreach ((string from, Func<Control> start) in new (string, Func<Control>)[] { ("Library", () => OnTheRail(board, 1)), ("Settings", () => OnSettings(board)) })
            {
                Control at = start();
                if (ReferenceEquals(board.Shell.CurrentPage, board.Board))
                {
                    found.Add($"From {from}: the Board shows before the key");
                }

                bool handled = HandledOnArrival(at, Key.F, () => board.Press(Key.F, RawInputModifiers.Control));
                if (!handled || !ReferenceEquals(board.Shell.CurrentPage, board.Board) || CheckedItems(board.Window) != "Board")
                {
                    found.Add($"From {from}: consumed {handled}, the page shown {board.Shell.Navigator.Current}, the rail checks \"{CheckedItems(board.Window)}\"");
                }

                if (!ReferenceEquals(board.Focused(), search) || search.SelectedText != "memory")
                {
                    found.Add($"From {from}: the keyboard is on {board.Focused()} with \"{search.SelectedText}\" selected");
                }
            }

            return (found, asked);
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
        Assert.AreEqual(2, requests, "The Board was not asked for its search once per Ctrl+F.");
    }

    // Ctrl+S saves only a page that saves (Form1.vb:2546-2551): elsewhere it
    // passes on to the control that has the keyboard, as today's does off
    // the manuscript page. On the Board (no saving page) from its search box;
    // on a saving page that cannot save now; and on the Board again while a
    // saving page that could save is kept, hidden.
    [TestMethod]
    public void CtrlSPassesOnWhenThePageCannotSave()
    {
        using DiskLibrarySession session = OpenSession();
        var page = new SavingPage(PageKey.Library);

        (List<string> problems, int saves) = Headless.Run(() =>
        {
            var found = new List<string>();
            MainWindow window = ShowShell(ShellWithSavingLibrary(session, page), session);
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                TextBox search = window.FindControl<BoardView>("BoardView")!.FindControl<TextBox>("SearchBox")!;
                search.Focus(NavigationMethod.Pointer);
                if (HandledOnArrival(search, Key.S, () => Keyboard.Press(window, Key.S, RawInputModifiers.Control)))
                {
                    found.Add("On the Board, Ctrl+S did not reach the search box");
                }

                RadioButton library = RailPages(window)[1];
                Click(window, library);
                library.Focus();
                if (!ReferenceEquals(shell.CurrentPage, page))
                {
                    found.Add($"The click on Library showed {shell.Navigator.Current}");
                }

                if (HandledOnArrival(library, Key.S, () => Keyboard.Press(window, Key.S, RawInputModifiers.Control)))
                {
                    found.Add("On a page that cannot save now, Ctrl+S did not reach the rail item");
                }

                page.CanSave = true;
                RadioButton boardItem = RailPages(window)[0];
                Click(window, boardItem);
                boardItem.Focus();
                if (HandledOnArrival(boardItem, Key.S, () => Keyboard.Press(window, Key.S, RawInputModifiers.Control)))
                {
                    found.Add("On the Board, with the saving page kept, Ctrl+S did not reach the rail item");
                }

                return (found, page.Saves);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
        Assert.AreEqual(0, saves, "A page was saved.");
    }

    // Ctrl+S on a page that saves and can save now (a test page standing for
    // the manuscript page until build 9, the maintainer's answer to question
    // 2): the page saves once, and the key is consumed.
    [TestMethod]
    public void CtrlSSavesAPageThatSaves()
    {
        using DiskLibrarySession session = OpenSession();
        var page = new SavingPage(PageKey.Library) { CanSave = true };

        (bool handled, int saves) = Headless.Run(() =>
        {
            MainWindow window = ShowShell(ShellWithSavingLibrary(session, page), session);
            try
            {
                RadioButton library = RailPages(window)[1];
                Click(window, library);
                library.Focus();
                Assert.AreSame(page, ((ShellViewModel)window.DataContext!).CurrentPage, "The click on Library did not show the saving page.");
                return (HandledOnArrival(library, Key.S, () => Keyboard.Press(window, Key.S, RawInputModifiers.Control)), page.Saves);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.IsTrue(handled, "Ctrl+S reached the rail item though the page saved.");
        Assert.AreEqual(1, saves, "The page was not saved once.");
    }

    // The Save command follows the page's CanSave with no change of page
    // (macOS design MC0, 5.1). A key asks CanExecute at the press, but the
    // Mac menu bar's Save item shows the state it was last told, which only
    // CanExecuteChanged refreshes. Without the shell's forwarding a flip of
    // CanSave raises nothing.
    [TestMethod]
    public void SaveCommandFollowsThePagesCanSave()
    {
        using DiskLibrarySession session = OpenSession();
        var page = new SavingPage(PageKey.Library);

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            ShellViewModel shell = ShellWithSavingPages(session, page);
            ShowPage(shell, PageKey.Library);
            int raised = 0;
            shell.SavePageCommand.CanExecuteChanged += (_, _) => raised++;
            foreach (bool canSave in new[] { true, false, true })
            {
                raised = 0;
                page.CanSave = canSave;
                if (raised != 1)
                {
                    found.Add($"With CanSave set to {canSave} and no change of page, the Save command raised CanExecuteChanged {raised} times, not once.");
                }

                if (shell.SavePageCommand.CanExecute(null) != canSave)
                {
                    found.Add($"With CanSave set to {canSave}, the Save command's CanExecute was {!canSave}.");
                }
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // The shell listens only to the saving page shown (macOS design MC0,
    // 5.1): after a page change the old page's signal raises nothing, the
    // old page keeps no listener of the shell's, and a page shown again is
    // listened to once.
    [TestMethod]
    public void TheSubscriptionMovesWithThePage()
    {
        using DiskLibrarySession session = OpenSession();
        var library = new SavingPage(PageKey.Library);
        var journals = new SavingPage(PageKey.Journals);

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            ShellViewModel shell = ShellWithSavingPages(session, library, journals);
            int raised = 0;
            shell.SavePageCommand.CanExecuteChanged += (_, _) => raised++;

            // Each saving page's listeners, and the raises a flip of its
            // CanSave gives, against one for the page shown and none else.
            void Check(string when, int libraryExpected, int journalsExpected)
            {
                foreach ((SavingPage page, int expected) in new[] { (library, libraryExpected), (journals, journalsExpected) })
                {
                    if (page.Listeners != expected)
                    {
                        found.Add($"{when}: {page.Title}'s CanSaveChanged had {page.Listeners} listeners, not {expected}.");
                    }

                    raised = 0;
                    page.CanSave = !page.CanSave;
                    if (raised != expected)
                    {
                        found.Add($"{when}: a flip of {page.Title}'s CanSave raised the Save command's CanExecuteChanged {raised} times, not {expected}.");
                    }
                }
            }

            Check("The Board shown first", 0, 0);
            ShowPage(shell, PageKey.Library);
            Check("Library shown", 1, 0);
            ShowPage(shell, PageKey.Journals);
            Check("Journals shown after Library", 0, 1);
            ShowPage(shell, PageKey.Board);
            Check("The Board shown after Journals", 0, 0);
            ShowPage(shell, PageKey.Library);
            Check("Library shown again", 1, 0);

            // The page shown, asked for again with a section, stays shown:
            // the navigator only takes the new section, yet raises
            // CurrentChanged, as the manuscript page's sections will. The
            // shell must not listen to the same page twice.
            PageRequest before = shell.Navigator.Current!;
            Task<bool> again = shell.Navigator.GoAsync(new PageRequest(PageKey.Library, Section: "Probe"));
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(again.IsCompletedSuccessfully && again.Result, "The navigator refused Library with a section.");
            Assert.AreNotEqual(before, shell.Navigator.Current, "Library with a section did not change the navigator's Current, so CurrentChanged was not raised.");
            Assert.AreSame(library, shell.CurrentPage, "Library with a section did not keep the same page shown.");
            Check("Library asked again for a section", 1, 0);

            // Back and Forward raise CurrentChanged on their own path.
            Task<bool> back = shell.Navigator.GoBackAsync();
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(back.IsCompletedSuccessfully && back.Result, "Back did not move.");
            Assert.AreEqual<PageKey?>(PageKey.Board, shell.Navigator.Current?.Page, "Back from Library did not show the Board.");
            Check("The Board shown by Back", 0, 0);
            Task<bool> forward = shell.Navigator.GoForwardAsync();
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(forward.IsCompletedSuccessfully && forward.Result, "Forward did not move.");
            Assert.AreSame(library, shell.CurrentPage, "Forward from the Board did not show Library.");
            Check("Library shown by Forward", 1, 0);
            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // Avalonia walks key bindings from the focused element up to the window
    // (KeyboardDevice), so a page's own binding for one of the window's keys
    // wins inside that page (shell design 2.3): with a binding for F1 on the
    // Board's view, F1 in the Board's search box runs the page's command and
    // not the window's notice; with the keyboard on the rail, outside the
    // page, F1 is the window's again.
    [TestMethod]
    public void APagesOwnBindingWinsOverTheWindows()
    {
        using DiskLibrarySession session = OpenSession();

        (int inPage, string noticeInPage, int onRail, string noticeOnRail) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            int pressed = 0;
            board.View.KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F1), Command = new RelayCommand(() => pressed++) });
            _ = InTheSearchBox(board, caret: 0);
            board.Press(Key.F1);
            int page = pressed;
            string notice = board.Shell.Notice;
            _ = OnTheRail(board, 0);
            board.Press(Key.F1);
            return (page, notice, pressed, board.Shell.Notice);
        });

        Assert.AreEqual(1, inPage, "F1 in the page did not run the page's own binding.");
        Assert.AreNotEqual(ShellViewModel.HelpNotice, noticeInPage, "F1 in the page also ran the window's.");
        Assert.AreEqual(1, onRail, "F1 on the rail ran the page's binding.");
        Assert.AreEqual(ShellViewModel.HelpNotice, noticeOnRail, "F1 on the rail did not run the window's (the tooth).");
    }

    // While a card's menu is open, the window's keys do not act, as today's
    // open menu takes the keys before the form does (shell design 3.3): with
    // the More menu opened by a click on the card's More button and by Enter
    // on it, and the right-click menu by a right click on the card, each key
    // leaves the Board shown, the notice and the keyboard as they were. Once
    // the menus are closed, Alt+Right goes Forward to Library, which history
    // still holds only if no key moved the page under a menu (the tooth).
    // Avalonia leaves the keyboard on the control that opened the menu, so
    // without the window's hold the bindings run under the menu.
    [TestMethod]
    public void ShortcutsDoNotActWhileTheCardMenuIsOpen()
    {
        using DiskLibrarySession session = OpenSession();

        (List<string> problems, string afterClose) = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session);

            // Library ahead in Forward, so Alt+Right has somewhere to go.
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Library)).GetAwaiter().GetResult(), "The navigator did not show Library.");
            Assert.IsTrue(board.Shell.Navigator.GoBackAsync().GetAwaiter().GetResult(), "Back did not return to the Board.");
            Dispatcher.UIThread.RunJobs();

            CardView card = board.Cards("PipelineShelf")[0];
            Button more = card.Part<Button>("More");
            Border body = card.Part<Border>("Card");
            TextBox search = board.Find<TextBox>("SearchBox");
            var openings = new (string Name, MenuFlyout Menu, Action Open)[]
            {
                ("a click on More", card.MoreMenu, () => board.Click(more)),
                ("Enter on More", card.MoreMenu, () =>
                {
                    more.Focus(NavigationMethod.Tab);
                    Dispatcher.UIThread.RunJobs();
                    board.Press(Key.Enter);
                }),
                ("a right click on the card", card.RightClickMenu, () => board.ClickAt(body, new Point(body.Bounds.Width / 2, 5), MouseButton.Right)),
            };
            var chords = new (Key Key, RawInputModifiers Modifiers)[]
            {
                (Key.D2, RawInputModifiers.Control),
                (Key.NumPad4, RawInputModifiers.Control),
                (Key.F, RawInputModifiers.Control),
                (Key.Right, RawInputModifiers.Alt),
                (Key.BrowserForward, RawInputModifiers.None),
                (Key.F1, RawInputModifiers.None),
            };
            foreach ((string opening, MenuFlyout menu, Action open) in openings)
            {
                foreach ((Key key, RawInputModifiers modifiers) in chords)
                {
                    string notice = board.Shell.Notice;
                    open();
                    if (!menu.IsOpen)
                    {
                        found.Add($"{opening} did not open the card's menu");
                        continue;
                    }

                    board.Press(key, modifiers);
                    if (!ReferenceEquals(board.Shell.CurrentPage, board.Board) || board.Shell.Notice != notice || ReferenceEquals(board.Focused(), search))
                    {
                        found.Add($"{modifiers}+{key} with the menu opened by {opening}: the page shown {board.Shell.Navigator.Current}, the notice \"{board.Shell.Notice}\", the keyboard on {board.Focused()}");
                    }

                    menu.Hide();
                    Dispatcher.UIThread.RunJobs();
                    if (!ReferenceEquals(board.Shell.CurrentPage, board.Board))
                    {
                        Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult(), "The navigator did not show the Board again.");
                        Dispatcher.UIThread.RunJobs();
                    }
                }
            }

            // Forward still holds Library only if no key moved under a menu.
            _ = OnTheRail(board, 0);
            board.Press(Key.Right, RawInputModifiers.Alt);
            return (found, board.Shell.Navigator.Current?.Page.Name ?? "nothing");
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
        Assert.AreEqual(PageKey.Library.Name, afterClose, "Alt+Right with the menus closed did not go Forward to Library (the tooth).");
    }

    // Every shortcut a tooltip or a description in the window names is one of
    // the window's key bindings: the rail's "Library (Ctrl+2)" and "User Guide
    // (F1)", the Board's "Opens the Deadlines page (Ctrl+4).", and whatever
    // a page shown names, each page of the catalog visited in turn. Before
    // the key map, the rail named Ctrl+2 to Ctrl+6 and nothing bound them.
    // The tooth: a planted "Opens Reports (Ctrl+7)." is reported.
    [TestMethod]
    public void EveryShortcutTheWindowNamesIsBound()
    {
        using DiskLibrarySession session = OpenSession();

        (List<string> unbound, List<string> named, List<string> planted) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            var texts = new List<(string Where, string Text)>();
            foreach (PageCatalogRow row in PageCatalog.Standard.Rows)
            {
                Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(row.Key)).GetAwaiter().GetResult(), $"The navigator did not show {row.Key}.");
                Dispatcher.UIThread.RunJobs();
                texts.AddRange(TextsOf(board.Window));
            }

            List<KeyGesture> bound = [.. board.Window.KeyBindings.Select(binding => binding.Gesture)];
            return (UnboundNames(texts, bound), texts.SelectMany(text => NamedKeys(text.Text)).Distinct().ToList(),
                    UnboundNames([("a planted tooltip", "Opens Reports (Ctrl+7).")], bound));
        });

        Assert.IsEmpty(unbound, string.Join(Environment.NewLine, unbound));
        foreach (string name in new[] { "Ctrl+1", "Ctrl+2", "Ctrl+6", "Ctrl+4", "F1" })
        {
            CollectionAssert.Contains(named, name, $"The window's texts do not name {name}: the scan misses them.");
        }

        Assert.AreEqual("a planted tooltip names Ctrl+7: \"Opens Reports (Ctrl+7).\"", string.Join(" | ", planted), "The planted unbound key is not reported (the tooth).");
    }

    private const string ExpectedWalk =
        "Ctrl+2: Library | Ctrl+4: Deadlines | Back: Library | Back: Board | Forward: Library | Forward: Deadlines | Forward: Deadlines | Back: Library | back history: Board | forward history: Deadlines";

    // Board, Ctrl+2, Ctrl+4, then Back, Back, Forward, Forward, Forward, Back
    // with the keys given: the page shown after each, then the two history
    // stacks, the entry each key takes first. The keyboard is in the Board's
    // search box whenever the Board shows, else on the checked rail item.
    private string Walk(Key back, Key forward, RawInputModifiers modifiers)
    {
        using DiskLibrarySession session = OpenSession();
        return Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            var steps = new List<string>();
            void Step(string name, Key key, RawInputModifiers held)
            {
                Control at = ReferenceEquals(board.Shell.CurrentPage, board.Board)
                    ? InTheSearchBox(board, caret: 1)
                    : OnTheRail(board, board.Shell.RailPages.ToList().FindIndex(item => item.IsSelected));
                bool handled = HandledOnArrival(at, key, () => board.Press(key, held));
                steps.Add($"{name}: {board.Shell.Navigator.Current?.Page.Name}" + (handled ? string.Empty : " (not consumed)"));
            }

            Step("Ctrl+2", Key.D2, RawInputModifiers.Control);
            Step("Ctrl+4", Key.D4, RawInputModifiers.Control);
            Step("Back", back, modifiers);
            Step("Back", back, modifiers);
            Step("Forward", forward, modifiers);
            Step("Forward", forward, modifiers);
            Step("Forward", forward, modifiers);
            Step("Back", back, modifiers);
            steps.Add("back history: " + string.Join(", ", board.Shell.Navigator.BackHistory.Select(entry => entry.Page.Name)));
            steps.Add("forward history: " + string.Join(", ", board.Shell.Navigator.ForwardHistory.Select(entry => entry.Page.Name)));
            return string.Join(" | ", steps);
        });
    }

    // Whether the key was handled when its KeyDown reached the control: the
    // window's bindings run before the event is raised, so a key they take
    // arrives handled and the control does nothing with it. ShellViewTests
    // uses it too.
    internal static bool HandledOnArrival(Control at, Key key, Action press)
    {
        bool? handled = null;
        void Record(object? sender, KeyEventArgs e)
        {
            if (e.Key == key)
            {
                handled = e.Handled;
            }
        }

        at.AddHandler(InputElement.KeyDownEvent, Record, RoutingStrategies.Tunnel, handledEventsToo: true);
        try
        {
            press();
        }
        finally
        {
            at.RemoveHandler(InputElement.KeyDownEvent, Record);
        }

        return handled ?? throw new AssertFailedException($"{key}'s KeyDown never reached {at}.");
    }

    // The keyboard in the Board's search box, its caret where given and
    // nothing selected, as a person who clicked into it.
    private static Control InTheSearchBox(BoardWindow board, int caret)
    {
        TextBox search = board.Find<TextBox>("SearchBox");
        search.Focus(NavigationMethod.Pointer);
        search.ClearSelection();
        search.CaretIndex = Math.Min(caret, search.Text?.Length ?? 0);
        Dispatcher.UIThread.RunJobs();
        Assert.AreSame(search, board.Focused(), "The search box did not take the keyboard.");
        return search;
    }

    // The rail page at that place clicked, if it is not the page shown, and
    // the keyboard on it.
    private static Control OnTheRail(BoardWindow board, int index)
    {
        RadioButton item = RailPages(board.Window)[index];
        if (item.IsChecked != true)
        {
            board.Click(item);
        }

        item.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        Assert.AreSame(item, board.Focused(), $"The rail item {AutomationProperties.GetName(item)} did not take the keyboard.");
        return item;
    }

    // Settings clicked at the rail's foot, and the keyboard on its button.
    private static Control OnSettings(BoardWindow board)
    {
        Button settings = RailCommands(board.Window)[1];
        board.Click(settings);
        settings.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        Assert.AreEqual(PageKey.Settings, board.Shell.Navigator.Current?.Page, "The click on Settings did not show it.");
        return settings;
    }

    // The shortcut names in a text, as the guide writes them: Ctrl, Alt or
    // Shift with a key ("Ctrl+2", "Alt+Left"), a function key ("F1"), or a
    // keyboard's Browser key.
    private static List<string> NamedKeys(string text) =>
        [.. NamedKeyPattern().Matches(text).Select(match => match.Value)];

    // Each named shortcut no binding has, with where it was and its text. A
    // name the guide's parser cannot read is reported too.
    private static List<string> UnboundNames(IEnumerable<(string Where, string Text)> texts, IReadOnlyList<KeyGesture> bound)
    {
        var found = new List<string>();
        foreach ((string where, string text) in texts)
        {
            foreach (string name in NamedKeys(text))
            {
                KeyGesture gesture;
                try
                {
                    (Key key, RawInputModifiers modifiers) = Keyboard.Parse(name);
                    gesture = new KeyGesture(key, ToKeyModifiers(modifiers));
                }
                catch (ArgumentException e)
                {
                    found.Add($"{where} names {name}, which is not a key name: {e.Message}");
                    continue;
                }

                if (!bound.Contains(gesture))
                {
                    found.Add($"{where} names {name}: \"{text}\"");
                }
            }
        }

        return [.. found.Distinct()];
    }

    private static KeyModifiers ToKeyModifiers(RawInputModifiers modifiers) =>
        (modifiers.HasFlag(RawInputModifiers.Control) ? KeyModifiers.Control : KeyModifiers.None)
        | (modifiers.HasFlag(RawInputModifiers.Alt) ? KeyModifiers.Alt : KeyModifiers.None)
        | (modifiers.HasFlag(RawInputModifiers.Shift) ? KeyModifiers.Shift : KeyModifiers.None);

    // Every tooltip and description in the window, shown or hidden, with the
    // control's automation id or type.
    private static IEnumerable<(string Where, string Text)> TextsOf(Window window)
    {
        foreach (Control control in window.GetVisualDescendants().OfType<Control>().Prepend(window))
        {
            string where = AutomationProperties.GetAutomationId(control) is { Length: > 0 } id ? id : control.GetType().Name;
            if (ToolTip.GetTip(control) is string tip && tip.Length > 0)
            {
                yield return (where + "'s tooltip", tip);
            }

            if (AutomationProperties.GetHelpText(control) is { Length: > 0 } help)
            {
                yield return (where + "'s description", help);
            }
        }
    }

    [GeneratedRegex(@"(?<![\w+])(?:(?:(?:Ctrl|Alt|Shift)\+)+(?:Page Up|Page Down|Browser Back|Browser Forward|[A-Za-z0-9]+)|F(?:1[0-2]|[1-9])\b|Browser Back|Browser Forward)", RegexOptions.CultureInvariant)]
    private static partial Regex NamedKeyPattern();

    private static string CheckedItems(Window window) =>
        string.Join(", ", RailPages(window).Where(radio => radio.IsChecked == true).Select(AutomationProperties.GetName));

    private static IReadOnlyList<RadioButton> RailPages(Window window) =>
        (window.FindControl<ItemsControl>("RailPages") ?? throw new AssertFailedException("The window has no rail pages."))
            .GetVisualDescendants().OfType<RadioButton>().ToList();

    private static IReadOnlyList<Button> RailCommands(Window window) =>
        (window.FindControl<ItemsControl>("RailCommands") ?? throw new AssertFailedException("The window has no rail commands."))
            .GetVisualDescendants().OfType<Button>().ToList();

    // The standard catalog with Library made as the test's saving page.
    private static ShellViewModel ShellWithSavingLibrary(ILibrarySession session, SavingPage page) =>
        App.CreateShell(session, new PageCatalog(PageCatalog.Standard.Rows.Select(row => row.Key == PageKey.Library ? row with { Make = _ => page } : row)));

    // The standard catalog with each given page made as its own row's page.
    private static ShellViewModel ShellWithSavingPages(ILibrarySession session, params SavingPage[] pages) =>
        App.CreateShell(session, new PageCatalog(PageCatalog.Standard.Rows.Select(row => pages.FirstOrDefault(candidate => candidate.Key == row.Key) is SavingPage page ? row with { Make = _ => page } : row)));

    // Shows a page through the shell's navigator, with no window: the move
    // ends at once, as the shell's first move to the Board does.
    private static void ShowPage(ShellViewModel shell, PageKey key)
    {
        Task<bool> go = shell.Navigator.GoAsync(new PageRequest(key));
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(go.IsCompletedSuccessfully && go.Result, $"The navigator did not show {key.Name}.");
        Assert.AreEqual<PageKey?>(key, shell.Navigator.Current?.Page, $"The navigator did not show {key.Name}.");
    }

    // The window over a shell whose library is loaded already, as
    // BoardWindow.Show makes it.
    private static MainWindow ShowShell(ShellViewModel shell, ILibrarySession session)
    {
        shell.Board.Render();
        ((IInteractions)shell).Notice(session.StartupNotice);
        var window = new MainWindow { DataContext = shell, Width = 1280, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Click(Window window, Control control)
    {
        Point centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)
            ?? throw new AssertFailedException($"{control} is not in the window.");
        window.MouseMove(centre, RawInputModifiers.None);
        window.MouseDown(centre, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(centre, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    private DiskLibrarySession OpenSession()
    {
        var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // A page Ctrl+S can save (shell design 2.3), standing for the manuscript
    // page until build 9; it has no view, so the host shows nothing for it.
    // Its CanSave raises CanSaveChanged when it changes, as the interface
    // asks of a saving page (macOS design MC0).
    private sealed class SavingPage(PageKey key) : IPage, ISavingPage
    {
        private bool _canSave;

        public event EventHandler? CanSaveChanged;

        public PageKey Key => key;

        public string Title => key.Name;

        public bool CanSave
        {
            get => _canSave;
            set
            {
                if (_canSave != value)
                {
                    _canSave = value;
                    CanSaveChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        // How many listen to CanSaveChanged now.
        public int Listeners => CanSaveChanged?.GetInvocationList().Length ?? 0;

        public int Saves { get; private set; }

        public Task SaveAsync()
        {
            Saves++;
            return Task.CompletedTask;
        }
    }
}
