using System.Windows.Input;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Shell;

// The notice strip's view (shell design B11, 2.4 and 6): the notices that
// stay show above the status line with their buttons, and the buttons run
// their commands and come after the page in Tab order. The strip being a
// polite live region, for its status line and for each notice that stays, is
// ShellViewTests.H4_TheNoticeStripIsAPoliteLiveRegion. Nothing a person can
// reach shows a notice that stays yet (start-up's warnings and the recovery
// drafts bring the first), so each test shows one itself, through the shell,
// in the real window over the example, in a temporary folder of its own.
[TestClass]
public sealed class NoticeStripViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialNoticeStrip-" + Guid.NewGuid().ToString("N"));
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

    // The strip's status line in a shown main window. The strip is a view of
    // its own (Shell/NoticeStripView.axaml), so its text is named in the
    // view's name scope, not the window's.
    internal static TextBlock StatusLine(Window window) =>
        Strip(window).FindControl<TextBlock>("NoticeText")
            ?? throw new AssertFailedException("The notice strip has no status line.");

    internal static NoticeStripView Strip(Window window) =>
        window.FindControl<NoticeStripView>("NoticeStrip")
            ?? throw new AssertFailedException("The window has no notice strip.");

    // The buttons of the notices the strip shows, top first, by label.
    internal static IReadOnlyList<Button> Buttons(Window window) =>
        Strip(window).GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible).ToList();

    // A Failure notice with two buttons: a click on the first and Enter on
    // the second (the keyboard's way to a button, with the keyboard put there
    // as Tab puts it) each run their own command, once, and no other. The
    // second withdraws its notice, as a Dismiss would: the notice then leaves
    // the strip, and the status line stays.
    [TestMethod]
    public void ANoticesButtonsRunTheirCommands()
    {
        using DiskLibrarySession session = OpenSession();
        int retried = 0;
        int dismissed = 0;

        (string[] labels, (int Retried, int Dismissed) afterClick, int left, string status) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            var interactions = (IInteractions)board.Shell;
            var retry = new RelayCommand(() => retried++);
            var dismiss = new RelayCommand(() =>
            {
                dismissed++;
                interactions.Withdraw("save-failed");
            });
            interactions.Show(new StandingNotice("save-failed", "Warning: latest changes were not saved.", NoticeKind.Failure,
                [new NoticeAction("Try again", retry), new NoticeAction("Dismiss", dismiss)]));
            Dispatcher.UIThread.RunJobs();

            IReadOnlyList<Button> buttons = Buttons(board.Window);
            string[] shownLabels = buttons.Select(button => AutomationProperties.GetName(button) ?? string.Empty).ToArray();
            board.Click(buttons[0]);
            Dispatcher.UIThread.RunJobs();
            (int, int) counts = (retried, dismissed);

            Assert.IsTrue(buttons[1].Focus(NavigationMethod.Tab), "The Dismiss button takes the keyboard.");
            board.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            return (shownLabels, counts, Buttons(board.Window).Count, StatusLine(board.Window).Text ?? string.Empty);
        });

        CollectionAssert.AreEqual(new[] { "Try again", "Dismiss" }, labels, "The notice's buttons, named by their labels, in their order.");
        Assert.AreEqual((1, 0), afterClick, "A click on Try again runs its command once, and Dismiss's not at all.");
        Assert.AreEqual(1, retried, "Enter on Dismiss ran Try again's command as well.");
        Assert.AreEqual(1, dismissed, "Enter on Dismiss runs its command once.");
        Assert.AreEqual(0, left, "The withdrawn notice's buttons are still shown.");
        Assert.AreEqual("Loaded 7 manuscripts from local storage.", status, "The status line stays beside a notice and after it.");
    }

    // After a notice button the keyboard stays on the strip (section 6, "Focus
    // moves"), also when the button takes its own notice away, as a Dismiss
    // does: it goes to the first button of the notice now in that place, here
    // the Warning's; when the last notice goes, to the page's first stop (the
    // rule of section 3.2 for a page with no stop), never to nothing, from
    // where the next Tab would start again at the rail. A button that moves
    // the keyboard itself, as one that navigates does, keeps it where it went.
    [TestMethod]
    public void AButtonThatTakesItsNoticeAwayLeavesTheKeyboardOnTheStrip()
    {
        using DiskLibrarySession session = OpenSession();

        (string afterDismiss, string afterTheLast, bool onThePagesFirstStop, string afterMoving) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            var interactions = (IInteractions)board.Shell;
            interactions.Show(new StandingNotice("settings-unreadable", "Your settings could not be read; PaperRoute started with its defaults.", NoticeKind.Warning,
                [new NoticeAction("Open the settings folder", new RelayCommand(() => interactions.Withdraw("settings-unreadable")))]));
            interactions.Show(new StandingNotice("save-failed", "Warning: latest changes were not saved.", NoticeKind.Failure,
                [new NoticeAction("Try again", new RelayCommand(() => { })), new NoticeAction("Dismiss", new RelayCommand(() => interactions.Withdraw("save-failed")))]));
            Dispatcher.UIThread.RunJobs();

            Assert.IsTrue(Buttons(board.Window)[1].Focus(NavigationMethod.Tab), "The Dismiss button takes the keyboard.");
            board.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            string dismissed = Describe(FocusWalk.Focused(board.Window));

            board.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            object? last = FocusWalk.Focused(board.Window);
            PageHost host = board.Window.FindControl<PageHost>("PageHost") ?? throw new AssertFailedException("The window has no page host.");
            Control page = host.Children.Single(child => child.IsVisible);
            bool firstStop = last is not null && ReferenceEquals(last, FocusManager.FindFirstFocusableElement(page));
            string lastText = Describe(last);

            Control rail = board.Window.FindControl<Border>("Rail") ?? throw new AssertFailedException("The window has no rail.");
            RadioButton railStop = rail.GetVisualDescendants().OfType<RadioButton>().First(item => item.IsTabStop);
            interactions.Show(new StandingNotice("update", "PaperRoute 1.1.1 is ready.", NoticeKind.Info,
                [new NoticeAction("Open", new RelayCommand(() =>
                {
                    railStop.Focus(NavigationMethod.Tab);
                    interactions.Withdraw("update");
                }))]));
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(Buttons(board.Window)[0].Focus(NavigationMethod.Tab), "The Open button takes the keyboard.");
            board.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            return (dismissed, lastText, firstStop, Describe(FocusWalk.Focused(board.Window)));
        });

        Assert.AreEqual("Button 'Open the settings folder'", afterDismiss, "After Dismiss, with the Warning still shown, the keyboard is on the Warning's button.");
        Assert.AreNotEqual("nothing", afterTheLast, "After the last notice went, the keyboard is on nothing.");
        Assert.IsTrue(onThePagesFirstStop, $"After the last notice went, the keyboard is on {afterTheLast}, not on the page's first stop.");
        Assert.AreEqual("RadioButton 'Board'", afterMoving, "A button that moved the keyboard itself does not keep it there.");
    }

    private static string Describe(object? focused) =>
        focused is Control control ? $"{control.GetType().Name} '{AutomationProperties.GetName(control)}'" : "nothing";

    // Tab reaches the strip's buttons last: after the rail and every stop of
    // the page, the Failure notice's two buttons, then the Warning notice's
    // one, the order the strip shows them in, though the Warning was shown
    // first (section 6: "the page, the Help panel, the strip's buttons").
    [TestMethod]
    public void TheStripsButtonsComeAfterThePageInTabOrder()
    {
        using DiskLibrarySession session = OpenSession();
        ICommand nothing = new RelayCommand(() => { });

        (string order, string[] lastThree, int stops) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            var interactions = (IInteractions)board.Shell;
            interactions.Show(new StandingNotice("settings-unreadable", "Your settings could not be read; PaperRoute started with its defaults.", NoticeKind.Warning,
                [new NoticeAction("Open the settings folder", nothing)]));
            interactions.Show(new StandingNotice("save-failed", "Warning: latest changes were not saved.", NoticeKind.Failure,
                [new NoticeAction("Try again", nothing), new NoticeAction("Dismiss", nothing)]));
            Dispatcher.UIThread.RunJobs();

            Control rail = board.Window.FindControl<Border>("Rail") ?? throw new AssertFailedException("The window has no rail.");
            Control host = board.Window.FindControl<PageHost>("PageHost") ?? throw new AssertFailedException("The window has no page host.");
            Control strip = Strip(board.Window);
            IReadOnlyList<Control> walk = FocusWalk.Tab(board.Window, AccessibilityTreeTests.ExampleTabLimit);
            var regions = new List<string>();
            foreach (Control stop in walk)
            {
                string region = Within(stop, rail) ? "rail" : Within(stop, host) ? "page" : Within(stop, strip) ? "strip" : "elsewhere: " + stop.Name;
                if (regions.Count == 0 || regions[^1] != region)
                {
                    regions.Add(region);
                }
            }

            return (string.Join(", ", regions),
                    walk.TakeLast(3).Select(stop => AutomationProperties.GetName(stop) ?? string.Empty).ToArray(),
                    walk.Count);
        });

        Assert.AreEqual("rail, page, strip", order, $"The regions Tab goes through, in order ({stops} stops).");
        CollectionAssert.AreEqual(new[] { "Try again", "Dismiss", "Open the settings folder" }, lastThree,
            "Tab's last stops: the Failure notice's buttons, then the Warning notice's.");
    }

    private static bool Within(Control control, Control region) =>
        ReferenceEquals(control, region) || control.GetVisualAncestors().Contains(region);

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
}
