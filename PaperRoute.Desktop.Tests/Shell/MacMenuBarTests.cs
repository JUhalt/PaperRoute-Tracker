using System.Reflection;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Help;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Help;
using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// The main window's menu bar on a Mac (#439, build 24, MACMENU): File, Edit,
// View, Go, Window and Help after the application menu (AppMenuTests). Its
// structure and words; every row of the key map (ShellKeys.Table) on it with
// the row's Command key and the command object of the window's own key
// binding; what each item does in the real window; what is greyed and when;
// a page's own key before the window's; one press of a Mac key acting once;
// and no bar, no handler and no other key on Windows and Linux.
//
// No Mac and no menu bar here: the bar is the window's NativeMenu, as
// Avalonia.Native exports it on a Mac, and an item is chosen by running its
// command, as the exporter does. A test on Windows or Linux asks for the
// Mac's bar (MainWindow.GiveMenuBar with onMac true); on a Mac the window has
// it from the start. What only a real Mac shows is in the build's report.
[TestClass]
public sealed class MacMenuBarTests : StorageCheckedTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(10);

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-MacMenuBar-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        LargeLibraryFixture.WriteExample(_root);
        OnlineAccess.Configure(new OnlineServicesSettings());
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

    // The six menus, each item with its key, its check mark and whether it is
    // greyed, on the Board with the keyboard on the rail: the words are the
    // window's own (the rail's, the Board's search, the title bar's).
    [TestMethod]
    public void TheBarHasSixMenusInTheWindowsOwnWords()
    {
        using DiskLibrarySession session = OpenSession();
        (string[] lines, string[] want) = Headless.Run(() =>
        {
            MainWindow window = ShowMac(App.CreateShell(session, PageCatalog.Standard, KeyStyle.Mac));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                MacMenuBar bar = window.MenuBar!;
                _ = OnTheCheckedRailItem(window);
                Assert.IsFalse(string.IsNullOrEmpty(window.Title), "The window has no title for its item of the Window menu.");
                Assert.AreSame(bar.Menu, NativeMenu.GetMenu(window), "The window's menu is not the bar.");
                Assert.StartsWith(MenuWords.Search, shell.Board.SearchName, "Edit's search item and the Board's search box have different words.");
                string[] expected =
                [
                    "File: Save [Meta+S] (off) | - | Work Offline (unchecked) | Online Services... | - | Close Window [Meta+W]",
                    "Edit: Undo [Meta+Z] (off) | Redo [Shift, Meta+Z] (off) | - | Cut [Meta+X] (off) | Copy [Meta+C] (off) | Paste [Meta+V] (off) | Select All [Meta+A] (off) | - | Search the board [Meta+F]",
                    "View: " + (shell.IsRailCollapsed ? RailWords.Expand : RailWords.Collapse),
                    "Go: Back [Meta+[] | Forward [Meta+]] | - | Board [Meta+D1] | Library [Meta+D2] | Journals [Meta+D3] | Deadlines [Meta+D4] | Insights [Meta+D5] | Import & Export [Meta+D6]",
                    $"Window: Minimize [Meta+M] | Zoom | - | {window.Title} ({(window.IsActive ? "checked" : "unchecked")})",
                    "Help: PaperRoute Tracker Help [Shift, Meta+?] | Keyboard shortcuts | - | About PaperRoute Tracker",
                ];
                return (bar.Menu.Items.OfType<NativeMenuItem>().Select(top => top.Header + ": " + Line(top.Menu!)).ToArray(), expected);
            }
            finally
            {
                window.Close();
            }
        });

        CollectionAssert.AreEqual(want, lines, string.Join(Environment.NewLine, lines));
    }

    // Every row of the key map is on the bar: the item shows the row's Mac
    // key with Command and runs the command object of the window's own key
    // binding for that row, so the menu and the key cannot differ. The two
    // Browser keys, which no menu can show, are served by Back and Forward.
    // Every other key of the bar is one of the eight that are the menu's
    // alone, which no row has and the window binds nowhere; no key is on the
    // bar twice, and none is one of the application menu's.
    [TestMethod]
    public void EveryRowOfTheKeyMapIsAnItemWithTheWindowsOwnCommand()
    {
        using DiskLibrarySession session = OpenSession();
        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            MainWindow window = ShowMac(App.CreateShell(session, PageCatalog.Standard, KeyStyle.Mac));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                MacMenuBar bar = window.MenuBar!;
                Assert.HasCount(13, ShellKeys.Table);
                foreach (ShellKey row in ShellKeys.Table)
                {
                    KeyGesture? key = MacMenuBar.MenuGestureOf(row);
                    MacMenuEntry[] items = [.. bar.Entries.Where(entry => ReferenceEquals(entry.Row, row))];
                    if (key is null)
                    {
                        bool served = bar.Entries.Any(entry => entry.Row is { } other && ReferenceEquals(other.Command(shell), row.Command(shell)));
                        if (items.Length != 0 || !served)
                        {
                            found.Add($"{row.MacName}: {items.Length} items, its command on another row's item {served}");
                        }

                        continue;
                    }

                    if (items.Length != 1)
                    {
                        found.Add($"{row.MacName}: {items.Length} items");
                        continue;
                    }

                    ICommand? own = window.KeyCommand(row.MacGestures[0]);
                    if (!key.Equals(items[0].Item.Gesture) || !row.MacGestures.Contains(key))
                    {
                        found.Add($"{row.MacName}: the item's key is {(items[0].Item.Gesture is { } shown ? Describe(shown) : "none")}");
                    }

                    if (own is null || !ReferenceEquals(items[0].Own, own) || items[0].Item.Command is null)
                    {
                        found.Add($"{row.MacName}: the item does not run the command of the window's key binding");
                    }
                }

                KeyGesture[] menuOnly =
                [
                    MacMenuBar.CloseWindowGesture, MacMenuBar.MinimizeGesture, MacMenuBar.UndoGesture, MacMenuBar.RedoGesture,
                    MacMenuBar.CutGesture, MacMenuBar.CopyGesture, MacMenuBar.PasteGesture, MacMenuBar.SelectAllGesture,
                ];
                KeyGesture[] rowKeys = [.. ShellKeys.Table.SelectMany(row => row.MacGestures)];
                KeyGesture[] applicationKeys = [AppMenu.SettingsGesture, AppMenu.HideOthersGesture, new(Key.Q, KeyModifiers.Meta), new(Key.H, KeyModifiers.Meta)];
                var seen = new List<KeyGesture>();
                foreach (MacMenuEntry entry in bar.Entries)
                {
                    if (entry.Item.Gesture is not { } gesture)
                    {
                        continue;
                    }

                    if (!gesture.KeyModifiers.HasFlag(KeyModifiers.Meta) || seen.Contains(gesture) || applicationKeys.Contains(gesture))
                    {
                        found.Add($"{entry.Menu} > {entry.Item.Header}: {Describe(gesture)} has no Command, is on the bar twice, or is the application menu's");
                    }

                    seen.Add(gesture);
                    if (entry.Row is null && (!menuOnly.Contains(gesture) || rowKeys.Contains(gesture) || window.KeyCommand(gesture) is not null))
                    {
                        found.Add($"{entry.Menu} > {entry.Item.Header}: {Describe(gesture)} is no key of the menu's own, or the window binds it");
                    }
                }

                if (menuOnly.Except(seen).Any())
                {
                    found.Add("Not on the bar: " + string.Join(", ", menuOnly.Except(seen).Select(Describe)));
                }
            }
            finally
            {
                window.Close();
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // What the items do, chosen one after another in the real window: each
    // does what the window's own control or key does.
    [TestMethod]
    public void TheItemsDoWhatTheWindowsControlsDo()
    {
        using DiskLibrarySession session = OpenSession();
        List<string> steps = Headless.Run(() =>
        {
            var said = new List<string>();
            MainWindow window = ShowMac(App.CreateShell(session, PageCatalog.Standard, KeyStyle.Mac));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                MacMenuBar bar = window.MenuBar!;
                string Page() => shell.Navigator.Current?.Page.Name ?? "nothing";
                _ = OnTheCheckedRailItem(window);

                Choose(bar, MenuWords.Go, "Library");
                BoardWindow.WaitFor(() => shell.Navigator.Current?.Page == PageKey.Library, s_limit);
                said.Add("Go > Library: " + Page());
                Choose(bar, MenuWords.Go, "Insights");
                BoardWindow.WaitFor(() => shell.Navigator.Current?.Page == PageKey.Insights, s_limit);
                said.Add("Go > Insights: " + Page());
                Choose(bar, MenuWords.Go, MenuWords.Back);
                BoardWindow.WaitFor(() => shell.Navigator.Current?.Page == PageKey.Library, s_limit);
                said.Add("Go > Back: " + Page());
                Choose(bar, MenuWords.Go, MenuWords.Forward);
                BoardWindow.WaitFor(() => shell.Navigator.Current?.Page == PageKey.Insights, s_limit);
                said.Add("Go > Forward: " + Page());

                Choose(bar, MenuWords.Edit, MenuWords.Search);
                BoardWindow.WaitFor(() => ReferenceEquals(Focused(window), SearchBox(window)), s_limit);
                said.Add($"Edit > Search the board: {Page()}, the keyboard in the search box {ReferenceEquals(Focused(window), SearchBox(window))}");

                NativeMenuItem rail = bar.Entries.Single(entry => entry.Menu == MenuWords.View).Item;
                bool collapsed = shell.IsRailCollapsed;
                Choose(bar, MenuWords.View, collapsed ? RailWords.Expand : RailWords.Collapse);
                said.Add($"View: the rail changed {shell.IsRailCollapsed != collapsed}, the item reads the other way {rail.Header == (collapsed ? RailWords.Collapse : RailWords.Expand)}");
                Choose(bar, MenuWords.View, collapsed ? RailWords.Collapse : RailWords.Expand);
                said.Add($"View again: the rail is as it was {shell.IsRailCollapsed == collapsed}, the item too {rail.Header == (collapsed ? RailWords.Expand : RailWords.Collapse)}");

                NativeMenuItem offline = Item(bar, MenuWords.File, RailWords.WorkOffline);
                Choose(bar, MenuWords.File, RailWords.WorkOffline);
                BoardWindow.WaitFor(() => shell.IsWorkingOffline && offline.IsChecked, s_limit);
                said.Add($"File > Work Offline: offline {shell.IsWorkingOffline}, the gate {OnlineAccess.IsWorkingOffline}, checked {offline.IsChecked}");
                Choose(bar, MenuWords.File, RailWords.WorkOffline);
                BoardWindow.WaitFor(() => !shell.IsWorkingOffline && !offline.IsChecked, s_limit);
                said.Add($"File > Work Offline again: offline {shell.IsWorkingOffline}, the gate {OnlineAccess.IsWorkingOffline}, checked {offline.IsChecked}");

                Choose(bar, MenuWords.File, RailWords.OnlineServices);
                BoardWindow.WaitFor(() => shell.Navigator.Current?.Page == PageKey.Settings, s_limit);
                said.Add($"File > Online Services...: {Page()}, its Online tab {shell.Navigator.Current == new PageRequest(PageKey.Settings, Section: ShellViewModel.OnlineSection)}");

                Choose(bar, MenuWords.Help, MenuWords.KeyboardShortcuts);
                said.Add($"Help > Keyboard shortcuts: open {shell.Help.IsOpen} at {shell.Help.Topic?.File}");
                Choose(bar, MenuWords.Help, MenuWords.KeyboardShortcuts);
                said.Add($"Help > Keyboard shortcuts again: open {shell.Help.IsOpen} at {shell.Help.Topic?.File}");
                Choose(bar, MenuWords.Help, ShellViewModel.HelpMenuText);
                said.Add($"Help > PaperRoute Tracker Help: open {shell.Help.IsOpen}");
                Choose(bar, MenuWords.Help, ShellViewModel.HelpMenuText);
                said.Add($"Help > PaperRoute Tracker Help again: open {shell.Help.IsOpen}");

                Choose(bar, MenuWords.Go, "Board");
                BoardWindow.WaitFor(() => shell.Navigator.Current?.Page == PageKey.Board, s_limit);
                Choose(bar, MenuWords.Help, ShellViewModel.AboutMenuText);
                BoardWindow.WaitFor(() => shell.Navigator.Current?.Page == PageKey.Settings, s_limit);
                said.Add($"Help > About PaperRoute Tracker: {Page()}, its About section {shell.Navigator.Current == new PageRequest(PageKey.Settings, Section: SettingsPageViewModel.AboutSection)}");
            }
            finally
            {
                window.Close();
            }

            return said;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "Go > Library: Library",
                "Go > Insights: Insights",
                "Go > Back: Library",
                "Go > Forward: Insights",
                "Edit > Search the board: Board, the keyboard in the search box True",
                "View: the rail changed True, the item reads the other way True",
                "View again: the rail is as it was True, the item too True",
                "File > Work Offline: offline True, the gate True, checked True",
                "File > Work Offline again: offline False, the gate False, checked False",
                "File > Online Services...: Settings, its Online tab True",
                "Help > Keyboard shortcuts: open True at keyboard.md",
                "Help > Keyboard shortcuts again: open True at keyboard.md",
                "Help > PaperRoute Tracker Help: open False",
                "Help > PaperRoute Tracker Help again: open True",
                "Help > About PaperRoute Tracker: Settings, its About section True",
            },
            steps,
            string.Join(Environment.NewLine, steps));
    }

    // File > Save is the window's save key: greyed on the Board and on a page
    // that cannot save now, plain as soon as the page can (with no other
    // change), and it saves the page once.
    [TestMethod]
    public void SaveIsGreyedUntilThePageCanSave()
    {
        using DiskLibrarySession session = OpenSession();
        var page = new SavingPage();
        (List<string> states, int saves) = Headless.Run(() =>
        {
            var said = new List<string>();
            var catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row => row.Key == PageKey.Library ? row with { Make = _ => page } : row));
            MainWindow window = ShowMac(App.CreateShell(session, catalog, KeyStyle.Mac));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                MacMenuBar bar = window.MenuBar!;
                NativeMenuItem save = Item(bar, MenuWords.File, MenuWords.Save);
                _ = OnTheCheckedRailItem(window);
                said.Add("Board: " + save.IsEnabled);
                Choose(bar, MenuWords.Go, "Library");
                BoardWindow.WaitFor(() => shell.Navigator.Current?.Page == PageKey.Library, s_limit);
                said.Add("A page that cannot save now: " + save.IsEnabled);
                page.CanSave = true;
                said.Add("It can: " + save.IsEnabled);
                Choose(bar, MenuWords.File, MenuWords.Save);
                page.CanSave = false;
                said.Add("It cannot again: " + save.IsEnabled);
                save.Command!.Execute(null);
                Dispatcher.UIThread.RunJobs();
            }
            finally
            {
                window.Close();
            }

            return (said, page.Saves);
        });

        CollectionAssert.AreEqual(
            new[] { "Board: False", "A page that cannot save now: False", "It can: True", "It cannot again: False" },
            states,
            string.Join(Environment.NewLine, states));
        Assert.AreEqual(1, saves, "Save saved the page more or less than once, or while it could not.");
    }

    // While a card's menu is open the window's keys do nothing, and so the
    // bar's items for the window's commands are greyed; they are plain again
    // once the menu has closed. Close Window and the Window menu stay, as the
    // title bar's buttons do.
    [TestMethod]
    public void TheItemsAreGreyedWhileACardsMenuIsOpen()
    {
        using DiskLibrarySession session = OpenSession();
        (string open, string closed) = Headless.Run(() =>
        {
            MainWindow window = ShowMac(App.CreateShell(session, PageCatalog.Standard, KeyStyle.Mac));
            try
            {
                MacMenuBar bar = window.MenuBar!;
                _ = OnTheCheckedRailItem(window);
                CardView card = window.GetVisualDescendants().OfType<CardView>().FirstOrDefault()
                    ?? throw new AssertFailedException("The Board shows no card.");
                Button more = card.FindControl<Button>("More") ?? throw new AssertFailedException("The card has no More button.");
                card.MoreMenu.ShowAt(more);
                Dispatcher.UIThread.RunJobs();
                Assert.IsTrue(card.MoreMenu.IsOpen, "The card's menu did not open.");
                string under = Plain(bar);
                card.MoreMenu.Hide();
                Dispatcher.UIThread.RunJobs();
                _ = OnTheCheckedRailItem(window);
                return (under, Plain(bar));
            }
            finally
            {
                window.Close();
            }
        });

        Assert.AreEqual("Close Window, Minimize, Zoom, " + WindowItem, open, "The items that can be chosen under a card's menu.");
        Assert.AreEqual(
            "Work Offline, Online Services..., Close Window, Search the board, Collapse navigation, Back, Forward, Board, Library, Journals, Deadlines, Insights, Import & Export, "
            + "Minimize, Zoom, " + WindowItem + ", PaperRoute Tracker Help, Keyboard shortcuts, About PaperRoute Tracker",
            closed,
            "The items that can be chosen once the menu has closed.");
    }

    // While library work holds the window its keys and clicks are dropped:
    // the bar's items for the window's commands are greyed, and so are the
    // Edit items, with the keyboard in a box that has text. All are back when
    // the work ends.
    [TestMethod]
    public void TheItemsAreGreyedWhileTheLibraryIsBusy()
    {
        var session = new MemorySession([Papers.Paper("Only paper")], Papers.Today);
        (string before, string busy, string after) = Headless.Run(() =>
        {
            MainWindow window = ShowMac(App.CreateShell(session, PageCatalog.Standard, KeyStyle.Mac));
            try
            {
                MacMenuBar bar = window.MenuBar!;
                TextBox search = SearchBox(window);
                search.Focus(NavigationMethod.Pointer);
                Dispatcher.UIThread.RunJobs();
                Keyboard.Type(window, "paper");
                search.SelectAll();
                Dispatcher.UIThread.RunJobs();
                string free = Plain(bar);
                session.SetWorking(true);
                Dispatcher.UIThread.RunJobs();
                string held = Plain(bar);
                session.SetWorking(false);
                Dispatcher.UIThread.RunJobs();
                return (free, held, Plain(bar));
            }
            finally
            {
                window.Close();
            }
        });

        Assert.Contains("Cut, Copy, Paste, Select All, Search the board", before, "The Edit items with text selected in the search box.");
        Assert.AreEqual("Close Window, Minimize, Zoom, " + WindowItem, busy, "The items that can be chosen while the library is busy.");
        Assert.AreEqual(before, after, "The items once the work ended.");
    }

    // While the recovery panel covers the window (#421) its keys do nothing:
    // the bar's items for the window's commands are greyed, and so are About
    // and Settings... of the application menu, which would change the page
    // behind the panel. The panel's own explanation can still be selected.
    // When the panel goes, every item is as it was, with nothing else done.
    [TestMethod]
    public void TheItemsAreGreyedWhileTheRecoveryPanelShows()
    {
        var session = new MemorySession([Papers.Paper("Only paper")], Papers.Today);
        (string[] before, string[] under, string[] after, bool stayed) = Headless.Run(() =>
        {
            MainWindow window = ShowMac(App.CreateShell(session, PageCatalog.Standard, KeyStyle.Mac));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                MacMenuBar bar = window.MenuBar!;
                NativeMenu application = AppMenu.For(onMac: true, () => AppMenu.ShellOf(window))!;
                string[] State()
                {
                    RaiseNeedsUpdate(application);
                    return [Plain(bar), string.Join(", ", application.Items.OfType<NativeMenuItem>().Where(item => item.Command is not null && item.IsEnabled).Select(item => item.Header))];
                }

                _ = OnTheCheckedRailItem(window);
                string[] free = State();
                shell.ShowFailure(Startup.MidSession.RecoveryPanelHarness.UnreadLibrary(), endsTheWindow: false);
                Dispatcher.UIThread.RunJobs();
                Assert.IsNotNull(window.RecoveryPanel, "The recovery panel does not show.");
                string[] covered = State();
                foreach (NativeMenuItem item in application.Items.OfType<NativeMenuItem>())
                {
                    item.Command?.Execute(null);
                }

                Dispatcher.UIThread.RunJobs();
                bool onTheBoard = shell.Navigator.Current?.Page == PageKey.Board;
                Task<bool> closing = shell.CloseRecoveryPanelAsync();
                Dispatcher.UIThread.RunJobs();
                Assert.IsTrue(closing.IsCompletedSuccessfully && window.RecoveryPanel is null, "The recovery panel did not go.");
                return (free, covered, State(), onTheBoard);
            }
            finally
            {
                window.Close();
            }
        });

        CollectionAssert.AreEqual(
            new[] { "Close Window, Select All, Minimize, Zoom, " + WindowItem, string.Empty },
            under,
            "The items that can be chosen under the panel: " + string.Join(" / ", under));
        Assert.IsTrue(stayed, "About or Settings... changed the page behind the panel.");
        Assert.AreEqual(ShellViewModel.AboutMenuText + ", " + ShellViewModel.SettingsMenuText, before[1], "The application menu before the panel.");
        Assert.Contains("Search the board, Collapse navigation, Back, Forward, Board", before[0], "The bar before the panel.");
        CollectionAssert.AreEqual(before, after, "The items once the panel had gone: " + string.Join(" / ", after));
    }

    // A page's own key comes before the window's, in the menu as on the
    // keyboard: with the keyboard in Help, Edit's search item (Command-F)
    // goes to Help's own search box and the page stays; from the rail it goes
    // to the Board's.
    [TestMethod]
    public void APagesOwnKeyComesBeforeTheWindows()
    {
        using DiskLibrarySession session = OpenSession();
        List<string> steps = Headless.Run(() =>
        {
            var said = new List<string>();
            MainWindow window = ShowMac(App.CreateShell(session, PageCatalog.Standard, KeyStyle.Mac));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                MacMenuBar bar = window.MenuBar!;
                _ = OnTheCheckedRailItem(window);
                Choose(bar, MenuWords.Go, "Library");
                BoardWindow.WaitFor(() => shell.Navigator.Current?.Page == PageKey.Library, s_limit);
                shell.Help.Open(HelpPlaces.Keyboard);
                Dispatcher.UIThread.RunJobs();
                HelpPanelView help = window.HelpView ?? throw new AssertFailedException("Help did not open.");
                Button close = help.FindControl<Button>("HelpClose") ?? throw new AssertFailedException("Help has no Close button.");
                TextBox find = help.FindControl<TextBox>("HelpFindBox") ?? throw new AssertFailedException("Help has no search box.");
                close.Focus(NavigationMethod.Tab);
                Dispatcher.UIThread.RunJobs();
                Assert.AreSame(close, Focused(window), "Help's Close button did not take the keyboard.");

                Choose(bar, MenuWords.Edit, MenuWords.Search);
                said.Add($"From Help: {shell.Navigator.Current?.Page.Name}, the keyboard in Help's search box {ReferenceEquals(Focused(window), find)}");

                _ = OnTheCheckedRailItem(window);
                Choose(bar, MenuWords.Edit, MenuWords.Search);
                BoardWindow.WaitFor(() => ReferenceEquals(Focused(window), SearchBox(window)), s_limit);
                said.Add($"From the rail: {shell.Navigator.Current?.Page.Name}, the keyboard in the Board's search box {ReferenceEquals(Focused(window), SearchBox(window))}");
            }
            finally
            {
                window.Close();
            }

            return said;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "From Help: Library, the keyboard in Help's search box True",
                "From the rail: Board, the keyboard in the Board's search box True",
            },
            steps,
            string.Join(Environment.NewLine, steps));
    }

    // One press of a Mac key acts once in a window that has the bar. The bar
    // adds no key binding and handles no key itself (macOS gives a key to
    // the menu or to the window, never to both), so the window's own binding
    // is all that answers here: one page forward, one back, Help opened and
    // not closed again, one save.
    [TestMethod]
    public void AMacKeyActsOnceInAWindowWithTheBar()
    {
        using DiskLibrarySession session = OpenSession();
        var page = new SavingPage { CanSave = true };
        (List<string> steps, int saves) = Headless.Run(() =>
        {
            var said = new List<string>();
            var catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row => row.Key == PageKey.Library ? row with { Make = _ => page } : row));
            MainWindow window = ShowMac(App.CreateShell(session, catalog, KeyStyle.Mac));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                Assert.IsNotNull(window.MenuBar);
                string History() => $"{shell.Navigator.Current?.Page.Name}, {shell.Navigator.BackHistory.Count} back, {shell.Navigator.ForwardHistory.Count} forward";
                said.Add($"The window's bindings are the key map's: {window.KeyBindings.Count == ShellKeys.BindingsFor(shell).Count}");

                _ = OnTheCheckedRailItem(window);
                Keyboard.Press(window, Key.D2, RawInputModifiers.Meta);
                BoardWindow.WaitFor(() => shell.Navigator.Current?.Page == PageKey.Library, s_limit);
                said.Add("Command-2: " + History());
                Keyboard.Press(window, Key.S, RawInputModifiers.Meta);
                Keyboard.Press(window, Key.D5, RawInputModifiers.Meta);
                BoardWindow.WaitFor(() => shell.Navigator.Current?.Page == PageKey.Insights, s_limit);
                said.Add("Command-5: " + History());
                PressBracket(window, Key.OemOpenBrackets, PhysicalKey.BracketLeft);
                BoardWindow.WaitFor(() => shell.Navigator.Current?.Page == PageKey.Library, s_limit);
                said.Add("Command-[: " + History());
                PressBracket(window, Key.OemCloseBrackets, PhysicalKey.BracketRight);
                BoardWindow.WaitFor(() => shell.Navigator.Current?.Page == PageKey.Insights, s_limit);
                said.Add("Command-]: " + History());
                Keyboard.Press(window, Key.OemQuestion, RawInputModifiers.Meta | RawInputModifiers.Shift);
                said.Add($"Shift-Command-?: Help open {shell.Help.IsOpen}");
                Keyboard.Press(window, Key.OemQuestion, RawInputModifiers.Meta | RawInputModifiers.Shift);
                said.Add($"Shift-Command-? again: Help open {shell.Help.IsOpen}");
            }
            finally
            {
                window.Close();
            }

            return (said, page.Saves);
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "The window's bindings are the key map's: True",
                "Command-2: Library, 1 back, 0 forward",
                "Command-5: Insights, 2 back, 0 forward",
                "Command-[: Library, 1 back, 1 forward",
                "Command-]: Insights, 2 back, 0 forward",
                "Shift-Command-?: Help open True",
                "Shift-Command-? again: Help open False",
            },
            steps,
            string.Join(Environment.NewLine, steps));
        Assert.AreEqual(1, saves, "Command-S saved the page more or less than once.");
    }

    // File > Close Window is the title bar's close button: the window's own
    // close step runs, once, and the window closes. The Window menu is the
    // title bar's other buttons and the window itself.
    [TestMethod]
    public void CloseWindowAndTheWindowMenuAreTheTitleBarsButtons()
    {
        using DiskLibrarySession session = OpenSession();
        List<string> steps = Headless.Run(() =>
        {
            var said = new List<string>();
            MainWindow window = ShowMac(App.CreateShell(session, PageCatalog.Standard, KeyStyle.Mac));
            try
            {
                MacMenuBar bar = window.MenuBar!;
                NativeMenuItem minimize = Item(bar, MenuWords.Window, MenuWords.Minimize);
                NativeMenuItem zoom = Item(bar, MenuWords.Window, MenuWords.Zoom);
                NativeMenuItem open = bar.Entries.Last(entry => entry.Menu == MenuWords.Window).Item;
                said.Add($"The window's item reads its title: {open.Header == window.Title}");

                Choose(bar, MenuWords.Window, MenuWords.Zoom);
                said.Add($"Zoom: {window.WindowState}");
                Choose(bar, MenuWords.Window, MenuWords.Zoom);
                said.Add($"Zoom again: {window.WindowState}");
                Choose(bar, MenuWords.Window, MenuWords.Minimize);
                said.Add($"Minimize: {window.WindowState}, Minimize plain {minimize.IsEnabled}, Zoom plain {zoom.IsEnabled}");
                Assert.IsTrue(open.IsEnabled, "The window's own item is greyed.");
                open.Command!.Execute(null);
                Dispatcher.UIThread.RunJobs();
                said.Add($"The window's item: {window.WindowState}, Minimize plain {minimize.IsEnabled}, Zoom plain {zoom.IsEnabled}");

                window.CanResize = false;
                said.Add($"A window that cannot be resized: Zoom plain {zoom.IsEnabled}");
                window.CanResize = true;
                window.CanMinimize = false;
                said.Add($"A window that cannot be minimized: Minimize plain {minimize.IsEnabled}, Zoom plain {zoom.IsEnabled}");
                window.CanMinimize = true;

                int asked = 0;
                window.Closing += (_, _) => asked++;
                Choose(bar, MenuWords.File, MenuWords.CloseWindow);
                BoardWindow.WaitFor(() => !window.IsVisible, s_limit);
                said.Add($"Close Window: the close step ran {asked} time, the window is shown {window.IsVisible}, the bar's items left {bar.Entries.Count}");
            }
            finally
            {
                window.Close();
            }

            return said;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "The window's item reads its title: True",
                "Zoom: Maximized",
                "Zoom again: Normal",
                "Minimize: Minimized, Minimize plain False, Zoom plain False",
                "The window's item: Normal, Minimize plain True, Zoom plain True",
                "A window that cannot be resized: Zoom plain False",
                "A window that cannot be minimized: Minimize plain False, Zoom plain True",
                "Close Window: the close step ran 1 time, the window is shown False, the bar's items left 0",
            },
            steps,
            string.Join(Environment.NewLine, steps));
    }

    // macOS asks a menu before it shows it and before it matches a key
    // against it (NativeMenu.NeedsUpdate, raised by Avalonia.Native): every
    // item of the window's bar and of the application's menu then asks its
    // command again, so nothing is greyed or plain by an old answer.
    [TestMethod]
    public void TheItemsAskAgainWhenMacOsAsksTheMenu()
    {
        using DiskLibrarySession session = OpenSession();
        (int bar, int application) = Headless.Run(() =>
        {
            MainWindow window = ShowMac(App.CreateShell(session, PageCatalog.Standard, KeyStyle.Mac));
            try
            {
                int asked = 0;
                foreach (MacMenuEntry entry in window.MenuBar!.Entries)
                {
                    entry.Item.Command!.CanExecuteChanged += (_, _) => asked++;
                }

                RaiseNeedsUpdate(window.MenuBar.MenuNamed(MenuWords.Go));
                int forTheBar = asked / window.MenuBar.Entries.Count;

                NativeMenu menu = AppMenu.For(onMac: true, () => AppMenu.ShellOf(window))!;
                int again = 0;
                foreach (NativeMenuItem item in menu.Items.OfType<NativeMenuItem>().Where(item => item.Command is not null))
                {
                    item.Command!.CanExecuteChanged += (_, _) => again++;
                }

                RaiseNeedsUpdate(menu);
                return (forTheBar, again);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.AreEqual(1, bar, "Each item of the bar asked its command again that many times.");
        Assert.AreEqual(2, application, "About and Settings of the application menu asked again that many times in all.");
    }

    // The windows are followed for one application's menu at a time: a menu
    // given later takes over, and nothing asks or keeps the one before. The
    // tests make an application each, so on a Mac all of them stayed in
    // memory until the run was stopped.
    [TestMethod]
    public void AMenuGivenLaterTakesOverFromTheOneBefore()
    {
        (int before, int after, int later) = Headless.Run(() =>
        {
            int first = 0;
            int second = 0;
            AppMenu.Give(Application.Current!, onMac: true, () =>
            {
                first++;
                return null;
            });
            OpenAndCloseAWindow();
            int asked = first;
            AppMenu.Give(Application.Current!, onMac: true, () =>
            {
                second++;
                return null;
            });
            OpenAndCloseAWindow();
            return (asked, first - asked, second);
        });

        Assert.IsGreaterThan(0, before, "The menu did not follow the windows.");
        Assert.AreEqual(0, after, "The menu given first is still asked after another took over.");
        Assert.IsGreaterThan(0, later, "The menu given later does not follow the windows.");

        static void OpenAndCloseAWindow()
        {
            var window = new Window { Width = 200, Height = 100 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // The application menu's About and Settings... act on the main window's
    // shell. They are greyed with no main window, while library work holds
    // it, and while a window it owns (a question, Delete) is open over it;
    // plain again afterwards, with nothing else done.
    [TestMethod]
    public void TheApplicationMenuIsGreyedWhileTheWindowCannotTakeACommand()
    {
        var session = new MemorySession([Papers.Paper("Only paper")], Papers.Today);
        List<string> steps = Headless.Run(() =>
        {
            var said = new List<string>();
            MainWindow? main = null;
            NativeMenu menu = AppMenu.For(onMac: true, () => AppMenu.ShellOf(main))!;
            using IDisposable follow = AppMenu.FollowWindows(menu);
            string State() => string.Join(", ", menu.Items.OfType<NativeMenuItem>().Where(item => item.Command is not null).Select(item => $"{item.Header} {(item.IsEnabled ? "plain" : "greyed")}"));
            said.Add("No window: " + State());
            // The window is the main window before it opens, as in the app.
            ShellViewModel shell = App.CreateShell(session, PageCatalog.Standard, KeyStyle.Mac);
            shell.Board.Render();
            main = new MainWindow { DataContext = shell, MinWidth = 0, MinHeight = 0, Width = 1280, Height = 800 };
            try
            {
                main.Show();
                Dispatcher.UIThread.RunJobs();
                said.Add("The main window: " + State());

                var owned = new Window { Width = 200, Height = 100 };
                owned.Show(main);
                Dispatcher.UIThread.RunJobs();
                said.Add("A window over it: " + State());
                owned.Close();
                Dispatcher.UIThread.RunJobs();
                said.Add("That window closed: " + State());

                session.SetWorking(true);
                AppMenu.Refresh(menu);
                said.Add("Library work: " + State());
                session.SetWorking(false);
                AppMenu.Refresh(menu);
                said.Add("The work ended: " + State());
            }
            finally
            {
                main.Close();
            }

            Dispatcher.UIThread.RunJobs();
            return said;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "No window: About PaperRoute Tracker greyed, Settings... greyed",
                "The main window: About PaperRoute Tracker plain, Settings... plain",
                "A window over it: About PaperRoute Tracker greyed, Settings... greyed",
                "That window closed: About PaperRoute Tracker plain, Settings... plain",
                "Library work: About PaperRoute Tracker greyed, Settings... greyed",
                "The work ended: About PaperRoute Tracker plain, Settings... plain",
            },
            steps,
            string.Join(Environment.NewLine, steps));
    }

    // Windows and Linux: no bar is made, the window holds no menu, and its
    // key bindings are the key map's in the PC style, as before the bar. On
    // a Mac the window has the bar from the start. The bar is one object for
    // the window's life (Avalonia cannot take another for a shown window):
    // its six menus stay and only their items change with the shell.
    [TestMethod]
    public void WindowsAndLinuxGetNoBarAndTheMacsBarStaysOneObject()
    {
        using DiskLibrarySession session = OpenSession();
        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, null, 1280, 840);
            bool mac = OperatingSystem.IsMacOS();
            if (MacMenuBar.For(onMac: false, board.Window) is not null)
            {
                found.Add("A bar was made off a Mac");
            }

            if ((board.Window.MenuBar is not null) != mac || (NativeMenu.GetMenu(board.Window) is not null) != mac)
            {
                found.Add($"On this system (a Mac: {mac}) the window has a bar {board.Window.MenuBar is not null} and a menu {NativeMenu.GetMenu(board.Window) is not null}");
            }

            string[] bound = [.. board.Window.KeyBindings.Select(binding => Describe(binding.Gesture!))];
            string[] map = [.. ShellKeys.Table.SelectMany(row => row.Gestures).Select(Describe)];
            if (!bound.SequenceEqual(map))
            {
                found.Add("The PC window's keys: " + string.Join(", ", bound));
            }

            board.Window.GiveMenuBar(onMac: false);
            if ((board.Window.MenuBar is not null) != mac)
            {
                found.Add("Asking for no bar changed the window's bar");
            }

            board.Window.GiveMenuBar(onMac: true);
            MacMenuBar bar = board.Window.MenuBar ?? throw new AssertFailedException("The window has no bar when asked for the Mac's.");
            board.Window.GiveMenuBar(onMac: true);
            NativeMenu[] menus = [.. bar.Menu.Items.OfType<NativeMenuItem>().Select(top => top.Menu!)];
            int items = bar.Entries.Count;
            if (!ReferenceEquals(board.Window.MenuBar, bar) || !ReferenceEquals(NativeMenu.GetMenu(board.Window), bar.Menu) || menus.Length != 6 || items == 0)
            {
                found.Add($"The bar asked for twice: the same {ReferenceEquals(board.Window.MenuBar, bar)}, {menus.Length} menus, {items} items");
            }

            if (board.Window.KeyBindings.Count != bound.Length)
            {
                found.Add("The bar changed the window's key bindings");
            }

            bar.Fill(null);
            if (bar.Entries.Count != 0 || menus.Any(menu => menu.Items.Count != 0))
            {
                found.Add("With no shell the menus still have items");
            }

            bar.Fill(board.Shell);
            NativeMenu[] after = [.. bar.Menu.Items.OfType<NativeMenuItem>().Select(top => top.Menu!)];
            if (bar.Entries.Count != items || after.Length != 6 || !after.Zip(menus).All(pair => ReferenceEquals(pair.First, pair.Second)))
            {
                found.Add($"Filled again: {bar.Entries.Count} items, the same six menus {after.Zip(menus).All(pair => ReferenceEquals(pair.First, pair.Second))}");
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // The words a Mac's guide page of shortcuts says about the menu bar are
    // the bar's: each menu's line names every item of that menu, in bold, and
    // every key the bar shows, by the key's Mac name.
    [TestMethod]
    public void TheGuidesMacSectionNamesEveryItemAndKey()
    {
        using DiskLibrarySession session = OpenSession();
        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            MainWindow window = ShowMac(App.CreateShell(session, PageCatalog.Standard, KeyStyle.Mac));
            try
            {
                MacMenuBar bar = window.MenuBar!;
                GuideTopic topic = Guide.Shipped.Topic(HelpPlaces.Keyboard.File) ?? throw new AssertFailedException("The guide has no page of shortcuts.");
                Assert.AreEqual(MenuWords.KeyboardShortcuts, topic.Title, "Help's item and the guide's page have different words.");
                string[][] lines = [.. topic.Blocks.OfType<GuideList>().SelectMany(list => list.Items)
                    .Select(item => item.Text.Spans.Where(span => span.IsBold).Select(span => span.Text).ToArray())];
                foreach (IGrouping<string, MacMenuEntry> menu in bar.Entries.GroupBy(entry => entry.Menu))
                {
                    string[]? line = lines.FirstOrDefault(bold => bold.Length > 0 && bold[0] == menu.Key);
                    if (line is null)
                    {
                        found.Add($"No line of the guide starts with **{menu.Key}**");
                        continue;
                    }

                    foreach (MacMenuEntry entry in menu)
                    {
                        string header = entry.Item.Header ?? string.Empty;
                        // The window's own item, and the six pages, which the page's
                        // table lists with their keys.
                        bool isPage = entry.Row is { } row && char.IsDigit(row.MacName[^1]);
                        if ((menu.Key == MenuWords.Window && header == window.Title) || isPage)
                        {
                            continue;
                        }

                        if (!line.Contains(header))
                        {
                            found.Add($"{menu.Key}: the guide does not name **{header}**");
                        }

                        if (entry.Item.Gesture is { } gesture && !line.Contains(MacName(gesture)))
                        {
                            found.Add($"{menu.Key} > {header}: the guide does not name **{MacName(gesture)}**");
                        }
                    }
                }

                string[]? application = lines.FirstOrDefault(bold => bold.Length > 0 && bold[0] == "PaperRoute Tracker");
                if (application is null || !application.Contains(ShellViewModel.AboutMenuText) || !application.Contains(ShellViewModel.SettingsMenuText) || !application.Contains(MacName(AppMenu.SettingsGesture)))
                {
                    found.Add("The guide's line for the application menu does not name About, Settings... and its key");
                }
            }
            finally
            {
                window.Close();
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // The window's own item of the Window menu, whatever its title is now.
    private const string WindowItem = "the window";

    // The items that can be chosen now, by header, in the bar's order; Edit's
    // six among them only while they can.
    private static string Plain(MacMenuBar bar)
    {
        MacMenuEntry open = bar.Entries.Last(entry => entry.Menu == MenuWords.Window);
        return string.Join(", ", bar.Entries.Where(entry => entry.Item.IsEnabled).Select(entry => ReferenceEquals(entry, open) ? WindowItem : entry.Item.Header));
    }

    private static NativeMenuItem Item(MacMenuBar bar, string menu, string header) =>
        bar.Entries.Single(entry => entry.Menu == menu && entry.Item.Header == header).Item;

    // An item chosen as macOS chooses it: it must be plain, and its command
    // runs.
    private static void Choose(MacMenuBar bar, string menu, string header)
    {
        NativeMenuItem item = Item(bar, menu, header);
        Assert.IsTrue(item.IsEnabled && item.Command is not null && item.Command.CanExecute(null), $"{menu} > {header} cannot be chosen.");
        item.Command.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    private static string Line(NativeMenu menu) => string.Join(" | ", menu.Items.Select(item => item switch
    {
        NativeMenuItemSeparator => "-",
        NativeMenuItem entry => entry.Header
            + (entry.Gesture is { } gesture ? " [" + Describe(gesture) + "]" : string.Empty)
            + (entry.ToggleType == MenuItemToggleType.CheckBox ? (entry.IsChecked ? " (checked)" : " (unchecked)") : string.Empty)
            + (entry.IsEnabled ? string.Empty : " (off)"),
        _ => "?",
    }));

    // A key as its modifiers and its key; the keys with two names in
    // Avalonia's list by their sign.
    private static string Describe(KeyGesture gesture) =>
        (gesture.KeyModifiers == KeyModifiers.None ? string.Empty : gesture.KeyModifiers + "+") + KeySign(gesture.Key);

    private static string KeySign(Key key) =>
        key == Key.OemOpenBrackets ? "["
        : key == Key.OemCloseBrackets ? "]"
        : key == Key.OemQuestion ? "?"
        : key == Key.OemComma ? ","
        : key.ToString();

    // A key of the bar by its Mac name, as the guide writes one.
    private static string MacName(KeyGesture gesture) =>
        (gesture.KeyModifiers.HasFlag(KeyModifiers.Shift) ? "Shift-" : string.Empty)
        + "Command-"
        + (gesture.Key == Key.OemComma ? "Comma" : gesture.Key is >= Key.D0 and <= Key.D9 ? ((int)(gesture.Key - Key.D0)).ToString(System.Globalization.CultureInfo.InvariantCulture) : KeySign(gesture.Key));

    // Avalonia.Native tells a menu that macOS is about to use it through
    // this interface of the menu; no public member raises it.
    private static void RaiseNeedsUpdate(NativeMenu menu)
    {
        Type bridge = typeof(NativeMenu).GetInterfaces().Single(type => type.Name == "INativeMenuExporterEventsImplBridge");
        MethodInfo raise = bridge.GetMethod("RaiseNeedsUpdate") ?? throw new AssertFailedException("Avalonia's menu has no RaiseNeedsUpdate.");
        raise.Invoke(menu, null);
        Dispatcher.UIThread.RunJobs();
    }

    // The Mac's bracket keys, which the shared helper has no physical key for.
    private static void PressBracket(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.Meta, physical, null);
        window.KeyRelease(key, RawInputModifiers.Meta, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    // The Mac-style window over a shell whose library is loaded already,
    // with the Mac's bar, whatever system the test runs on.
    private static MainWindow ShowMac(ShellViewModel shell)
    {
        shell.Board.Render();
        var window = new MainWindow { DataContext = shell, MinWidth = 0, MinHeight = 0, Width = 1280, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.GiveMenuBar(onMac: true);
        Assert.IsNotNull(window.MenuBar, "The window has no bar.");
        return window;
    }

    private static TextBox SearchBox(Window window) =>
        window.FindControl<BoardView>("BoardView")?.FindControl<TextBox>("SearchBox") ?? throw new AssertFailedException("The window has no Board search box.");

    // The keyboard on the rail item of the page shown, or on the Board's
    // while none is checked.
    private static Control OnTheCheckedRailItem(Window window)
    {
        List<RadioButton> pages = (window.FindControl<ItemsControl>("RailPages") ?? throw new AssertFailedException("The window has no rail pages."))
            .GetVisualDescendants().OfType<RadioButton>().ToList();
        RadioButton item = pages.FirstOrDefault(radio => radio.IsChecked == true) ?? pages[0];
        item.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        Assert.AreSame(item, Focused(window), $"The rail item {AutomationProperties.GetName(item)} did not take the keyboard.");
        return item;
    }

    private static object? Focused(Window window) => window.FocusManager?.GetFocusedElement();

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

    // A page that saves, standing for the manuscript page. It has no view,
    // so the host shows nothing for it.
    private sealed class SavingPage : IPage, ISavingPage
    {
        private bool _canSave;

        public event EventHandler? CanSaveChanged;

        public string Title => PageKey.Library.Name;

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

        public int Saves { get; private set; }

        public Task SaveAsync()
        {
            Saves++;
            return Task.CompletedTask;
        }
    }
}
