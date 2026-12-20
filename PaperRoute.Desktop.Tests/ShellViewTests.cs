using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests;

// The shell view (d1 8, step 7): the window, the example banner, the rail's
// counts, the notice strip, Ctrl+1 and the F1 notice. The live rail's tests are
// ShellWindowTests (shell design B6b), the window's other keys
// WindowKeyTests (B7). Each test builds the example in
// a temporary folder of its own (never through TrialStartup, d1 6.1), under
// the assembly's storage guard.
[TestClass]
public sealed class ShellViewTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialShell-" + Guid.NewGuid().ToString("N"));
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
            // Left for Windows' temporary-file clean-up.
        }
    }

    // H4 (d1 6.2): the notice strip is a Polite live region, as today's status
    // line is (Form1.vb:42-43), on the element and on its automation peer,
    // and it shows the shell's notice as it changes. Extended to the notices
    // that stay (shell design B11 and section 6): the strip is the ContentInfo
    // landmark "Notices"; each notice that stays is a polite group named by
    // its text, a control element in the tree (a Border's peer is not one by
    // itself, and VoiceOver and Narrator meet only control elements), with
    // the class of its kind, its buttons named by their labels, above the
    // status line, Failure above Warning though the Warning came first; a
    // result still changes the status line beside them; showing them does not
    // move the keyboard (the guide's "without moving you from where you are",
    // USER_GUIDE.md:1078); and a withdrawn notice leaves the strip and the tree.
    [TestMethod]
    public void H4_TheNoticeStripIsAPoliteLiveRegion()
    {
        using DiskLibrarySession session = OpenSession();
        ShellViewModel shell = LibrarySessionTests.ShellOver(session);
        ICommand nothing = new RelayCommand(() => { });

        (AutomationLiveSetting setting, AutomationLiveSetting peerSetting, string id, string before, string after, bool visible) = Headless.Run(() =>
        {
            MainWindow window = Show(shell);
            try
            {
                TextBlock notice = Shell.NoticeStripViewTests.StatusLine(window);
                AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(notice);
                string first = notice.Text ?? string.Empty;
                ((IInteractions)shell).Notice("Loaded 7 manuscripts from local storage.");
                Dispatcher.UIThread.RunJobs();
                var result = (AutomationProperties.GetLiveSetting(notice), peer.GetLiveSetting(), peer.GetAutomationId() ?? string.Empty,
                              first, notice.Text ?? string.Empty, notice.IsEffectivelyVisible && notice.Bounds.Height > 0);

                // The notices that stay, the Warning shown first.
                RailPages(window)[0].Focus();
                Dispatcher.UIThread.RunJobs();
                object? focused = FocusWalk.Focused(window);
                const string Failure = "Warning: latest changes were not saved.";
                const string Warning = "Your settings could not be read; PaperRoute started with its defaults.";
                ((IInteractions)shell).Show(new StandingNotice("settings-unreadable", Warning, NoticeKind.Warning,
                    [new NoticeAction("Open the settings folder", nothing)]));
                ((IInteractions)shell).Show(new StandingNotice("save-failed", Failure, NoticeKind.Failure,
                    [new NoticeAction("Try again", nothing), new NoticeAction("Dismiss", nothing)]));
                ((IInteractions)shell).Notice("Search cleared.");
                Dispatcher.UIThread.RunJobs();

                Control strip = Shell.NoticeStripViewTests.Strip(window);
                AutomationPeer stripPeer = ControlAutomationPeer.CreatePeerForElement(strip);
                Assert.AreEqual(AutomationLandmarkType.ContentInfo, AutomationProperties.GetLandmarkType(strip), "The strip's landmark.");
                Assert.AreEqual(AutomationLandmarkType.ContentInfo, stripPeer.GetLandmarkType(), "The landmark the strip's peer reports.");
                Assert.AreEqual("Notices", stripPeer.GetName(), "The strip's name.");
                Assert.AreSame(focused, FocusWalk.Focused(window), "Showing a notice that stays moved the keyboard.");
                Assert.AreEqual("Search cleared.", notice.Text, "A result changes the status line beside the notices that stay.");
                Assert.AreEqual(AutomationLiveSetting.Polite, peer.GetLiveSetting(), "The status line is still polite beside the notices that stay.");

                List<Border> groups = strip.GetVisualDescendants().OfType<Border>().Where(border => border.Classes.Contains("notice")).ToList();
                CollectionAssert.AreEqual(new[] { Failure, Warning }, groups.Select(group => AutomationProperties.GetName(group)).ToArray(),
                    "The notices that stay, top first: Failure, then Warning.");
                var inTree = new HashSet<Control>(ReferenceEqualityComparer.Instance);
                Collect(stripPeer, inTree);
                string[][] labels = [["Try again", "Dismiss"], ["Open the settings folder"]];
                string[] kinds = ["failure", "warning"];
                double top = -1;
                for (int index = 0; index < groups.Count; index++)
                {
                    Border group = groups[index];
                    AutomationPeer groupPeer = ControlAutomationPeer.CreatePeerForElement(group);
                    string name = AutomationProperties.GetName(group) ?? string.Empty;
                    Assert.AreEqual(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(group), $"{name}: its LiveSetting.");
                    Assert.AreEqual(AutomationLiveSetting.Polite, groupPeer.GetLiveSetting(), $"{name}: the live setting its peer reports.");
                    Assert.AreEqual(AutomationControlType.Group, groupPeer.GetAutomationControlType(), $"{name}: its control type.");
                    Assert.AreEqual(name, groupPeer.GetName(), $"{name}: the name its peer reports.");
                    Assert.IsTrue(groupPeer.IsControlElement(), $"{name}: not a control element, so VoiceOver and Narrator skip it.");
                    Assert.Contains(group, inTree, $"{name}: not in the strip's automation tree.");
                    CollectionAssert.AreEqual(new[] { kinds[index] }, group.Classes.Intersect(new[] { "failure", "warning", "info" }).ToArray(),
                        $"{name}: the classes of its kind (Styles/Shell.axaml).");
                    CollectionAssert.AreEqual(labels[index],
                        group.GetVisualDescendants().OfType<Button>().Select(button => ControlAutomationPeer.CreatePeerForElement(button).GetName()).ToArray(),
                        $"{name}: its buttons, named by their labels.");
                    double groupTop = Top(group, window);
                    Assert.IsGreaterThan(top, groupTop, $"{name}: not below the notice before it.");
                    Assert.IsLessThanOrEqualTo(Top(notice, window), groupTop + group.Bounds.Height, $"{name}: not above the status line.");
                    top = groupTop;
                }

                // Withdrawn, each leaves the strip and the tree.
                ((IInteractions)shell).Withdraw("save-failed");
                ((IInteractions)shell).Withdraw("settings-unreadable");
                Dispatcher.UIThread.RunJobs();
                inTree.Clear();
                Collect(stripPeer, inTree);
                Assert.IsFalse(inTree.OfType<Border>().Any(border => border.Classes.Contains("notice")), "A withdrawn notice is still in the strip's automation tree.");
                Assert.IsFalse(strip.GetVisualDescendants().OfType<Border>().Any(border => border.Classes.Contains("notice") && border.IsEffectivelyVisible),
                    "A withdrawn notice is still shown.");
                return result;
            }
            finally
            {
                window.Close();
            }
        });

        Assert.AreEqual(AutomationLiveSetting.Polite, setting, "The notice strip's LiveSetting.");
        Assert.AreEqual(AutomationLiveSetting.Polite, peerSetting, "The live setting its automation peer reports.");
        Assert.AreEqual("Notice", id);
        Assert.AreEqual(ShellViewModel.LoadingText, before);
        Assert.AreEqual("Loaded 7 manuscripts from local storage.", after);
        Assert.IsTrue(visible, "The notice strip is not shown.");

        static void Collect(AutomationPeer peer, HashSet<Control> owners)
        {
            foreach (AutomationPeer child in peer.GetChildren())
            {
                if (child is ControlAutomationPeer control)
                {
                    owners.Add(control.Owner);
                }

                Collect(child, owners);
            }
        }

        static double Top(Control control, Window window) =>
            (control.TranslatePoint(default, window) ?? throw new AssertFailedException($"{control} is not in the window.")).Y;
    }

    // K6, the Ctrl+1 part (d1 4.5): Ctrl+1 and Ctrl+NumPad1 show the Board
    // (Form1.vb:2562-2565). Pressed while the Board shows, with the keyboard
    // on its rail item, Ctrl+1 is consumed and only checks the rail again
    // (Form1.Shell.vb:487-491): no history entry, no notice. Then each is
    // pressed while Library shows with the keyboard on its rail item; the
    // rail then checks the Board and nothing else changes.
    [TestMethod]
    public void K6_CtrlOneShowsTheBoard()
    {
        using DiskLibrarySession session = OpenSession();
        ShellViewModel shell = LibrarySessionTests.ShellOver(session);

        (bool onBoardStays, int backBefore, int backAfter, bool onBoardConsumed, string noticeBefore, string noticeAfter) onBoard = default;
        (bool afterDigit, bool afterNumPad, bool boardChecked, string notice) = Headless.Run(() =>
        {
            MainWindow window = Show(shell);
            try
            {
                RadioButton boardItem = RailPages(window)[0];
                boardItem.Focus();
                Dispatcher.UIThread.RunJobs();
                Assert.IsTrue(ReferenceEquals(shell.CurrentPage, shell.Board), "The Board shows before the first key.");
                int back = shell.Navigator.BackHistory.Count;
                string noticeBefore = shell.Notice;
                bool consumed = Shell.WindowKeyTests.HandledOnArrival(boardItem, Key.D1, () => Keyboard.Press(window, Key.D1, RawInputModifiers.Control));
                onBoard = (ReferenceEquals(shell.CurrentPage, shell.Board), back, shell.Navigator.BackHistory.Count, consumed, noticeBefore, shell.Notice);

                bool ShowsTheBoardAfter(Key key)
                {
                    Assert.IsTrue(shell.Navigator.GoAsync(new PageRequest(PageKey.Library)).GetAwaiter().GetResult(), "The navigator did not show Library.");
                    Dispatcher.UIThread.RunJobs();
                    RailPages(window)[1].Focus();
                    Assert.IsFalse(ReferenceEquals(shell.CurrentPage, shell.Board), "The Board shows before the key.");
                    Keyboard.Press(window, key, RawInputModifiers.Control);
                    return ReferenceEquals(shell.CurrentPage, shell.Board);
                }

                bool digit = ShowsTheBoardAfter(Key.D1);
                bool numPad = ShowsTheBoardAfter(Key.NumPad1);
                return (digit, numPad, RailPages(window)[0].IsChecked == true, shell.Notice);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.IsTrue(onBoard.onBoardStays, "Ctrl+1 on the Board left the Board.");
        Assert.AreEqual(onBoard.backBefore, onBoard.backAfter, "Ctrl+1 on the Board added a history entry.");
        Assert.IsTrue(onBoard.onBoardConsumed, "Ctrl+1 on the Board reached the rail item that has the keyboard.");
        Assert.AreEqual(onBoard.noticeBefore, onBoard.noticeAfter, "Ctrl+1 on the Board gave a notice.");
        Assert.IsTrue(afterDigit, "Ctrl+1 did not show the Board.");
        Assert.IsTrue(afterNumPad, "Ctrl+NumPad1 did not show the Board.");
        Assert.IsTrue(boardChecked, "The rail's Board item is not checked.");
        Assert.AreEqual(ShellViewModel.LoadingText, notice, "Ctrl+1 gives no notice.");
        Assert.IsTrue(shell.BoardItem.IsSelected);
        Assert.IsFalse(shell.RailPages.Skip(1).Any(page => page.IsSelected), "Only the Board is selected.");
    }

    // d1 1.2: F1 opens the User Guide today; until the Help panel (#435) it
    // gives a notice that says the guide is not in this Preview and names
    // the issue that builds it, as a page being built names its issue.
    [TestMethod]
    public void F1GivesANotice()
    {
        using DiskLibrarySession session = OpenSession();
        ShellViewModel shell = LibrarySessionTests.ShellOver(session);

        (string notice, string shown) = Headless.Run(() =>
        {
            MainWindow window = Show(shell);
            try
            {
                RailPages(window)[0].Focus();
                Keyboard.Press(window, Key.F1);
                TextBlock text = Shell.NoticeStripViewTests.StatusLine(window);
                return (shell.Notice, text.Text ?? string.Empty);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.AreEqual("The User Guide is not in this Preview yet; it is being built in issue #435.", ShellViewModel.HelpNotice);
        Assert.AreEqual(ShellViewModel.HelpNotice, notice);
        Assert.AreEqual(ShellViewModel.HelpNotice, shown, "The notice strip shows the notice.");
    }

    // A person's own library's window (Form1.vb:294-303): the title names the
    // profile, PaperRoute Tracker or PaperRoute Tracker [Development], and
    // there is no banner, as today.
    [TestMethod]
    [DataRow(false, "PaperRoute Tracker", DisplayName = "the standard profile")]
    [DataRow(true, "PaperRoute Tracker [Development]", DisplayName = "the development profile")]
    public void TheShellNamesAnOwnLibrary(bool development, string expected)
    {
        var session = new PaperRoute.Desktop.Tests.Board.MemorySession([], LargeLibraryFixture.Today) { Kind = LibraryKind.Own };
        ShellViewModel shell = LibrarySessionTests.ShellOver(session);
        shell.DevelopmentProfile = () => development;

        Assert.AreEqual(expected, shell.WindowTitle);
        Assert.IsFalse(shell.ShowsBanner, "An own library has a banner.");
        Assert.AreEqual(string.Empty, shell.BannerName);
        Assert.AreEqual(string.Empty, shell.BannerText);
        (string title, bool bannerShown) = Headless.Run(() =>
        {
            MainWindow window = Show(shell);
            try
            {
                Border banner = window.FindControl<Border>("Banner") ?? throw new AssertFailedException("The window has no banner.");
                return (window.Title ?? string.Empty, banner.IsEffectivelyVisible);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.AreEqual(expected, title, "The window does not show the shell's title.");
        Assert.IsFalse(bannerShown, "The own library's window shows a banner.");
    }

    // The example window's title and banner (d1 3.3; Form1.Example.vb:36-60):
    // today's title, and the banner is named "Example library" and holds
    // today's text, the trial's sentence gone (shell design B5).
    [TestMethod]
    public void TheTitleAndBannerNameTheExample()
    {
        using DiskLibrarySession session = OpenSession();
        ShellViewModel shell = LibrarySessionTests.ShellOver(session);

        (string title, string name, AutomationLandmarkType? landmark, string text) = Headless.Run(() =>
        {
            MainWindow window = Show(shell);
            try
            {
                Border banner = window.FindControl<Border>("Banner") ?? throw new AssertFailedException("The window has no banner.");
                TextBlock bannerText = window.FindControl<TextBlock>("BannerText") ?? throw new AssertFailedException("The banner has no text.");
                return (window.Title ?? string.Empty, AutomationProperties.GetName(banner) ?? string.Empty,
                        AutomationProperties.GetLandmarkType(banner), bannerText.Text ?? string.Empty);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.AreEqual("PaperRoute Tracker - Example Library", title, "Today's title (Form1.vb:294-303; shell design B5).");
        Assert.AreEqual("Example library", name, "Today's accessible name (Form1.Example.vb:48).");
        Assert.AreEqual(AutomationLandmarkType.Banner, landmark);
        Assert.AreEqual(ShellViewModel.ExampleBannerText, text);
        Assert.AreEqual(
            "Example library: a fictional research group's manuscripts, to explore and to teach with. " +
            "Change anything; it is discarded when this window closes, and your own library is never opened.",
            text,
            "Today's banner text (Form1.Example.vb:55-56), without the trial's sentence (shell design B5).");
    }

    // Form1.Shell.vb UpdateRailCounts (:420-435): no summary before the first
    // render; after the load, "7 manuscripts" and the Deadlines badge from
    // DeadlineService.CountDueNow over the library, both in the window.
    [TestMethod]
    public void TheRailCountsFollowTheLoadedLibrary()
    {
        using DiskLibrarySession session = OpenSession();
        ShellViewModel shell = LibrarySessionTests.ShellOver(session);
        Assert.AreEqual(string.Empty, shell.RailSummary, "No summary before the first render.");
        Assert.AreEqual(0, shell.DeadlinesItem.Count);

        Load(shell);
        int due = DeadlineService.CountDueNow(session.Manuscripts, session.Today);

        Assert.AreEqual("7 manuscripts", shell.RailSummary);
        Assert.AreEqual(due, shell.DeadlinesItem.Count, "The Deadlines badge counts what is due now.");
        Assert.AreEqual("Loaded 7 manuscripts from local storage.", shell.Notice);

        (string summary, bool summaryShown, bool badgeShown, string badge) = Headless.Run(() =>
        {
            MainWindow window = Show(shell);
            try
            {
                TextBlock text = window.FindControl<TextBlock>("RailSummary") ?? throw new AssertFailedException("The rail has no summary.");
                RadioButton deadlines = RailPages(window)[3];
                Border pill = deadlines.GetVisualDescendants().OfType<Border>().Single(border => border.Classes.Contains("rail-badge"));
                TextBlock count = pill.GetVisualDescendants().OfType<TextBlock>().Single();
                return (text.Text ?? string.Empty, text.IsEffectivelyVisible, pill.IsVisible, count.Text ?? string.Empty);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.AreEqual("7 manuscripts", summary);
        Assert.IsTrue(summaryShown);
        Assert.AreEqual(due > 0, badgeShown, "The badge shows only while something is due.");
        if (due > 0)
        {
            Assert.AreEqual(due.ToString(System.Globalization.CultureInfo.CurrentCulture), badge);
        }
    }

    // Pictures of the shell with the example loaded, for people to look at.
    [TestMethod]
    public void TheShellIsSavedInLight() => SaveShell(ThemeVariant.Light, "shell-light");

    [TestMethod]
    public void TheShellIsSavedInDark() => SaveShell(ThemeVariant.Dark, "shell-dark");

    private void SaveShell(ThemeVariant variant, string name)
    {
        using DiskLibrarySession session = OpenSession();
        ShellViewModel shell = LibrarySessionTests.ShellOver(session);
        Load(shell);

        string path = Headless.Run(() =>
        {
            MainWindow window = Show(shell, variant);
            try
            {
                return Pictures.Save(window, name, TestContext);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.IsTrue(File.Exists(path), $"No picture at {path}.");
    }

    // On the test thread: the session reads off it and the shell's notice and
    // the Board's render follow, before any window is made.
    private static void Load(ShellViewModel shell) =>
        shell.LoadCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(60)).GetAwaiter().GetResult();

    private static MainWindow Show(ShellViewModel shell, ThemeVariant? variant = null)
    {
        var window = new MainWindow { DataContext = shell, Width = 1280, Height = 800 };
        if (variant is not null)
        {
            window.RequestedThemeVariant = variant;
        }

        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static IReadOnlyList<RadioButton> RailPages(Window window) =>
        (window.FindControl<ItemsControl>("RailPages") ?? throw new AssertFailedException("The window has no rail pages."))
            .GetVisualDescendants().OfType<RadioButton>().ToList();

    private DiskLibrarySession OpenSession() => new(
        Path.Combine(_root, "data"),
        Path.Combine(_root, "library"),
        _root,
        LibraryKind.Example,
        LargeLibraryFixture.Today);
}
