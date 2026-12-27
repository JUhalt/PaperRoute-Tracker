using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Settings;
using PaperRoute.Desktop.Styles;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Settings.About;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Updates;

namespace PaperRoute.Desktop.Tests.Settings;

// The Settings page in the real window (#375, #435; survey of December 9,
// SE3): the rail opens it, its four tabs with their access keys, Ctrl+Tab
// and Ctrl+Shift+Tab, places for a screen reader, each tab fitting the
// default window, a save read back from disk, a refused value on its tab,
// Cancel, and a saved appearance repainting the window at once. Each test
// builds the example in a temporary folder of its own, under the assembly's
// storage guard.
[TestClass]
public sealed class SettingsPageViewTests : StorageCheckedTests
{
    // The main window's own size (MainWindow.axaml).
    private const double DefaultWidth = 1280;
    private const double DefaultHeight = 840;

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialSettings-" + Guid.NewGuid().ToString("N"));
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

    // The page from the rail's Settings item: its title, its four tabs in
    // order with their access keys and places, General selected with today's
    // three cards, and Save and Cancel; then Attention & reminders.
    [TestMethod]
    public void TheSettingsPageShowsItsTabsAndParts()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
            board.Shell.RailCommands[1].Command.Execute(null);
            Dispatcher.UIThread.RunJobs();
            SettingsPageView view = PageView(board);

            TextBlock title = Named<TextBlock>(view, "SettingsTitle");
            if (title.Text != "Settings" || AutomationProperties.GetHeadingLevel(title) != 1 || !title.Classes.Contains("page-title"))
            {
                found.Add($"The title is \"{title.Text}\", heading {AutomationProperties.GetHeadingLevel(title)}");
            }

            IReadOnlyList<TabItem> tabs = Tabs(view);
            string names = string.Join(" | ", tabs.Select(tab => AutomationProperties.GetName(tab)));
            if (names != "General | Attention & reminders | Online services | AI assistant")
            {
                found.Add("The tabs are " + names);
            }

            string keys = string.Join(" ", tabs.Select(tab => tab.GetVisualDescendants().OfType<AccessText>().Single().AccessKey));
            if (keys != "G A O I")
            {
                found.Add("The tabs' access keys are " + keys);
            }

            string places = string.Join(" ", tabs.Select(tab => $"{AutomationProperties.GetPositionInSet(tab)}/{AutomationProperties.GetSizeOfSet(tab)}"));
            if (places != "1/4 2/4 3/4 4/4")
            {
                found.Add("The tabs' places are " + places);
            }

            string ids = string.Join(" ", tabs.Select(AutomationProperties.GetAutomationId));
            if (ids != "SettingsTab.General SettingsTab.AttentionReminders SettingsTab.OnlineServices SettingsTab.AiAssistant")
            {
                found.Add("The tabs' AutomationIds are " + ids);
            }

            if (Named<TabControl>(view, "SettingsTabs").SelectedIndex != 0)
            {
                found.Add("General is not selected at first");
            }

