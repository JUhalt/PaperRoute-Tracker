using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Platform;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Startup.OwnLibrary;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Startup.OwnLibrary;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Reminders;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.Desktop.Tests.Reminders;

// The start-up reminder in the app's own window (#432, build 17), headless:
// a person's start through the real steps (DesktopWindowStartup) over an own
// library in the temporary folder whose settings turn the reminder on, with
// the system and its notification the test's; the day read back from the
// settings file on disk; and the notice on the example, its parts found and
// named, in Light and in Dark. No system notification is ever shown: the
// notifier is a recording stand-in, and the real one is only asked with no
// window handle.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class StartReminderWindowTests : StorageCheckedTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-StartReminder-" + Guid.NewGuid().ToString("N"));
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

    // A person's start with the reminder on and three items due: the notice
    // shows in the window's strip on every system, the system notification
    // gets one call on Windows and none on Linux and macOS, and the day is in
    // the settings file on disk; a second start that day shows nothing.
    [TestMethod]
    [DataRow(true, 1, DisplayName = "a start on Windows")]
    [DataRow(false, 0, DisplayName = "a start on Linux or macOS")]
    public void APersonsStartRemindsOnceAndRecordsTheDayOnDisk(bool isWindows, int calls)
    {
        using OwnLibraryFolder folder = DueFolder(new AppSettings { ReminderNotificationsEnabled = true, ReminderNotificationDaysAhead = 3 });
        var notifier = new RecordingNotifier();

        Started first = Start(folder, isWindows, notifier, isExample: false);
        Assert.AreEqual(Words, first.Text, "The notice is 1.0.x's words for the three items due.");
        Assert.IsTrue(first.Drawn, "The notice strip does not draw the notice.");
        Assert.AreEqual("Open Deadlines | Dismiss", first.Buttons);
        Assert.HasCount(calls, notifier.Calls);
        if (calls == 1)
        {
            Assert.AreEqual((StartReminder.Title, Words), notifier.Calls[0]);
        }

        AppSettings onDisk = new AppSettingsService(folder.DataRoot).Load();
        Assert.AreEqual(LargeLibraryFixture.Today, onDisk.LastReminderNotificationDate, "The day was not written to the settings file.");
        Assert.IsTrue(onDisk.ReminderNotificationsEnabled, "The setting itself is kept.");
        Assert.AreEqual(3, onDisk.ReminderNotificationDaysAhead);

        Started second = Start(folder, isWindows, notifier, isExample: false);
        Assert.AreEqual(string.Empty, second.Text, "A second start the same day reminds again.");
        Assert.HasCount(calls, notifier.Calls, "The system notification was called again the same day.");
    }

    // The setting off, the example's start, and a day already recorded: no
    // notice, no system call, and the settings file keeps its day.
    [TestMethod]
    [DataRow(false, false, false, DisplayName = "the setting off")]
    [DataRow(true, true, false, DisplayName = "the example's start")]
    [DataRow(true, false, true, DisplayName = "already shown today")]
    public void NothingShowsWhenTheStartMustNotRemind(bool on, bool isExample, bool shownToday)
    {
        DateTime? day = shownToday ? LargeLibraryFixture.Today : null;
        using OwnLibraryFolder folder = DueFolder(new AppSettings { ReminderNotificationsEnabled = on, LastReminderNotificationDate = day });
        var notifier = new RecordingNotifier();

        Started started = Start(folder, isWindows: true, notifier, isExample);

        Assert.AreEqual(string.Empty, started.Text);
        Assert.IsEmpty(notifier.Calls);
        Assert.AreEqual(day, new AppSettingsService(folder.DataRoot).Load().LastReminderNotificationDate);
    }

    // The notice on the example, as the strip shows it under the page: a
    // polite group named by its words, and two buttons named by their labels
    // that the keyboard reaches; Open Deadlines goes to the Deadlines page and
    // takes the notice away. In Light and in Dark.
    [TestMethod]
    public void TheNoticeOnTheExampleHasEveryPartNamed()
    {
        foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            using DiskLibrarySession session = OpenExample();
            string words = StartReminder.SummaryFor(session) ?? throw new AssertFailedException("Nothing is due in the example.");
            StringAssert.EndsWith(words, ". Open Deadlines in PaperRoute for details.");
            Headless.Run(() =>
            {
                using BoardWindow window = BoardWindow.Show(session, variant);
                _ = new StartReminder(window.Shell.Services).Show(words);
                Dispatcher.UIThread.RunJobs();

                NoticeStripView strip = window.Window.GetVisualDescendants().OfType<NoticeStripView>().Single();
                Border notice = strip.GetVisualDescendants().OfType<Border>()
                    .Single(border => AutomationProperties.GetAutomationId(border) == "Notice." + StartReminder.NoticeKey);
                Assert.AreEqual(words, AutomationProperties.GetName(notice), $"{variant}: the group is not named by its words.");
                Assert.AreEqual(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(notice));
                Assert.IsTrue(notice.GetVisualDescendants().OfType<TextBlock>().Any(block => block.IsEffectivelyVisible && block.Text == words), $"{variant}: the words are not drawn.");

                Button[] buttons = [.. notice.GetVisualDescendants().OfType<Button>()];
                Assert.AreEqual("Open Deadlines | Dismiss", string.Join(" | ", buttons.Select(AutomationProperties.GetName)));
                foreach (Button button in buttons)
                {
                    Assert.IsTrue(button.IsEffectivelyVisible && button.IsEffectivelyEnabled, $"{variant}: {AutomationProperties.GetName(button)} is not on.");
                    Assert.IsTrue(button.Focusable && KeyboardNavigation.GetIsTabStop(button), $"{variant}: the keyboard does not reach {AutomationProperties.GetName(button)}.");
                }

                // Enter on Open Deadlines, as the keyboard presses it.
                buttons[0].Focus(NavigationMethod.Tab);
                Assert.IsTrue(buttons[0].IsFocused, $"{variant}: Open Deadlines does not take the keyboard.");
                window.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Assert.IsTrue(BoardWindow.WaitFor(() => window.Shell.Navigator.Current?.Page == PageKey.Deadlines, s_limit), $"{variant}: Open Deadlines did not open the Deadlines page.");
                Assert.IsFalse(window.Shell.NoticeStrip.StandingNotices.Any(shown => shown.Key == StartReminder.NoticeKey), $"{variant}: the notice stayed.");
            });
        }
    }

    // The real system notification asks the system nothing without a window
    // handle, for a blank message, off Windows or once disposed; and the
    // structure it would hand the shell has NOTIFYICONDATAW's size.
    [TestMethod]
    public void TheWindowsNotifierAsksNothingItCannotShow()
    {
        int asked = 0;
        var notifier = new WindowsNotifier(() =>
        {
            asked++;
            return IntPtr.Zero;
        });

        Assert.IsFalse(notifier.TryShow(StartReminder.Title, "   "), "A blank message was shown.");
        Assert.AreEqual(0, asked, "A blank message asked for the window.");
        Assert.IsFalse(notifier.TryShow(StartReminder.Title, Words), "A notification was shown with no window.");
        Assert.AreEqual(OperatingSystem.IsWindows() ? 1 : 0, asked, "Off Windows nothing is asked at all.");
        Assert.AreEqual(0, notifier.Showing);

        notifier.Dispose();
        Assert.IsFalse(notifier.TryShow(StartReminder.Title, Words));
        Assert.AreEqual(OperatingSystem.IsWindows() ? 1 : 0, asked, "A disposed notifier asked for the window.");

        Assert.AreEqual(IntPtr.Size == 8 ? WindowsNotifier.DataSize64 : WindowsNotifier.DataSize32, WindowsNotifier.DataSize);
    }

    // The platform's choice: a notifier on Windows, none elsewhere; and the
    // real start's default notifier, over a headless window with no handle,
    // shows nothing.
    [TestMethod]
    public void OnlyWindowsGetsANotifier()
    {
        Headless.Run(() =>
        {
            var window = new Window();
            Assert.AreEqual(IntPtr.Zero, window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero, "A headless window has a system handle: the test stops before the system is asked.");
            Assert.IsNull(DesktopPlatform.NotifierFor(window, isWindows: false), "Linux and macOS get a system notification.");
            using var notifier = DesktopPlatform.NotifierFor(window, isWindows: true) as WindowsNotifier
                ?? throw new AssertFailedException("Windows gets no system notification.");
            Assert.IsFalse(notifier.TryShow(StartReminder.Title, Words), "A window with no handle showed a notification.");
        });
    }

    private const string Words = "1 overdue, 1 due today, 1 upcoming within 3 days. Open Deadlines in PaperRoute for details.";

    // An own library whose one manuscript has a reminder overdue, one due
    // that day, one in two days and one in five, with these settings.
    private static OwnLibraryFolder DueFolder(AppSettings settings)
    {
        OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        try
        {
            folder.Ready();
            var paper = new Manuscript { Title = "Notification Paper" };
            foreach ((string title, int inDays) in new[] { ("Overdue", -1), ("Today", 0), ("Soon", 2), ("Later", 5) })
            {
                paper.Reminders.Add(new ManuscriptReminder { Title = title, DueDate = LargeLibraryFixture.Today.AddDays(inDays) });
            }

            new ManuscriptRepository(folder.DataFolder, folder.ManagedLibraryRoot).Save([paper]);
            new AppSettingsService(folder.DataRoot).Save(settings);
            return folder;
        }
        catch
        {
            folder.Dispose();
            throw;
        }
    }

    // A person's start over the folder through the real steps, the system and
    // its notification the test's; what the window's strip then holds of the
    // reminder (empty when nothing), whether the window draws it, and its
    // buttons. The window is closed and the session disposed before returning.
    private static Started Start(OwnLibraryFolder folder, bool isWindows, RecordingNotifier notifier, bool isExample)
    {
        var host = new RecordingHost();
        DiskLibrarySession? opened = null;
        try
        {
            return Headless.Run(() =>
            {
                // No hold of its own: a second copy's request is not this test's, and
                // the folder's hold listens once only.
                var steps = new DesktopWindowStartup(host, hold: null, ready => folder.Open(ready), folder.Step(),
                    failure => throw new AssertFailedException(failure.Heading), () => false)
                {
                    IsWindows = () => isWindows,
                    Notifier = _ => notifier,
                };
                Task<bool> run = WindowStartup.RunAsync(steps, isExample);
                Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, s_limit), "Start-up did not end.");
                Assert.IsTrue(run.Result, "The main window did not show.");
                opened = steps.Session as DiskLibrarySession;
                MainWindow main = host.Shown as MainWindow ?? throw new AssertFailedException("No main window was shown.");
                Dispatcher.UIThread.RunJobs();
                var notice = steps.Shell!.NoticeStrip.StandingNotices.SingleOrDefault(shown => shown.Key == StartReminder.NoticeKey);
                bool drawn = notice is not null && main.GetVisualDescendants().OfType<TextBlock>()
                    .Any(block => block.IsEffectivelyVisible && block.Text == notice.Text);
                string buttons = notice is null ? string.Empty : string.Join(" | ", notice.Actions.Select(action => action.Label));
                if (steps.Reminder?.Recorded is { } recorded)
                {
                    Assert.IsTrue(BoardWindow.WaitFor(() => recorded.IsCompleted, s_limit), "The settings save did not end.");
                    Assert.IsTrue(recorded.Result, "The settings save failed.");
                }

                main.Close();
                Dispatcher.UIThread.RunJobs();
                return new Started(notice?.Text ?? string.Empty, drawn, buttons);
            });
        }
        finally
        {
            opened?.Dispose();
        }
    }

    private DiskLibrarySession OpenExample()
    {
        string root = Path.Combine(_root, "example-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        LargeLibraryFixture.WriteExample(root);
        var session = new DiskLibrarySession(Path.Combine(root, "data"), Path.Combine(root, "library"), root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.HasCount(7, session.Manuscripts);
        return session;
    }

    private sealed record Started(string Text, bool Drawn, string Buttons);

    // The app's lifetime as a recording stand-in: the main window is shown in
    // Light, and an end is recorded, not made.
    private sealed class RecordingHost : IWindowStartupHost
    {
        public Window? Shown { get; private set; }

        public void ShowMainWindow(Window window)
        {
            window.RequestedThemeVariant = ThemeVariant.Light;
            Shown = window;
            window.Show();
        }

        public void Shutdown(int exitCode)
        {
        }
    }
}
