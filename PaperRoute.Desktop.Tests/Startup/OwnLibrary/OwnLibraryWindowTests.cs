using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Startup.OwnLibrary;
using PaperRoute.Desktop.Styles;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.Desktop.Tests.Startup.OwnLibrary;

// Start-up's window steps over a person's own library and the example
// (build 6 W1a and W1b), headless, with the real steps (DesktopWindowStartup)
// over an OwnLibraryFolder in the temporary folder: the storage step, the
// library read before the window shows, "PaperRoute could not start" in place
// of an empty Board, the title that names the profile, the example's
// "Return to My Library", and a second copy's request to come forward. The
// app's lifetime is a recording stand-in; no default root is resolved.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class OwnLibraryWindowTests : StorageCheckedTests
{
    // A bound on a wait that only a failure reaches.
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    public TestContext TestContext { get; set; } = null!;

    // A library the load cannot read shows "PaperRoute could not start"
    // before any main window, never an empty Board. Use the Previous Save
    // mends it, the window's button then reads Open PaperRoute (decision b of
    // 2026-12-04), and pressing it reads the library again and shows the
    // Board over it.
    [TestMethod]
    public void ADamagedOwnLibraryShowsTheFailureWindowNotAnEmptyBoard()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Damaged();
        var host = new RecordingHost();
        var recovery = new MendingRecovery(folder.LibraryFile, folder.WholeLibrary);
        DiskLibrarySession? opened = null;

        try
        {
            int storageRunsBefore = folder.StorageRuns;
            (StartupFailureKind kind, bool mainWindowBefore, string closeBefore, string closeAfter, bool shown, string[] titles, string[] pictures) = Headless.Run(() =>
            {
                StartupFailureWindow? failureWindow = null;
                DesktopWindowStartup steps = Steps(folder, host, failure =>
                {
                    failureWindow = StartupFailureWindow.For(failure, () => recovery, new WindowStartupQuestions(_ => Task.FromResult<string?>(null)), new RecordingOpenActions());
                    failureWindow.RequestedThemeVariant = ThemeVariant.Light;
                    failureWindow.Show();
                    return failureWindow.Answer;
                });
                Task<bool> run = WindowStartup.RunAsync(steps, isExample: false);
                Assert.IsTrue(BoardWindow.WaitFor(() => failureWindow is not null || run.IsCompleted, s_limit), "Start-up neither showed a failure nor ended.");
                opened = steps.Session as DiskLibrarySession;
                StartupFailureWindow window = failureWindow ?? throw new AssertFailedException("A library that could not be read showed no failure window.");
                bool before = host.Shown is not null;
                var model = (StartupFailureViewModel)window.DataContext!;
                Button close = Part<Button>(window, "CloseButton");
                string closeText = AutomationProperties.GetName(close) ?? string.Empty;

                Click(Part<Button>(window, "UsePreviousSave"));
                Assert.IsTrue(BoardWindow.WaitFor(() => model.Recovered, s_limit), $"The previous save was not put in place: {model.Status}");
                string recoveredText = AutomationProperties.GetName(close) ?? string.Empty;
                Easing.WaitUntilSteady(window);
                string failurePicture = Pictures.Save(window, "ownlib-failure-recovered-light", TestContext);

                Click(close);
                Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, s_limit), "Start-up did not go on after Open PaperRoute.");
                MainWindow main = host.Shown as MainWindow ?? throw new AssertFailedException("No main window was shown after the recovery.");
                Easing.WaitUntilSteady(main);
                string boardPicture = Pictures.Save(main, "ownlib-board-after-recovery-light", TestContext);
                string[] cards = [.. steps.Shell!.Board.Shelves.SelectMany(shelf => shelf.Cards).Select(card => card.Title)];
                main.Close();
                Dispatcher.UIThread.RunJobs();
                return (model.Failure.Kind, before, closeText, recoveredText, run.Result, cards, new[] { failurePicture, boardPicture });
            });

            Assert.AreEqual(StartupFailureKind.ManuscriptLibrary, kind, "The failure is the library's, as today's load names it.");
            Assert.IsFalse(mainWindowBefore, "A main window was shown over a library that could not be read.");
            Assert.AreEqual("Close", closeBefore, "Before a recovery the button is Close.");
            Assert.AreEqual("Open PaperRoute", closeAfter, "After a recovery the button reads Open PaperRoute.");
            Assert.AreEqual(1, recovery.Uses, "The previous save was put in place once.");
            Assert.AreEqual(2, folder.StorageRuns - storageRunsBefore,
                "The storage step runs once at start and again after the recovery, as today's restart runs it (Program.vb:110-115).");
            Assert.IsTrue(shown, "Start-up ended without its main window.");
            Assert.IsNull(host.ExitCode, "Start-up ended the app.");
            CollectionAssert.AreEquivalent(OwnLibraryFolder.Titles, titles, "The Board shows the mended library.");
            foreach (string picture in pictures)
            {
                Assert.IsTrue(File.Exists(picture), $"No picture at {picture}.");
            }
        }
        finally
        {
            opened?.Dispose();
        }
    }

    // The same failure closed without a recovery ends start-up with 0 and no
    // window, as today's EndFailedStartup closes the form (Form1.vb:1453).
    [TestMethod]
    public void ADamagedOwnLibraryClosedWithoutRecoveringEndsStartup()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Damaged();
        var host = new RecordingHost();
        DiskLibrarySession? opened = null;
        try
        {
            bool shown = Headless.Run(() =>
            {
                DesktopWindowStartup steps = Steps(folder, host, _ => Task.FromResult(false));
                Task<bool> run = WindowStartup.RunAsync(steps, isExample: false);
                Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, s_limit), "Start-up did not end.");
                opened = steps.Session as DiskLibrarySession;
                return run.Result;
            });

            Assert.IsFalse(shown, "A window was shown over a library that could not be read.");
            Assert.IsNull(host.Shown, "A main window was shown.");
            Assert.AreEqual(WindowStartup.EndedExitCode, host.ExitCode, "Start-up did not end the app with 0.");
        }
        finally
        {
            opened?.Dispose();
        }
    }

    // A first start with no library at all, an empty profile: the storage
    // step makes the folders and the marker, the library reads as empty, and
    // the Board shows the welcome. No failure is shown.
    [TestMethod]
    public void AFirstStartWithNoLibraryReachesTheWelcome()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        var host = new RecordingHost();
        DiskLibrarySession? opened = null;
        try
        {
            (bool shown, bool empty, bool welcome, string title, string picture) = Headless.Run(() =>
            {
                DesktopWindowStartup steps = Steps(folder, host, failure => throw new AssertFailedException($"A first start showed a failure: {failure.Heading}"));
                Task<bool> run = WindowStartup.RunAsync(steps, isExample: false);
                Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, s_limit), "Start-up did not end.");
                opened = steps.Session as DiskLibrarySession;
                MainWindow main = host.Shown as MainWindow ?? throw new AssertFailedException("No main window was shown.");
                Easing.WaitUntilSteady(main);
                WelcomeView view = main.GetVisualDescendants().OfType<WelcomeView>().Single(control => control.Name == "Welcome");
                string saved = Pictures.Save(main, "ownlib-welcome-light", TestContext);
                bool visible = view.IsEffectivelyVisible;
                string windowTitle = main.Title ?? string.Empty;
                main.Close();
                Dispatcher.UIThread.RunJobs();
                return (run.Result, steps.Shell!.Board.IsLibraryEmpty, visible, windowTitle, saved);
            });

            Assert.IsTrue(shown, "Start-up ended without its main window.");
            Assert.IsTrue(empty, "An empty profile read as a library.");
            Assert.IsTrue(welcome, "The welcome is not shown on an empty profile.");
            Assert.AreEqual(LibraryWindowIdentity.OwnTitle, title);
            Assert.IsTrue(File.Exists(folder.SchemaFilePath), "The storage step wrote no marker on a first start.");
            Assert.IsTrue(File.Exists(picture), $"No picture at {picture}.");
        }
        finally
        {
            opened?.Dispose();
        }
    }

    // The title names the profile (Form1.vb:294-303): the own library's is
    // PaperRoute Tracker, or PaperRoute Tracker [Development] in the
    // development profile; the example's names the example. The own window
    // has no banner.
    [TestMethod]
    [DataRow(false, "PaperRoute Tracker", DisplayName = "the standard profile")]
    [DataRow(true, "PaperRoute Tracker [Development]", DisplayName = "the development profile")]
    public void TheTitleNamesTheProfile(bool development, string expected)
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        var host = new RecordingHost();
        DiskLibrarySession? opened = null;
        try
        {
            (string title, bool banner) = Headless.Run(() =>
            {
                DesktopWindowStartup steps = Steps(folder, host, failure => throw new AssertFailedException(failure.Heading), development);
                Task<bool> run = WindowStartup.RunAsync(steps, isExample: false);
                Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, s_limit), "Start-up did not end.");
                opened = steps.Session as DiskLibrarySession;
                MainWindow main = host.Shown as MainWindow ?? throw new AssertFailedException("No main window was shown.");
                string shownTitle = main.Title ?? string.Empty;
                bool bannerShown = main.FindControl<Border>("Banner")!.IsEffectivelyVisible;
                main.Close();
                Dispatcher.UIThread.RunJobs();
                return (shownTitle, bannerShown);
            });

            Assert.AreEqual(expected, title);
            Assert.IsFalse(banner, "The own library's window shows a banner.");
        }
        finally
        {
            opened?.Dispose();
        }

        Assert.AreEqual(ShellViewModel.ExampleWindowTitle, LibraryWindowIdentity.For(LibraryKind.Example, () => true).Title, "The example's title names the example in any profile.");
    }

    // The window takes the library's stored appearance before it shows, as
    // today's start applies it before the first window
    // (ApplicationEvents.vb:15-22): a person who chose Dark in PaperRoute
    // 1.0.x opens in Dark. Settings that could not be read give System.
    [TestMethod]
    public void TheWindowTakesTheStoredAppearance()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        File.WriteAllText(Path.Combine(folder.DataRoot, "settings.json"), "{\"Appearance\":\"Dark\"}");
        var host = new RecordingHost();
        DiskLibrarySession? opened = null;
        try
        {
            (Appearance before, Appearance shown) = Headless.Run(() =>
            {
                AppTheme theme = AppTheme.Of(Application.Current!);
                Appearance start = theme.Appearance;
                try
                {
                    DesktopWindowStartup steps = Steps(folder, host, failure => throw new AssertFailedException(failure.Heading));
                    steps.Theme = theme;
                    Task<bool> run = WindowStartup.RunAsync(steps, isExample: false);
                    Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, s_limit), "Start-up did not end.");
                    opened = steps.Session as DiskLibrarySession;
                    Appearance taken = theme.Appearance;
                    host.Shown?.Close();
                    Dispatcher.UIThread.RunJobs();
                    return (start, taken);
                }
                finally
                {
                    theme.Appearance = Appearance.System;
                    Dispatcher.UIThread.RunJobs();
                }
            });

            Assert.AreEqual(Appearance.System, before, "The theme was not at System before the start.");
            Assert.AreEqual(Appearance.Dark, shown, "The window did not take the stored appearance.");
        }
        finally
        {
            opened?.Dispose();
        }

        Assert.AreEqual(Appearance.Light, AppTheme.AppearanceOf(AppAppearance.Light));
        Assert.AreEqual(Appearance.System, AppTheme.AppearanceOf(new AppSettings().Appearance), "The default is System.");
        Assert.AreEqual(Appearance.System, AppTheme.AppearanceOf(null), "Settings that could not be read give System.");
    }

    // The example's start takes its library's stored appearance through the
    // same step as the own library's (AppTheme.TakeStored), before its window
    // shows.
    [TestMethod]
    public void TheExampleWindowTakesTheStoredAppearance()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        string exampleRoot = Path.Combine(folder.Root, "example");
        LargeLibraryFixture.WriteExample(exampleRoot);
        File.WriteAllText(Path.Combine(exampleRoot, "settings.json"), "{\"Appearance\":\"Light\"}");
        using var example = new DiskLibrarySession(
            Path.Combine(exampleRoot, "data"), Path.Combine(exampleRoot, "library"), exampleRoot, LibraryKind.Example, LargeLibraryFixture.Today);
        var host = new RecordingHost();

        (Appearance before, Appearance shown) = Headless.Run(() =>
        {
            AppTheme theme = AppTheme.Of(Application.Current!);
            Appearance start = theme.Appearance;
            try
            {
                var steps = new DesktopWindowStartup(host, folder.Hold, _ => example, folder.Step(),
                    failure => throw new AssertFailedException(failure.Heading), () => false) { Theme = theme };
                Task<bool> run = WindowStartup.RunAsync(steps, isExample: true);
                Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, s_limit), "Start-up did not end.");
                Appearance taken = theme.Appearance;
                host.Shown?.Close();
                Dispatcher.UIThread.RunJobs();
                return (start, taken);
            }
            finally
            {
                theme.Appearance = Appearance.System;
                Dispatcher.UIThread.RunJobs();
            }
        });

        Assert.AreEqual(Appearance.System, before, "The theme was not at System before the start.");
        Assert.AreEqual(Appearance.Light, shown, "The example's window did not take the stored appearance.");
    }

    // The example opens as a copy of its own with today's banner, whose
    // "Return to My Library" closes the example's window through its normal
    // close path (Form1.Example.vb:64-82); the person's own window, another
    // process, is unchanged.
    [TestMethod]
    public void ReturnToMyLibraryClosesTheExampleWindow()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        string exampleRoot = Path.Combine(folder.Root, "example");
        LargeLibraryFixture.WriteExample(exampleRoot);
        using var example = new DiskLibrarySession(
            Path.Combine(exampleRoot, "data"), Path.Combine(exampleRoot, "library"), exampleRoot, LibraryKind.Example, LargeLibraryFixture.Today);
        var host = new RecordingHost();

        (string title, string name, string help, string[] classes, bool closed, string picture) = Headless.Run(() =>
        {
            var steps = new DesktopWindowStartup(host, folder.Hold, _ => example, folder.Step(),
                failure => throw new AssertFailedException(failure.Heading), () => false);
            Task<bool> run = WindowStartup.RunAsync(steps, isExample: true);
            Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, s_limit), "Start-up did not end.");
            MainWindow main = host.Shown as MainWindow ?? throw new AssertFailedException("No main window was shown.");
            Easing.WaitUntilSteady(main);
            Button back = main.GetVisualDescendants().OfType<Button>().Single(button => button.Name == LibraryWindowDressing.ReturnButtonName);
            string saved = Pictures.Save(main, "ownlib-example-banner-light", TestContext);
            bool isClosed = false;
            main.Closed += (_, _) => isClosed = true;

            Click(back);
            BoardWindow.WaitFor(() => isClosed, s_limit);
            return (main.Title ?? string.Empty, AutomationProperties.GetName(back) ?? string.Empty, AutomationProperties.GetHelpText(back) ?? string.Empty,
                back.Classes.ToArray(), isClosed, saved);
        });

        Assert.AreEqual(ShellViewModel.ExampleWindowTitle, title);
        Assert.AreEqual("Return to My Library", name, "Today's button.");
        Assert.AreEqual("Closes the example window. Your own PaperRoute window is unchanged.", help, "Today's description for a screen reader.");
        CollectionAssert.Contains(classes, "primary", "Today's button has the primary role.");
        Assert.IsTrue(closed, "Return to My Library did not close the example's window.");
        Assert.IsTrue(File.Exists(picture), $"No picture at {picture}.");
    }

    // A second copy's request to come forward brings the main window back
    // from minimised (Program.vb:121-132). The request arrives on the hold's
    // own thread and is posted to the interface thread.
    [TestMethod]
    public void ASecondStartBringsTheWindowForward()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        var host = new RecordingHost();
        DiskLibrarySession? opened = null;
        try
        {
            (WindowState minimised, WindowState after) = Headless.Run(() =>
            {
                DesktopWindowStartup steps = Steps(folder, host, failure => throw new AssertFailedException(failure.Heading));
                Task<bool> run = WindowStartup.RunAsync(steps, isExample: false);
                Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, s_limit), "Start-up did not end.");
                opened = steps.Session as DiskLibrarySession;
                MainWindow main = host.Shown as MainWindow ?? throw new AssertFailedException("No main window was shown.");
                main.WindowState = WindowState.Minimized;
                Dispatcher.UIThread.RunJobs();
                WindowState before = main.WindowState;

                Assert.IsTrue(folder.Instances.AskToComeForward(folder.DataRoot, TimeSpan.FromSeconds(2)), "The request did not reach the hold.");
                BoardWindow.WaitFor(() => main.WindowState != WindowState.Minimized, s_limit);
                WindowState state = main.WindowState;
                main.Close();
                Dispatcher.UIThread.RunJobs();
                return (before, state);
            });

            Assert.AreEqual(WindowState.Minimized, minimised, "The window was not minimised first.");
            Assert.AreEqual(WindowState.Normal, after, "A second start did not bring the window forward.");
            Assert.IsEmpty(((Platform.FakeSingleInstance.FakeInstanceHold)folder.Hold).Thrown, "The come-forward request threw on the hold's thread.");
        }
        finally
        {
            opened?.Dispose();
        }
    }

    // A person's start hands the shell the key style it is given (macOS
    // design MC4b), as the app's other starts do: a real start gives the
    // running system's, so on macOS the shell names and binds the Command
    // keys. Steps made without one keep the PC's names.
    [TestMethod]
    [DataRow(null, KeyStyle.Pc, DisplayName = "no style given")]
    [DataRow(KeyStyle.Mac, KeyStyle.Mac, DisplayName = "the Mac's")]
    [DataRow(KeyStyle.Pc, KeyStyle.Pc, DisplayName = "the PC's")]
    public void APersonsStartHandsTheShellTheGivenKeyStyle(KeyStyle? given, KeyStyle expected)
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        var host = new RecordingHost();
        DiskLibrarySession? opened = null;
        try
        {
            (KeyStyle style, string save) = Headless.Run(() =>
            {
                DesktopWindowStartup steps = Steps(folder, host, failure => throw new AssertFailedException(failure.Heading));
                if (given is { } chosen)
                {
                    steps.KeyStyle = chosen;
                }

                Task<bool> run = WindowStartup.RunAsync(steps, isExample: false);
                Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, s_limit), "Start-up did not end.");
                opened = steps.Session as DiskLibrarySession;
                ShortcutNames names = steps.Shell!.ShortcutNames;
                host.Shown?.Close();
                Dispatcher.UIThread.RunJobs();
                return (names.Style, names.Save);
            });

            Assert.AreEqual(expected, style, "The shell does not name its shortcuts in the given style.");
            Assert.AreEqual(ShortcutNames.For(expected).Save, save);
        }
        finally
        {
            opened?.Dispose();
        }
    }

    // App Translocation (macOS, build 24): a person's start from the hidden
    // read-only copy macOS runs a downloaded app from shows, after the first
    // render, one notice in the window's notice strip, to quit and move
    // PaperRoute Tracker to Applications. A Mac start from Applications says
    // nothing, nor does a start on Windows or Linux from any path, nor the
    // example's start, which runs no update check. The system and the
    // program's path are the test's.
    [TestMethod]
    [DataRow(true, AppTranslocationTests.TranslocatedProgram, false, 1, DisplayName = "a translocated Mac start")]
    [DataRow(true, AppTranslocationTests.ApplicationsProgram, false, 0, DisplayName = "a Mac start from Applications")]
    [DataRow(false, AppTranslocationTests.TranslocatedProgram, false, 0, DisplayName = "a start on Windows or Linux")]
    [DataRow(true, AppTranslocationTests.TranslocatedProgram, true, 0, DisplayName = "the example's start")]
    public void ATranslocatedMacStartSaysToMoveTheAppToApplications(bool isMacOS, string programPath, bool isExample, int expected)
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        var host = new RecordingHost();
        DiskLibrarySession? opened = null;
        try
        {
            (int notices, string text, bool shown) = Headless.Run(() =>
            {
                DesktopWindowStartup steps = Steps(folder, host, failure => throw new AssertFailedException(failure.Heading));
                steps.IsMacOS = () => isMacOS;
                steps.ProgramPath = () => programPath;
                Task<bool> run = WindowStartup.RunAsync(steps, isExample);
                Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, s_limit), "Start-up did not end.");
                opened = steps.Session as DiskLibrarySession;
                MainWindow main = host.Shown as MainWindow ?? throw new AssertFailedException("No main window was shown.");
                Dispatcher.UIThread.RunJobs();
                StandingNotice[] mine = [.. steps.Shell!.NoticeStrip.StandingNotices.Where(notice => notice.Key == AppTranslocation.NoticeKey)];
                bool drawn = main.GetVisualDescendants().OfType<TextBlock>()
                    .Any(block => block.IsEffectivelyVisible && block.Text == AppTranslocation.NoticeText);
                main.Close();
                Dispatcher.UIThread.RunJobs();
                return (mine.Length, mine.FirstOrDefault()?.Text ?? string.Empty, drawn);
            });

            Assert.AreEqual(expected, notices);
            Assert.AreEqual(expected == 1 ? AppTranslocation.NoticeText : string.Empty, text);
            Assert.AreEqual(expected == 1, shown, "The notice strip does not draw what it holds.");
        }
        finally
        {
            opened?.Dispose();
        }
    }

    // The real steps over the folder: its storage step, the own session with
    // the folder's hold, and the failure window the test gives.
    private static DesktopWindowStartup Steps(OwnLibraryFolder folder, RecordingHost host, Func<StartupFailure, Task<bool>> showFailure, bool development = false) =>
        new(host, folder.Hold, ready => folder.Open(ready), folder.Step(), showFailure, () => development);

    private static T Part<T>(Window window, string name)
        where T : Control =>
        window.GetVisualDescendants().OfType<T>().SingleOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"The window has no {typeof(T).Name} named {name}.");

    // A click on a button that is on: it takes the keyboard, as a pointer's
    // press gives it, then clicks.
    private static void Click(Button button)
    {
        Assert.IsTrue(button.IsEffectivelyEnabled, $"{button.Name} is on.");
        button.Focus(NavigationMethod.Pointer);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    // The app's lifetime as a recording stand-in: the main window is shown in
    // Light, and an end is recorded, not made.
    private sealed class RecordingHost : IWindowStartupHost
    {
        public Window? Shown { get; private set; }

        public int? ExitCode { get; private set; }

        public void ShowMainWindow(Window window)
        {
            window.RequestedThemeVariant = ThemeVariant.Light;
            Shown = window;
            window.Show();
        }

        public void Shutdown(int exitCode) => ExitCode = exitCode;
    }

    // The failure window's recovery as a stand-in that mends the library:
    // Use the Previous Save writes the whole library back over the damaged
    // file, as today's recovery puts manuscripts.bak in its place.
    private sealed class MendingRecovery(string libraryFile, byte[] whole) : IStartupRecovery
    {
        public int Uses { get; private set; }

        public bool PreviousSaveIsValid() => true;

        public bool LibraryIsFromANewerPaperRoute() => false;

        public string UsePreviousSave()
        {
            Uses++;
            File.WriteAllBytes(libraryFile, whole);
            return string.Empty;
        }

        public BackupInspection InspectBackup(string backupZipPath) => throw new AssertFailedException("No backup was chosen.");

        public RestoreResult RestoreFromBackup(string backupZipPath) => throw new AssertFailedException("No backup was chosen.");
    }
}