            found.AddRange(Shows(view, "General", "Appearance", "File Drawer", "Updates", SettingsPageViewModel.FollowSystemText, "Light", "Dark",
                "Suggest the File Drawer after", "rejections", "Update channel", "Automatic checks", "Check for updates when PaperRoute starts"));
            found.AddRange(HasIds(view, "General", "Settings.Appearance.System", "Settings.Appearance.Light", "Settings.Appearance.Dark",
                "Settings.FileDrawerThreshold", "Settings.UpdateChannel", "Settings.CheckForUpdatesAutomatically", "Settings.Save", "Settings.Cancel"));
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "settings-general-light", TestContext);

            board.Press(Key.A, RawInputModifiers.Alt);
            found.AddRange(Shows(view, "Attention & reminders", "Needs Attention", "Flag a long review after", "Warn about revision deadlines", "days early",
                "Treat a rejection as recent for", SettingsPageViewModel.RemindersTitle, SettingsPageViewModel.RemindersShowAtStart,
                "Include upcoming reminders", "days ahead", SettingsPageViewModel.RemindersHelp));
            found.AddRange(HasIds(view, "Attention & reminders", "Settings.LongReviewDays", "Settings.RevisionWarningDays", "Settings.RecentRejectionDays",
                "Settings.ReminderNotifications", "Settings.ReminderDaysAhead"));
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "settings-attention-light", TestContext);
            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // The tab shown says that it is selected to every screen reader. macOS
    // reads that from a value, which it is given only for a toggle: VoiceOver
    // said "General, radio button" alone (heard on 2026-12-26). Windows and
    // Linux keep Avalonia's selection item. A press chooses a tab on both.
    [TestMethod]
    public void EachTabSaysWhetherItIsSelected()
    {
        using DiskLibrarySession session = OpenSession();

        (string real, string mac, string pressed) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
            board.Shell.RailCommands[1].Command.Execute(null);
            Dispatcher.UIThread.RunJobs();
            SettingsPageView view = PageView(board);
            IReadOnlyList<TabItem> tabs = Tabs(view);
            string shown = string.Join(", ", tabs.Select(tab => SelectedAs(ControlAutomationPeer.CreatePeerForElement(tab))));

            // The kind made for macOS, on any system.
            ShelfTabAutomationPeer[] peers = [.. tabs.Select(tab => new ShelfTabAutomationPeer(tab, selectedAsValue: true))];
            string onMac = string.Join(", ", peers.Select(SelectedAs));
            peers[1].GetProvider<IToggleProvider>()!.Toggle();
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(tabs.All(tab => tab is PageTab), "A tab of Settings is Avalonia's own, which tells macOS nothing of its selection.");
            return (shown, onMac, $"{Named<TabControl>(view, "SettingsTabs").SelectedIndex}: " + string.Join(", ", peers.Select(SelectedAs)));
        });

        const string OnMac = "TabItem value On, TabItem value Off, TabItem value Off, TabItem value Off";
        Assert.AreEqual(MacScreenReader.Applies ? OnMac : "TabItem selected True, TabItem selected False, TabItem selected False, TabItem selected False", real);
        Assert.AreEqual(OnMac, mac);
        Assert.AreEqual("1: TabItem value Off, TabItem value On, TabItem value Off, TabItem value Off", pressed);
    }

    private static string SelectedAs(AutomationPeer peer) =>
        $"{peer.GetAutomationControlType()} "
        + (peer.GetProvider<IToggleProvider>() is { } toggle ? $"value {toggle.ToggleState}" : $"selected {peer.GetProvider<ISelectionItemProvider>()?.IsSelected}");

    // The rail's Online button opens Settings on its Online services tab,
    // where Work offline is the first choice.
    [TestMethod]
    public void TheOnlineRailItemOpensOnlineServices()
    {
        using DiskLibrarySession session = OpenSession();

        (int selected, string shown, string current) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
            board.Shell.RailCommands[0].Command.Execute(null);
            Dispatcher.UIThread.RunJobs();
            SettingsPageView view = PageView(board);
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "settings-online-light", TestContext);
            return (Named<TabControl>(view, "SettingsTabs").SelectedIndex, view.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault(box => box.IsEffectivelyVisible)?.Content as string ?? string.Empty, board.Shell.Navigator.Current?.ToString() ?? string.Empty);
        });

        Assert.AreEqual(2, selected, current);
        Assert.AreEqual("Work offline", shown);
    }

    // Ctrl+Tab and Ctrl+Shift+Tab walk the strip round, from a box on the
    // page as from the strip, and the tab selected takes the keyboard; Alt
    // with a tab's letter selects that tab.
    [TestMethod]
    public void CtrlTabWalksTheFourTabsAndEachTabHasAnAccessKey()
    {
        using DiskLibrarySession session = OpenSession();

        (List<int> walked, List<string> focused, List<int> lettered) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            SettingsPageView view = PageView(board);
            TabControl strip = Named<TabControl>(view, "SettingsTabs");
            TextBox box = Box(view, "Settings.FileDrawerThreshold").GetVisualDescendants().OfType<TextBox>().First();
            box.Focus();
            Dispatcher.UIThread.RunJobs();

            var steps = new List<int>();
            var focus = new List<string>();
            foreach (RawInputModifiers modifiers in new[]
                     {
                         RawInputModifiers.Control, RawInputModifiers.Control, RawInputModifiers.Control, RawInputModifiers.Control,
                         RawInputModifiers.Control | RawInputModifiers.Shift, RawInputModifiers.Control | RawInputModifiers.Shift,
                     })
            {
                board.Press(Key.Tab, modifiers);
                steps.Add(strip.SelectedIndex);
                focus.Add(board.Window.FocusManager?.GetFocusedElement() is TabItem tab ? AutomationProperties.GetName(tab) ?? "?" : "not a tab");
            }

            var letters = new List<int>();
            foreach (Key key in new[] { Key.I, Key.G, Key.O, Key.A })
            {
                board.Press(key, RawInputModifiers.Alt);
                letters.Add(strip.SelectedIndex);
            }

            // The arrow keys in the strip are the TabControl's own.
            board.Press(Key.Right);
            letters.Add(strip.SelectedIndex);
            board.Press(Key.Left);
            letters.Add(strip.SelectedIndex);

            return (steps, focus, letters);
        });

        Assert.AreEqual("1 2 3 0 3 2", string.Join(" ", walked));
        Assert.AreEqual("Attention & reminders | Online services | AI assistant | General | AI assistant | Online services", string.Join(" | ", focused));
        Assert.AreEqual("3 0 2 1 2 1", string.Join(" ", lettered));
    }

    // Each tab fits the main window at its own size: nothing scrolls (#375),
    // but for Keep it safe, the last card on General. The maintainer put
    // Backup Library... and Restore Backup... on General, as 1.0.x's Settings
    // menu held them, when General had no room left at this size; General
    // may scroll to that card (it does in the example's window, whose banner
    // takes room), and everything above it still fits. Each tab's sizes go to
    // the test's output; the update check's line, empty until a check runs,
    // takes no room.
    [TestMethod]
    public void NoTabScrollsAtTheDefaultWindowSize()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            SettingsPageView view = PageView(board);
            TabControl strip = Named<TabControl>(view, "SettingsTabs");
            string[] scrollers = ["GeneralScroller", "AttentionScroller", "OnlineScroller", "AssistantScroller"];
            for (int index = 0; index < scrollers.Length; index++)
            {
                strip.SelectedIndex = index;
                Dispatcher.UIThread.RunJobs();
                ScrollViewer scroller = Named<ScrollViewer>(view, scrollers[index]);
                double keepItSafe = index == 0 ? KeepItSafeHeight(view) : 0;
                TestContext.WriteLine($"{scrollers[index]}: extent {scroller.Extent.Height:0.#} px, viewport {scroller.Viewport.Height:0.#} px, Keep it safe {keepItSafe:0.#} px");
                if (index == 0 && Named<TextBlock>(view, "UpdateCheckResult").IsVisible)
                {
                    found.Add("General's update check line takes room with no check run");
                }

                if (!scroller.IsEffectivelyVisible || scroller.Viewport.Height <= 0)
                {
                    found.Add($"{scrollers[index]} is not shown on its tab");
                }
                else if (scroller.Extent.Height - keepItSafe > scroller.Viewport.Height + 0.5)
                {
                    found.Add($"{scrollers[index]} needs {scroller.Extent.Height - keepItSafe:0} px in {scroller.Viewport.Height:0} above Keep it safe");
                }
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // Backup Library... and Restore Backup... on the General tab (#435, build
    // 20), where 1.0.x's Settings menu held them: under Keep it safe, with
    // Import & Export's words, on, and running the very commands of the
    // Import & Export page the navigator keeps (SettingsBackupRestoreTests
    // runs them).
    [TestMethod]
    public void TheGeneralTabHasImportAndExportsBackupAndRestore()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            SettingsPageView view = PageView(board);
            var importExport = board.Shell.Navigator.KeptPage(PageKey.ImportExport) as ImportExportViewModel
                ?? throw new AssertFailedException("The navigator keeps no Import & Export page.");

            found.AddRange(Shows(view, "General", ImportExportViewModel.KeepItSafe, ImportExportViewModel.BackupText, ImportExportViewModel.RestoreText));
            found.AddRange(HasIds(view, "General", "Settings.Backup", "Settings.Restore"));
            foreach ((string name, ICommand command) in new (string, ICommand)[] { ("BackupButton", importExport.BackupCommand), ("RestoreButton", importExport.RestoreCommand) })
            {
                Button button = Named<Button>(view, name);
                if (!ReferenceEquals(button.Command, command))
                {
                    found.Add($"{name} runs a command other than Import & Export's");
                }

                if (!button.IsEffectivelyVisible || !button.IsEffectivelyEnabled)
                {
                    found.Add($"{name} is hidden or off");
                }
            }

            Named<Border>(view, "KeepItSafeCard").BringIntoView();
            Dispatcher.UIThread.RunJobs();
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "settings-keepitsafe-light", TestContext);
            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // Edited in the window and saved, the settings are read back from disk by
    // a new session over the same folder (the round trip).
    [TestMethod]
    public void ASavedEditIsReadBackFromDisk()
    {
        using (DiskLibrarySession session = OpenSession())
        {
            Headless.Run(() =>
            {
                using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
                Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
                Dispatcher.UIThread.RunJobs();
                SettingsPageView view = PageView(board);
                try
                {
                    board.Click(Named<RadioButton>(view, "DarkChoice"));
                    Box(view, "Settings.FileDrawerThreshold").Value = 7;
                    Named<ComboBox>(view, "UpdateChannelBox").SelectedIndex = 1;
                    board.Click(Named<CheckBox>(view, "CheckAtStartBox"));
                    board.Press(Key.A, RawInputModifiers.Alt);
                    Box(view, "Settings.LongReviewDays").Value = 150;
                    Box(view, "Settings.ReminderDaysAhead").Value = 12;
                    board.Click(Named<CheckBox>(view, "ReminderNotificationsBox"));
                    board.Click(Named<Button>(view, "SaveButton"));
                    Dispatcher.UIThread.RunJobs();
                    Assert.AreEqual(SettingsPageViewModel.SavedNotice, board.Shell.Notice);
                }
                finally
                {
                    // The saved Dark repainted the application; the next test starts as the app does.
                    AppTheme.Of(Application.Current!).Appearance = Appearance.System;
                }
            });
        }

        using DiskLibrarySession reread = OpenSession();
        Assert.AreEqual(
            "Dark, drawer 7, long 150, revision 14, rejection 30, reminders True 12, Preview, check False",
            SettingsCopy.Line(reread.Settings));
    }

    // Numbers typed into the boxes, the last still being typed, are saved by
    // the window's save key and read back from disk; a number above the
    // range is brought into it, as today's NumericUpDown did.
    [TestMethod]
    public void TypedNumbersAreSavedByTheSaveKey()
    {
        using (DiskLibrarySession session = OpenSession())
        {
            (string notice, string shownInRange) = Headless.Run(() =>
            {
                using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
                Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings, Section: SettingsPageViewModel.AttentionSection)).GetAwaiter().GetResult());
                Dispatcher.UIThread.RunJobs();
                SettingsPageView view = PageView(board);
                TypeInto(board, view, "Settings.LongReviewDays", "800");
                TypeInto(board, view, "Settings.RevisionWarningDays", "21");
                TypeInto(board, view, "Settings.RecentRejectionDays", "45");
                board.Press(Key.S, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
                return (board.Shell.Notice, Box(view, "Settings.LongReviewDays").Value?.ToString() ?? "empty");
            });

            Assert.AreEqual(SettingsPageViewModel.SavedNotice, notice);
            Assert.AreEqual("730", shownInRange);
        }

        // The folder held no settings, so the channel saved is this build's
        // own (ReleaseChannels.DefaultTrackFor).
        using DiskLibrarySession reread = OpenSession();
        Assert.AreEqual(
            $"System, drawer 3, long 730, revision 21, rejection 45, reminders False 3, {ReleaseChannels.DefaultTrackFor(AboutSectionViewModel.ProgramVersion())}, check True",
            SettingsCopy.Line(reread.Settings));
    }

    // Opening the page and walking its tabs is no edit: the rail leaves it.
    // An edit keeps the page when the rail is clicked, and the notice strip
    // offers Save and Discard; Discard drops the edit and the page may go.
    [TestMethod]
    public void UnsavedChangesKeepThePageUntilDiscarded()
    {
        using DiskLibrarySession session = OpenSession();
        string before = SettingsCopy.Line(session.Settings);

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
            INavigator navigator = board.Shell.Navigator;
            Assert.IsTrue(navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            foreach (Key letter in new[] { Key.A, Key.O, Key.I, Key.G })
            {
                board.Press(letter, RawInputModifiers.Alt);
            }

            if (!navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult())
            {
                found.Add("A page only looked at was not left");
            }

            Assert.IsTrue(navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            SettingsPageView view = PageView(board);
            board.Click(Named<RadioButton>(view, "LightChoice"));
            if (navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult())
            {
                found.Add("The edited page was left without a word");
            }

            Dispatcher.UIThread.RunJobs();
            Control? notice = board.Window.GetVisualDescendants().OfType<Control>()
                .FirstOrDefault(control => control.IsEffectivelyVisible && AutomationProperties.GetAutomationId(control) == "Notice." + SettingsPageViewModel.UnsavedNoticeKey);
            if (notice is null)
            {
                found.Add("No unsaved-changes notice is shown");
                return found;
            }

            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "settings-unsaved-light", TestContext);
            string buttons = string.Join(" ", notice.GetVisualDescendants().OfType<Button>().Select(button => AutomationProperties.GetName(button)));
            if (buttons != "Save Discard")
            {
                found.Add("The notice's buttons are " + buttons);
            }

            board.Click(notice.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetName(button) == SettingsPageViewModel.DiscardActionLabel));
            Dispatcher.UIThread.RunJobs();
            if (Named<RadioButton>(view, "FollowSystemChoice").IsChecked != true)
            {
                found.Add("Discard did not show the saved appearance again");
            }

            if (!navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult())
            {
                found.Add("The page was not left after Discard");
            }

            Dispatcher.UIThread.RunJobs();
            if (board.Window.GetVisualDescendants().Any(control => control is Control shown && shown.IsEffectivelyVisible && AutomationProperties.GetAutomationId(shown) == "Notice." + SettingsPageViewModel.UnsavedNoticeKey))
            {
                found.Add("The notice stayed after the page was left");
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
        Assert.AreEqual(before, SettingsCopy.Line(session.Settings));
    }

    // Every stop Tab reaches on the two tabs built, the number boxes' text
    // included, is named for a screen reader; each box by its words and unit.
    [TestMethod]
    public void EveryStopOnTheBuiltTabsIsNamed()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> found = Headless.Run(() =>
        {
            var lines = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            SettingsPageView view = PageView(board);
            var model = (SettingsPageViewModel)view.DataContext!;
            foreach (Key letter in new[] { Key.G, Key.A })
            {
                board.Press(letter, RawInputModifiers.Alt);
                int stops = 0;
                foreach (Control stop in FocusWalk.Tab(board.Window, 60).Where(stop => stop.GetVisualAncestors().Contains(view)))
                {
                    stops++;
                    string name = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(stop).GetName();
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        lines.Add($"{letter}: {stop.GetType().Name} {AutomationProperties.GetAutomationId(stop)} has no name");
                    }

                    NumericUpDown? box = stop.GetVisualAncestors().OfType<NumericUpDown>().FirstOrDefault();
                    if (box is not null && box.DataContext is NumberSetting number && name != number.AccessibleName)
                    {
                        lines.Add($"{letter}: the box {number.AutomationId} is named \"{name}\", not \"{number.AccessibleName}\"");
                    }
                }

                if (stops == 0)
                {
                    lines.Add($"{letter}: Tab reaches nothing on the page");
                }
            }

            Assert.IsFalse(model.IsEdited, "Walking the page edited it.");
            return lines;
        });

        Assert.IsEmpty(found, string.Join(Environment.NewLine, found));
    }

    // Gives a box the keyboard, selects its text and types over it.
    private static void TypeInto(BoardWindow board, SettingsPageView view, string automationId, string text)
    {
        TextBox box = Box(view, automationId).GetVisualDescendants().OfType<TextBox>().First();
        box.Focus(NavigationMethod.Tab);
        box.SelectAll();
        Dispatcher.UIThread.RunJobs();
        PaperRoute.Desktop.Tests.Input.Keyboard.Type(board.Window, text);
    }

    // A saved appearance repaints the window at once, Dark then Light; the
    // page has no restart to offer.
    [TestMethod]
    public void AppearanceFollowsAtOnceInBothThemes()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> seen = Headless.Run(() =>
        {
            var variants = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, variant: null, DefaultWidth, DefaultHeight);
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            SettingsPageView view = PageView(board);

            board.Click(Named<RadioButton>(view, "DarkChoice"));
            board.Click(Named<Button>(view, "SaveButton"));
            Dispatcher.UIThread.RunJobs();
            variants.Add($"{AppTheme.Of(Application.Current!).Appearance}/{board.Window.ActualThemeVariant}");
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "settings-general-dark", TestContext);

            board.Click(Named<RadioButton>(view, "LightChoice"));
            board.Click(Named<Button>(view, "SaveButton"));
            Dispatcher.UIThread.RunJobs();
            variants.Add($"{AppTheme.Of(Application.Current!).Appearance}/{board.Window.ActualThemeVariant}");

            board.Click(Named<RadioButton>(view, "FollowSystemChoice"));
            board.Click(Named<Button>(view, "SaveButton"));
            Dispatcher.UIThread.RunJobs();
            variants.Add($"{AppTheme.Of(Application.Current!).Appearance}");
            return variants;
        });

        Assert.AreEqual("Dark/Dark | Light/Light | System", string.Join(" | ", seen));
        Assert.AreEqual(AppAppearance.System, session.Settings.Appearance);
    }

    // A value Save refuses, on a tab not shown: Save selects that tab, the
    // problem shows beside the box, the box has the keyboard, and nothing
    // was written.
    [TestMethod]
    public void ARefusedValueSelectsItsTabInTheWindow()
    {
        using DiskLibrarySession session = OpenSession();
        string settingsFile = Path.Combine(_root, "settings.json");
        DateTime? writtenBefore = File.Exists(settingsFile) ? File.GetLastWriteTimeUtc(settingsFile) : null;

        (int selected, string problem, bool boxFocused, string notice) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings, Section: SettingsPageViewModel.AttentionSection)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            SettingsPageView view = PageView(board);
            TextBox typed = Box(view, "Settings.LongReviewDays").GetVisualDescendants().OfType<TextBox>().First();
            typed.Focus(NavigationMethod.Tab);
            typed.SelectAll();
            board.Press(Key.Back);
            Dispatcher.UIThread.RunJobs();
            Assert.IsNull(((SettingsPageViewModel)view.DataContext!).LongReview.Value, "The box cleared from the keyboard is not empty.");
            board.Press(Key.G, RawInputModifiers.Alt);

            board.Click(Named<Button>(view, "SaveButton"));
            Dispatcher.UIThread.RunJobs();
            NumericUpDown box = Box(view, "Settings.LongReviewDays");
            string shown = string.Join(" ", ((Visual)box.Parent!).GetVisualDescendants().OfType<TextBlock>()
                .Where(block => block.Classes.Contains("settings-problem") && block.IsEffectivelyVisible).Select(block => block.Text));
            bool focused = board.Window.FocusManager?.GetFocusedElement() is Visual focus && (ReferenceEquals(focus, box) || focus.GetVisualAncestors().Contains(box));
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "settings-refused-light", TestContext);
            var result = (Named<TabControl>(view, "SettingsTabs").SelectedIndex, shown, focused, board.Shell.Notice);

            // The edit is dropped, so the window may close.
            board.Click(Named<Button>(view, "CancelButton"));
            return result;
        });

        Assert.AreEqual(1, selected, "Attention & reminders is selected.");
        Assert.AreEqual("Enter a whole number from 1 to 730.", problem);
        Assert.IsTrue(boxFocused, "The box has the keyboard.");
        StringAssert.Contains(notice, "Flag a long review after");
        DateTime? writtenAfter = File.Exists(settingsFile) ? File.GetLastWriteTimeUtc(settingsFile) : null;
        Assert.AreEqual(writtenBefore, writtenAfter, "Nothing was written.");
    }

    // Cancel drops the copy and goes back to the Board; nothing is written.
    [TestMethod]
    public void CancelInTheWindowDropsTheCopy()
    {
        using DiskLibrarySession session = OpenSession();
        string before = SettingsCopy.Line(session.Settings);

        (PageKey? shown, int settingsViews) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            SettingsPageView view = PageView(board);
            board.Click(Named<RadioButton>(view, "DarkChoice"));
            Box(view, "Settings.FileDrawerThreshold").Value = 19;
            board.Click(Named<Button>(view, "CancelButton"));
            Dispatcher.UIThread.RunJobs();
            return (board.Shell.Navigator.Current?.Page, board.Window.GetVisualDescendants().OfType<SettingsPageView>().Count(page => page.IsEffectivelyVisible));
        });

        Assert.AreEqual(PageKey.Board, shown);
        Assert.AreEqual(0, settingsViews);
        Assert.AreEqual(before, SettingsCopy.Line(session.Settings));
        using DiskLibrarySession reread = OpenSession();
        Assert.AreEqual(before, SettingsCopy.Line(reread.Settings));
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

    // The one Settings view the page host shows.
    private static SettingsPageView PageView(BoardWindow board) =>
        board.Window.GetVisualDescendants().OfType<SettingsPageView>().SingleOrDefault(view => view.IsEffectivelyVisible)
        ?? throw new AssertFailedException("The window shows no Settings page.");

    private static T Named<T>(Control view, string name)
        where T : Control =>
        view.FindControl<T>(name) ?? throw new AssertFailedException($"The Settings page has no {typeof(T).Name} named {name}.");

    // The height General's last card, Keep it safe, adds with the space
    // above it: the part of General that may lie below the default window.
    internal static double KeepItSafeHeight(Control view)
    {
        Border card = Named<Border>(view, "KeepItSafeCard");
        StackPanel tab = card.Parent as StackPanel ?? throw new AssertFailedException("Keep it safe is not a card of General.");
        Assert.AreSame(card, tab.Children[^1], "Keep it safe is not General's last card.");
        return card.Bounds.Height + tab.Spacing;
    }

    private static IReadOnlyList<TabItem> Tabs(SettingsPageView view) =>
        [.. Named<TabControl>(view, "SettingsTabs").GetVisualDescendants().OfType<TabItem>()];

    private static NumericUpDown Box(SettingsPageView view, string automationId) =>
        view.GetVisualDescendants().OfType<NumericUpDown>().FirstOrDefault(box => box.IsEffectivelyVisible && AutomationProperties.GetAutomationId(box) == automationId)
        ?? throw new AssertFailedException($"The tab shown has no box {automationId}.");

    // Each text the tab shown should draw, that it does not.
    private static IEnumerable<string> Shows(SettingsPageView view, string tab, params string[] texts)
    {
        Dispatcher.UIThread.RunJobs();
        HashSet<string> drawn = [.. view.GetVisualDescendants().Where(visual => visual is Visual { IsEffectivelyVisible: true }).SelectMany(TextsOf)];
        return texts.Where(text => !drawn.Contains(text)).Select(text => $"{tab}: \"{text}\" is not shown");
    }

    private static IEnumerable<string> TextsOf(Visual visual) => visual switch
    {
        AccessText { Text: { Length: > 0 } text } => [text.Replace("_", string.Empty, StringComparison.Ordinal)],
        TextBlock { Text: { Length: > 0 } text } => [text],
        ContentPresenter { Content: string text } => [text],
        _ => [],
    };

    // Each AutomationId the tab shown should hold, that it does not.
    private static IEnumerable<string> HasIds(SettingsPageView view, string tab, params string[] ids)
    {
        HashSet<string> held = [.. view.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible)
            .Select(AutomationProperties.GetAutomationId).OfType<string>()];
        return ids.Where(id => !held.Contains(id)).Select(id => $"{tab}: no control {id}");
    }
}
