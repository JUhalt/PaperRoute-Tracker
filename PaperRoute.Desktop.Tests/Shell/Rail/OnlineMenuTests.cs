using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell.Rail;

// The Online button's menu in the app's own window, headless (#420, build 5):
// a press opens it, by a click, Enter, Space or a screen reader, and so do a
// right-click, the menu key and Shift+F10, always the one menu and once;
// Work Offline turns every online service off and back on, in the gate and in
// the settings file; Online Services... opens that tab of Settings; Esc gives
// the keyboard back to the button. Each with the rail expanded and collapsed.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class OnlineMenuTests : StorageCheckedTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(10);

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-OnlineMenu-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        LargeLibraryFixture.WriteExample(_root);
    }

    [TestCleanup]
    public void Clean()
    {
        OnlineAccess.Configure(new OnlineServicesSettings());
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

    // Each way opens the menu once, with both items and the keyboard on the
    // first, above the button; Esc closes it and the keyboard is on the
    // button again; and no way opens a page by itself.
    [TestMethod]
    public void EveryWayOpensTheOneMenuAndEscGivesTheKeyboardBack()
    {
        using DiskLibrarySession session = OpenSession();
        List<string> rows = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Button online = Online(board);
            MenuFlyout menu = Menu(online);
            int opened = 0;
            menu.Opened += (_, _) => opened++;
            var ways = new (string Name, Action Take)[]
            {
                ("a click", () => board.Click(online)),
                ("Enter", () => FocusAnd(online, () => board.Press(Key.Enter))),
                ("Space", () => FocusAnd(online, () => board.Press(Key.Space))),
                ("a right-click", () => RightClick(board, online)),
                ("Shift+F10", () => FocusAnd(online, () => board.Press(Key.F10, RawInputModifiers.Shift))),
                ("the menu key", () => FocusAnd(online, () => board.Press(Key.Apps))),
                ("a screen reader's press", () => ((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(online)).Invoke()),
                ("a screen reader's expand", () => ((IExpandCollapseProvider)ControlAutomationPeer.CreatePeerForElement(online)).Expand()),
            };

            var found = new List<string>();
            foreach (bool collapsed in new[] { false, true })
            {
                Assert.AreEqual(collapsed, board.Shell.IsRailCollapsed);
                foreach ((string name, Action take) in ways)
                {
                    opened = 0;
                    take();
                    Dispatcher.UIThread.RunJobs();
                    MenuItem[] items = [.. menu.Items.OfType<MenuItem>()];
                    string open = $"opened {opened}, open {menu.IsOpen}, {string.Join(" and ", items.Select(AutomationProperties.GetName))}, " +
                                  $"keyboard on {(FocusWalk.Focused(board.Window) as MenuItem)?.Header}";
                    board.Press(Key.Escape);
                    found.Add($"{(collapsed ? "collapsed" : "expanded")}, {name}: {open}; after Esc open {menu.IsOpen}, " +
                              $"keyboard on the button {ReferenceEquals(online, FocusWalk.Focused(board.Window))}, page {board.Shell.Navigator.Current?.Page.Name}");
                }

                board.Shell.ToggleRailCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
            }

            return found;
        });

        string[] names = ["a click", "Enter", "Space", "a right-click", "Shift+F10", "the menu key", "a screen reader's press", "a screen reader's expand"];
        string[] expected =
        [
            .. new[] { "expanded", "collapsed" }.SelectMany(rail => names.Select(name =>
                $"{rail}, {name}: opened 1, open True, Work Offline and Online Services..., keyboard on Work Offline; after Esc open False, keyboard on the button True, page Board")),
        ];
        Assert.AreEqual(string.Join(Environment.NewLine, expected), string.Join(Environment.NewLine, rows));
    }

    // A second click on the button, or a click on the page, closes the open
    // menu and does nothing else: it does not open again, no page opens, Work
    // Offline stays as it was, and the keyboard is on the button.
    [TestMethod]
    public void AClickOutsideTheMenuClosesItAndDoesNothingElse()
    {
        using DiskLibrarySession session = OpenSession();
        List<string> rows = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Button online = Online(board);
            MenuFlyout menu = Menu(online);
            Button settings = board.Window.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetAutomationId(button) == "Rail.Settings");
            var found = new List<string>();
            foreach ((string name, Control on) in new[] { ("the button again", online), ("Settings", settings) })
            {
                board.Click(online);
                Assert.IsTrue(menu.IsOpen, name + ": the menu did not open.");
                board.Click(on);
                Dispatcher.UIThread.RunJobs();
                found.Add($"{name}: open {menu.IsOpen}, keyboard on the button {ReferenceEquals(online, FocusWalk.Focused(board.Window))}, " +
                          $"page {board.Shell.Navigator.Current?.Page.Name}, gate {OnlineAccess.IsWorkingOffline}");
            }

            return found;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "the button again: open False, keyboard on the button True, page Board, gate False",
                "Settings: open False, keyboard on the button True, page Board, gate False",
            },
            rows,
            string.Join(Environment.NewLine, rows));
    }

    // Work Offline by the keyboard and by the pointer: the gate, the settings
    // file, the button's state, the check and the line, on and off again.
    [TestMethod]
    public void WorkOfflineIsOnAndOffFromAPlainPress()
    {
        using DiskLibrarySession session = OpenSession();
        List<string> rows = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Button online = Online(board);
            MenuFlyout menu = Menu(online);
            MenuItem workOffline = Items(online)[0];
            var found = new List<string>();
            foreach (bool collapsed in new[] { false, true })
            {
                foreach (bool turnOn in new[] { true, false })
                {
                    board.Click(online);
                    Assert.IsTrue(menu.IsOpen, $"The menu did not open, rail collapsed {collapsed}, offline {OnlineAccess.IsWorkingOffline}.");
                    string before = $"checked {workOffline.IsChecked}";
                    if (turnOn)
                    {
                        board.Press(Key.Enter);
                    }
                    else
                    {
                        workOffline.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
                        menu.Hide();
                    }

                    Assert.IsTrue(BoardWindow.WaitFor(() => OnlineAccess.IsWorkingOffline == turnOn && workOffline.IsChecked == turnOn && Saved() == turnOn, s_limit), $"Work Offline did not turn {(turnOn ? "on" : "off")}.");
                    Dispatcher.UIThread.RunJobs();
                    found.Add($"{(collapsed ? "collapsed" : "expanded")}: {before}, then checked {workOffline.IsChecked}, gate {OnlineAccess.IsWorkingOffline}, saved {Saved()}, " +
                              $"\"{AutomationProperties.GetName(online)}\", open {menu.IsOpen}, keyboard on the button {ReferenceEquals(online, FocusWalk.Focused(board.Window))}, " +
                              $"page {board.Shell.Navigator.Current?.Page.Name}, {(board.Shell.Notice == (turnOn ? RailWords.NowOffline : RailWords.NowOnline) ? "today's line" : board.Shell.Notice)}");
                }

                board.Shell.ToggleRailCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
            }

            return found;
        });

        string[] expected =
        [
            .. new[] { "expanded", "collapsed" }.SelectMany(rail => new[]
            {
                $"{rail}: checked False, then checked True, gate True, saved True, \"Working offline\", open False, keyboard on the button True, page Board, today's line",
                $"{rail}: checked True, then checked False, gate False, saved False, \"Online\", open False, keyboard on the button True, page Board, today's line",
            }),
        ];
        Assert.AreEqual(string.Join(Environment.NewLine, expected), string.Join(Environment.NewLine, rows));
    }

    // A key held down on the button repeats, as a keyboard sends it: it opens
    // the menu and chooses nothing in it. Let go and pressed again, Enter does,
    // and held there it switches once.
    [TestMethod]
    [DataRow(Key.Enter, PhysicalKey.Enter)]
    [DataRow(Key.Space, PhysicalKey.Space)]
    public void AHeldKeyDoesNotSwitchWorkOffline(Key key, PhysicalKey physical)
    {
        using DiskLibrarySession session = OpenSession();
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Button online = Online(board);
            MenuFlyout menu = Menu(online);
            online.Focus(NavigationMethod.Tab);
            if (key == Key.Space)
            {
                board.Press(key);
                Assert.IsTrue(menu.IsOpen, "Space did not open the menu.");
                menu.Hide();
                Dispatcher.UIThread.RunJobs();
            }

            for (int i = 0; i < 6; i++)
            {
                board.Window.KeyPress(key, RawInputModifiers.None, physical, null);
                Dispatcher.UIThread.RunJobs();
                Assert.IsFalse(OnlineAccess.IsWorkingOffline, $"Signal {i + 1} of the held key switched Work Offline on.");
            }

            board.Window.KeyRelease(key, RawInputModifiers.None, physical, null);
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(menu.IsOpen, "The menu is not open after the key was let go.");
            Assert.IsFalse(OnlineAccess.IsWorkingOffline);

            for (int i = 0; i < 6; i++)
            {
                board.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Assert.IsTrue(BoardWindow.WaitFor(() => OnlineAccess.IsWorkingOffline, s_limit), $"Signal {i + 1} of a new press left Work Offline off.");
                Dispatcher.UIThread.RunJobs();
            }

            board.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(OnlineAccess.IsWorkingOffline, "Work Offline did not stay on.");
            return true;
        });
    }

    // Down and Enter choose Online Services..., which opens Settings at that
    // tab, online and working offline.
    [TestMethod]
    public void OnlineServicesOpensItsTabOfSettings()
    {
        using DiskLibrarySession session = OpenSession();
        List<string> rows = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Button online = Online(board);
            var found = new List<string>();
            foreach (bool offline in new[] { false, true })
            {
                OnlineAccess.Configure(new OnlineServicesSettings { WorkOffline = offline });
                Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
                Dispatcher.UIThread.RunJobs();
                online.Focus(NavigationMethod.Tab);
                board.Press(Key.Enter);
                board.Press(Key.Down);
                board.Press(Key.Enter);
                BoardWindow.WaitFor(() => board.Shell.Navigator.Current?.Page == PageKey.Settings, s_limit);
                found.Add($"{board.Shell.Navigator.Current == new PageRequest(PageKey.Settings, Section: ShellViewModel.OnlineSection)}, open {Menu(online).IsOpen}, gate {OnlineAccess.IsWorkingOffline}");
            }

            return found;
        });

        CollectionAssert.AreEqual(new[] { "True, open False, gate False", "True, open False, gate True" }, rows, string.Join(Environment.NewLine, rows));
    }

    // Where nothing can be saved Work Offline still acts, and says so.
    [TestMethod]
    public void WorkOfflineActsWhereItCannotBeSaved()
    {
        var session = new MemorySession([], LargeLibraryFixture.Today) { Kind = LibraryKind.Snapshot, SavesSettings = false };
        string notice = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            board.Click(Online(board));
            board.Press(Key.Enter);
            BoardWindow.WaitFor(() => board.Shell.Notice.StartsWith(RailWords.NowOffline, StringComparison.Ordinal), s_limit);
            return $"gate {OnlineAccess.IsWorkingOffline}, {board.Shell.Notice}";
        });

        Assert.AreEqual("gate True, " + RailWords.NowOffline + RailWords.NotKept, notice);
    }

    // What a screen reader is told: a button that shows a menu, collapsed
    // until it is open; Settings and Help show none. Work Offline is a check
    // with 1.0.x's tooltip, and Online Services... is not.
    [TestMethod]
    public void AScreenReaderIsToldOfTheMenu()
    {
        using DiskLibrarySession session = OpenSession();
        List<string> rows = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Button online = Online(board);
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(online);
            var changes = new List<string>();
            peer.PropertyChanged += (_, e) =>
            {
                if (e.Property == ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty)
                {
                    changes.Add($"{e.OldValue} to {e.NewValue}");
                }
            };
            var found = new List<string>();
            foreach (Button button in board.Window.GetVisualDescendants().OfType<RailCommandButton>())
            {
                AutomationPeer of = ControlAutomationPeer.CreatePeerForElement(button);
                IExpandCollapseProvider? menu = of.GetProvider<IExpandCollapseProvider>();
                found.Add($"{AutomationProperties.GetName(button)}: {of.GetAutomationControlType()}, {of.GetClassName()}, menu {menu?.ShowsMenu.ToString() ?? "none"} {menu?.ExpandCollapseState}");
            }

            found.Add("help: " + peer.GetHelpText());
            board.Click(online);
            found.Add($"open: {peer.GetProvider<IExpandCollapseProvider>()?.ExpandCollapseState}");
            found.AddRange(Items(online).Select(item => $"{item.Header}: {item.ToggleType}, \"{ToolTip.GetTip(item)}\", {AutomationProperties.GetAutomationId(item)}"));
            board.Press(Key.Escape);
            found.Add(string.Join(", ", changes));
            return found;
        });

        // On Linux no control has a class name to be read by (LinuxScreenReader).
        string classed = OperatingSystem.IsLinux() ? " " : "Button";
        CollectionAssert.AreEqual(
            new[]
            {
                $"Online: Button, {classed}, menu True Collapsed",
                $"Settings: Button, {classed}, menu none ",
                $"Help: Button, {classed}, menu none ",
                "help: Online: PaperRoute goes online for the features listed in Online services. Opens a menu to work offline or review Online services.",
                "open: Expanded",
                "Work Offline: CheckBox, \"Stop every online service, update checks included, until you turn this off.\", Rail.Online.WorkOffline",
                "Online Services...: None, \"\", Rail.Online.Services",
                "Collapsed to Expanded, Expanded to Collapsed",
            },
            rows,
            string.Join(Environment.NewLine, rows));
    }

    // Pictures of the open menu, the rail expanded, and collapsed and working
    // offline, in Light, Dark and a contrast theme, to look at.
    [TestMethod]
    public void PicturesOfTheOpenMenu()
    {
        using DiskLibrarySession session = OpenSession();
        foreach (ThemeCase theme in new[] { ThemeCase.Light, ThemeCase.Dark, ThemeCase.Hc1 })
        {
            Headless.Run(() =>
            {
                theme.Apply(Application.Current!);
                using BoardWindow board = BoardWindow.Show(session);
                foreach (string rail in new[] { "expanded", "collapsed" })
                {
                    board.Click(Online(board));
                    Assert.IsTrue(Menu(Online(board)).IsOpen, $"The menu did not open: {rail}, {theme}.");
                    Easing.WaitUntilSteady(board.Window);
                    Pictures.Save(board.Window, $"online-menu-{rail}-{theme}", TestContext);
                    board.Press(Key.Escape);
                    board.Shell.ToggleRailCommand.Execute(null);
                    board.Shell.WorkOfflineItem.Command.Execute(null);
                    Assert.IsTrue(BoardWindow.WaitFor(() => board.Shell.WorkOfflineItem.IsChecked == (rail == "expanded"), s_limit), "Work Offline did not follow.");
                    Dispatcher.UIThread.RunJobs();
                }

                ThemeCase.Light.Apply(Application.Current!);
                return true;
            });
        }
    }

    // Opens the button's menu with a click and chooses the item with that
    // header, for the tests of other parts that go by the rail's Online. The
    // pointer is then taken off the button: its tip, once it opens, lies over
    // the rail's Help and would take the next click there.
    internal static void Choose(BoardWindow board, Button online, string header)
    {
        board.Click(online);
        MenuFlyout menu = Menu(online);
        Assert.IsTrue(menu.IsOpen, "The Online button's menu did not open.");
        while ((FocusWalk.Focused(board.Window) as MenuItem)?.Header as string != header)
        {
            object? on = FocusWalk.Focused(board.Window);
            board.Press(Key.Down);
            Assert.AreNotSame(on, FocusWalk.Focused(board.Window), $"Down did not move on from {on} to {header}.");
        }

        board.Press(Key.Enter);
        board.Window.MouseMove(new Point(board.Window.Bounds.Width / 2, board.Window.Bounds.Height / 2), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    private static Button Online(BoardWindow board) =>
        board.Window.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetAutomationId(button) == "Rail.Online");

    private static MenuFlyout Menu(Button online) =>
        online.Flyout as MenuFlyout ?? throw new AssertFailedException("The Online button has no menu.");

    private static MenuItem[] Items(Button online) => [.. Menu(online).Items.OfType<MenuItem>()];

    private static void FocusAnd(Button online, Action press)
    {
        online.Focus(NavigationMethod.Tab);
        press();
    }

    private static void RightClick(BoardWindow board, Control control)
    {
        Point centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), board.Window)!.Value;
        board.Window.MouseMove(centre, RawInputModifiers.None);
        board.Window.MouseDown(centre, MouseButton.Right, RawInputModifiers.None);
        board.Window.MouseUp(centre, MouseButton.Right, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    private bool? Saved()
    {
        try
        {
            using var written = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(_root, "settings.json")));
            return written.RootElement.TryGetProperty("OnlineServices", out System.Text.Json.JsonElement online)
                && online.TryGetProperty("WorkOffline", out System.Text.Json.JsonElement offline)
                && offline.GetBoolean();
        }
        catch (IOException)
        {
            return null;
        }
    }

    private DiskLibrarySession OpenSession()
    {
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }
}