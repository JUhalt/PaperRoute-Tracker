using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Platform;
using PaperRoute.Desktop.Styles;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Reminders;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.Desktop.Startup.OwnLibrary;

// Start-up's real steps 8 to 13 (WindowStartup; start-up design 2.4; build 6
// W1a and W1b), on the interface thread, for a person's start: the person's
// own library, or the example. The storage step runs in today's loop, with
// "PaperRoute could not start" before any window. The library is then read
// before the main window shows, as today's Form1_Load reads it before the
// form is first shown (Form1.vb:187-215): a library that cannot be read shows
// that window in its place, never an empty Board, and after a recovery
// ("Open PaperRoute") it is read again in this process, which still holds it
// and has shown nothing of it, where today's restarts (EndFailedStartup). As
// today's restart does, the storage step runs again first: a recovery leaves
// the storage marker for the next start to check (StartupRecoveryService).
public sealed class DesktopWindowStartup : IWindowStartupSteps
{
    private readonly IWindowStartupHost _host;
    private readonly IInstanceHold? _hold;
    private readonly Func<StorageReady, ILibrarySession> _open;
    private readonly StorageStep _storage;
    private readonly Func<StartupFailure, Task<bool>> _showFailure;
    private readonly Func<bool> _developmentProfile;

    public DesktopWindowStartup(
        IWindowStartupHost host,
        IInstanceHold? hold,
        Func<StorageReady, ILibrarySession> open,
        StorageStep storage,
        Func<StartupFailure, Task<bool>> showFailure,
        Func<bool> developmentProfile)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _hold = hold;
        _open = open ?? throw new ArgumentNullException(nameof(open));
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        _showFailure = showFailure ?? throw new ArgumentNullException(nameof(showFailure));
        _developmentProfile = developmentProfile ?? throw new ArgumentNullException(nameof(developmentProfile));
    }

    // The real steps of a person's start: the own library, opened with this
    // copy's hold once the storage step has passed, or the example's session,
    // begun at step 3.
    public static DesktopWindowStartup For(PersonStart start, IWindowStartupHost host)
    {
        ArgumentNullException.ThrowIfNull(start);
        IInstanceHold hold = start.Hold;
        Func<StorageReady, ILibrarySession> open = start.Example is { } example
            ? _ => example
            : ready => DiskLibrarySession.OpenOwn(hold, ready, DateTime.Today);
        return new DesktopWindowStartup(host, hold, open, new StorageStep(), ShowFailureWindowAsync, StorageEnvironment.IsDevelopmentProfile)
        {
            KeyStyle = KeyStyles.ForThisSystem(),
        };
    }

    // What the window and its shell get before the window shows: the app adds
    // the theme's refresh and the example link's relauncher.
    public Action<MainWindow, ShellViewModel>? Prepare { get; set; }

    // The key style the shell names and binds its shortcuts in (macOS design
    // MC4b), as the app's other starts do: the running system's in a real
    // start (For), the PC's unless a test gives another.
    public KeyStyle KeyStyle { get; set; } = KeyStyle.Pc;

    // The app's theme, which takes the library's stored appearance before the
    // main window shows (build 6 W1b); null leaves the theme as it is.
    public AppTheme? Theme { get; set; }

    // The library read, once step 12 has opened it.
    public ILibrarySession? Session { get; private set; }

    // The shell over it, made before the first read so the read renders the Board.
    public ShellViewModel? Shell { get; private set; }

    // The main window, once shown.
    public MainWindow? Window { get; private set; }

    // == App Translocation (macOS, build 24): the system and the program's path, which a test gives ==
    // Whether this is a Mac, and where the program runs from
    // (AppTranslocation): the running system's and this process's own in a
    // real start.
    public Func<bool> IsMacOS { get; set; } = OperatingSystem.IsMacOS;

    public Func<string?> ProgramPath { get; set; } = () => Environment.ProcessPath;

    // "PaperRoute could not start" as a window of its own, with the core's
    // recovery on the default roots; true once the person put the previous
    // save or a backup in place and pressed Open PaperRoute.
    public static async Task<bool> ShowFailureWindowAsync(StartupFailure failure)
    {
        StartupFailureWindow window = StartupFailureWindow.For(failure, () => new StartupRecovery());
        window.Show();
        return await window.Answer;
    }

    public void HookInterfaceErrors()
    {
        // == Unexpected errors (#421, build 6, ERRORS; E1): Dispatcher.UIThread.UnhandledException here ==
        // A running app's start only (the classic lifetime's host): the tests'
        // recording hosts leave the interface thread's errors to the test.
        if (_host is ClassicDesktopHost)
        {
            _ = Errors.InterfaceErrors.Hook(() => Window, () => Shell, () => Session, () => _hold?.DataRoot, _host.Shutdown);
        }
    }

    public Task<StorageReady?> PrepareStorageAsync() => _storage.RunAsync(_showFailure);

    // A request that comes before the window shows finds none and is
    // dropped, as today's (Program.vb:123-124); the window then comes up in
    // front by itself.
    public void ListenForComeForward() =>
        _hold?.Listen(() => Dispatcher.UIThread.Post(BringForward));

    public async Task<bool> ShowMainWindowAsync(StorageReady ready)
    {
        ArgumentNullException.ThrowIfNull(ready);
        ILibrarySession session = _open(ready);
        Session = session;
        // The window's shortcuts in the given key style: in a real start the
        // Command keys on macOS, Ctrl and Alt elsewhere (macOS design MC4b).
        ShellViewModel shell = App.CreateShell(session, PageCatalog.Standard, KeyStyle);
        shell.DevelopmentProfile = _developmentProfile;
        Shell = shell;
        while (true)
        {
            await shell.LoadCommand.ExecuteAsync(null);
            if ((session as DiskLibrarySession)?.LoadFailure is not { } failure)
            {
                break;
            }

            if (!await _showFailure(failure))
            {
                return false;
            }

            // Today's restart after a recovery runs start-up again from the
            // storage step (Program.vb:110-115), which checks or upgrades
            // the marker the recovery left; a failure there closed without a
            // recovery ends start-up as at step 9.
            if (await _storage.RunAsync(_showFailure) is null)
            {
                return false;
            }
        }

        // The person's stored appearance, as today's start applies it before
        // the first window (ApplicationEvents.vb:15-22).
        if (Theme is { } theme)
        {
            theme.TakeStored(session.Settings?.Appearance);
        }

        var window = new MainWindow();
        LibraryWindowDressing.Apply(window, LibraryWindowIdentity.For(session.Kind, _developmentProfile));
        Prepare?.Invoke(window, shell);
        window.DataContext = shell;
        Window = window;
        _host.ShowMainWindow(window);

        // After the first render (Form1.vb:221-226): the slots run once the
        // window's first layout and frame have had their turn.
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        return true;
    }

    public void OfferRecoveryDrafts()
    {
        // == Recovery drafts: the offers after the first render (#424, build 9, DRAFTS) ==
        // The drafts an earlier session kept, as notices (ShellViewModel.OfferRecoveryDrafts).
        Shell?.OfferRecoveryDrafts();
    }

    public void WarnOfUnreadSettings()
    {
        // W2 says here that the settings could not be read.
    }

    public void ShowReminder()
    {
        // == Start-up reminder (#432, build 17, STARTREMINDER): the notice, and on Windows the system notification ==
        // When Settings' reminders at start are on and something is due, once
        // a day (StartReminder); the system notification only on Windows, as
        // 1.0.x's, taken away when the main window closes (today's
        // InstallReminderNotificationCleanup, Form1.RemindersHelp.vb:101-119).
        if (Shell is not { } shell || Window is not { } window)
        {
            return;
        }

        INotifier? notifier = IsWindows() ? Notifier(window) : null;
        if (notifier is IDisposable owned)
        {
            window.Closed += (_, _) => owned.Dispose();
        }

        Reminder = new StartReminder(shell.Services, notifier);
        _ = Reminder.ShowAtStart();
    }

    // == Start-up reminder (#432, build 17, STARTREMINDER): the system and its notifier, which a test gives ==
    // Whether this is Windows, the one system 1.0.x notified on, and the
    // system notification over the main window: the running system's and
    // the real one (DesktopPlatform.NotifierFor) in a real start.
    public Func<bool> IsWindows { get; set; } = OperatingSystem.IsWindows;

    public Func<MainWindow, INotifier?> Notifier { get; set; } = window => DesktopPlatform.NotifierFor(window, OperatingSystem.IsWindows());

    // The start's reminder, once ShowReminder has run.
    public StartReminder? Reminder { get; private set; }

    public void CheckForUpdates()
    {
        // == App Translocation (macOS, build 24): the notice before the update check ==
        // A copy that macOS runs from a hidden read-only place cannot update
        // itself: the notice strip says so once, with what to do
        // (AppTranslocation). The example's window, which never updates, says nothing.
        if (Shell is { } shell)
        {
            _ = AppTranslocation.ShowIfTranslocated(shell, IsMacOS(), ProgramPath());
        }

        // == The automatic update check after start (#435, build 20, UPDATENOTICE) ==
        // Once the main window has rendered (Form1.vb:4949-4955: 1.5 s after
        // start); the offer itself keeps today's rules (CheckAtStartAsync).
        if (Shell?.Updates is { } updates)
        {
            DispatcherTimer.RunOnce(() => _ = updates.CheckAtStartAsync(), TimeSpan.FromMilliseconds(1500));
        }
    }

    public void EndStartup(int exitCode) => _host.Shutdown(exitCode);

    // The main window, brought forward for a second copy or the Dock's Reopen.
    public void BringForward()
    {
        if (Window is { } window)
        {
            LibraryWindowDressing.BringForward(window);
        }
    }
}

// What a person's start runs over (DesktopStartupSteps, step 7): the
// example's session begun at step 3, or none for the person's own library,
// and this copy's hold, taken at step 6.
public sealed record PersonStart(ILibrarySession? Example, IInstanceHold Hold);

// The app's lifetime, as start-up's window steps use it.
public interface IWindowStartupHost
{
    // Shows the main window, and from then on the app ends when its last
    // window closes.
    void ShowMainWindow(Window window);

    void Shutdown(int exitCode);
}

// The classic desktop lifetime: start-up runs with ShutdownMode
// OnExplicitShutdown, so the failure window's close does not end the app,
// and switches back to the trial's default once the main window shows, so
// that closing it ends the process (start-up design 2.4, step 7).
public sealed class ClassicDesktopHost(IClassicDesktopStyleApplicationLifetime desktop) : IWindowStartupHost
{
    public void ShowMainWindow(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        desktop.MainWindow = window;
        window.Show();
        desktop.ShutdownMode = ShutdownMode.OnLastWindowClose;
    }

    public void Shutdown(int exitCode) => desktop.Shutdown(exitCode);
}
