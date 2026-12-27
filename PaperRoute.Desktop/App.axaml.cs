using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Measurement;
using PaperRoute.Desktop.Platform;
using PaperRoute.Desktop.Startup.OwnLibrary;
using PaperRoute.Desktop.Styles;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop;

// App never starts a library session or calls core storage: the previewer and
// the headless tests build it without Main, where the storage lock is set
// (d1 3.1). Main hands the session in; without one the window is empty.
public partial class App : Application
{
    private readonly ILibrarySession? _session;
    private readonly string? _measureFile;
    private readonly string _daySource = string.Empty;
    private readonly string? _afterIdle;
    private readonly string? _platformCheckFile;
    private readonly bool _skipFileDialog;

    public App()
    {
    }

    public App(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    // A person's start (start-up design 2.4 steps 8 to 13; build 6 W1a): the
    // person's own library, or the example, with this copy's hold. The app
    // runs the window steps (WindowStartup) once Avalonia is up: the storage
    // step, then the library read and its window, or "PaperRoute could not
    // start" in its place.
    public App(PersonStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        _personStart = start;
    }

    private readonly PersonStart? _personStart;

    // The window steps of a person's start, once the app has begun them:
    // start-up ends the session they opened (DesktopStartupSteps.EndSession).
    public DesktopWindowStartup? PersonWindowSteps { get; private set; }

    // "--measure" (d1 7.3): the app measures the Board in its own window,
    // writes the JSON to measureFile and shuts down with the run's exit code.
    // afterIdle is the run's side of a with-and-without comparison of idle
    // preparation ("--after-idle"), or null for today's run.
    public App(ILibrarySession session, string measureFile, string daySource, string? afterIdle = null)
        : this(session)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(measureFile);
        _measureFile = measureFile;
        _daySource = daySource ?? string.Empty;
        _afterIdle = afterIdle;
    }

    // "--platform-check" (step 15): the app opens its window on the example,
    // tries the system's file dialog, launcher and a restart once each
    // (PlatformCheckWindow), writes the JSON to platformCheckFile and shuts
    // down with the check's exit code. The bool only tells this constructor
    // from the measurement's. skipFileDialog is "--skip-file-dialog" (MC2,
    // #451): the check leaves its file dialog out.
    public App(ILibrarySession session, string platformCheckFile, bool platformCheck, bool skipFileDialog = false)
        : this(session)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(platformCheckFile);
        if (!platformCheck)
        {
            throw new ArgumentException("This constructor is for the platform check.", nameof(platformCheck));
        }

        _platformCheckFile = platformCheckFile;
        _skipFileDialog = skipFileDialog;
    }

    // The shell over a session, made on the interface thread: the Board's
    // search wait is a DispatcherTimer on that thread (d1 3.4). The Board is
    // made before the load, so the load's LibraryChanged renders it. The
    // pages are build 5's catalog (shell design 2.1), shown through the
    // shell's navigator, starting on the Board.
    public static ShellViewModel CreateShell(ILibrarySession session) =>
        CreateShell(session, PageCatalog.Standard);

    // The same over another catalog: tests hand in pages of their own, as the
    // navigator's tests do. Its Board row gives the shell's Board.
    public static ShellViewModel CreateShell(ILibrarySession session, PageCatalog catalog) =>
        CreateShell(session, catalog, KeyStyle.Pc);

    // The same in a key style (macOS design MC4b): the shell names its
    // shortcuts in that style, and its window binds that style's keys
    // (ShellKeys). The running app takes the system's style; the two
    // overloads above stay in the PC style, so every test, picture and
    // checked-in tree keeps its meaning on every system.
    public static ShellViewModel CreateShell(ILibrarySession session, PageCatalog catalog, KeyStyle style)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(catalog);
        var dispatcher = new UiThreadDispatcher(Dispatcher.UIThread);
        var board = new BoardViewModel(session, new UiThreadDebouncer(Dispatcher.UIThread), dispatcher);
        return new ShellViewModel(session, board, catalog, dispatcher, new UiThreadDebouncer(Dispatcher.UIThread), ShortcutNames.For(style), RecoveryFor(session));
    }

    // The app's one RecoveryDrafts (ShellServices.Recovery; #424, build 9,
    // DRAFTS), over the data folder of a session on disk; none for a session
    // in memory. Making it reads and writes nothing.
    public static ViewModels.Recovery.RecoveryDrafts? RecoveryFor(ILibrarySession session) =>
        session is DiskLibrarySession disk ? new ViewModels.Recovery.RecoveryDrafts(disk.DataFolder) : null;

    // The computed brushes (ThemeTokens) join Tokens.axaml's Light and Dark
    // dictionaries before any control looks them up, and the two contrast
    // dictionaries join them after (ContrastTheme, which derives its own); then
    // AppTheme, the one owner of the theme variant, takes it, at System; text
    // boxes get their placeholder at full strength (InputTemplates).
    // The application's name is the product's (#478): Avalonia names every
    // application "Avalonia Application" (Application.cs:72-74) and, after
    // this, gives the name to macOS (AvaloniaNativePlatform.cs:73-79, run by
    // AfterSetup, AvaloniaNativePlatformExtensions.cs:21-23) as the process's
    // name, which VoiceOver says when the window comes to the front. It is
    // also what a sighted person reads there: the menu bar's application menu
    // and its item "Hide PaperRoute Tracker" (AvaloniaNativeMenuExporter.cs:156).
    // On Linux it names the application to AT-SPI, which Orca reads
    // (ApplicationAtSpiNode.cs:18-19), and to the input method over D-Bus.
    // On a Mac the application menu is the app's own (Shell.AppMenu): About
    // and Settings, then macOS's items, with nothing named Avalonia.
    public override void Initialize()
    {
        Shell.HintPlacement.Install();
        Name = ProductInfo.ProductName;
        Shell.AppMenu.Give(this, OperatingSystem.IsMacOS(), () => Shell.AppMenu.ShellOf((ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow));
        AvaloniaXamlLoader.Load(this);
        if (ThemeTokens.AddDerivedToAll(Resources) == 0)
        {
            throw new InvalidOperationException("Tokens.axaml has no theme dictionaries to extend.");
        }

        ContrastTheme.Register(Resources);
        FluentBridge.Apply(Resources);
        AppTheme.Of(this);
        InputTemplates.Register();
        Shared.SpinnerNames.Register();
        Shared.HeldEnter.Register();
        LinuxScreenReader.Register();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Here and not in Initialize: the names in the tests' checked-in
            // trees are every system's.
            Shared.ChosenValue.Register();
            Shared.WindowsReader.Register();

            // A Windows contrast theme, at start and whenever it changes
            // (d1 5.2). The window's activation reads it again, for a switch
            // between two contrast themes that Avalonia might not report.
            AppTheme theme = AppTheme.Of(this);
            theme.FollowPlatform();

            // == Unexpected errors: the handler for every start of the app (#421, build 6, ERRORS); a person's start hooks it in DesktopWindowStartup.HookInterfaceErrors ==
            // The other person's start, a read-only snapshot's plain window, is
            // hooked here; the check modes are not (Errors.InterfaceErrors).
            if (_personStart is null && _session is { } plainSession && _measureFile is null && _platformCheckFile is null &&
                Errors.WindowedMessages.IsAPersonsStart([.. Environment.GetCommandLineArgs().Skip(1)]))
            {
                _ = Errors.InterfaceErrors.Hook(() => desktop.MainWindow, () => desktop.MainWindow?.DataContext as ShellViewModel, () => plainSession,
                    Errors.InterfaceErrors.CurrentDataRoot, desktop.Shutdown);
            }

            if (_personStart is { } start)
            {
                // Start-up's own failure windows must not end the app when
                // they close: the host lets the main window's close end it
                // once that window shows.
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                DesktopWindowStartup steps = DesktopWindowStartup.For(start, new ClassicDesktopHost(desktop));
                PersonWindowSteps = steps;
                steps.Theme = theme;
                steps.Prepare = (window, shell) =>
                {
                    window.Activated += (_, _) => theme.Refresh();
                    shell.Board.Relauncher = ProcessRelauncher.ForThisProcess();

                    // == What the shell is given for the update offer (#435, build 20, UPDATENOTICE) ==
                    shell.OfferUpdatesFrom(new Updates.GitHubSourceUpdates(), () => desktop.Shutdown());

                    // == What the shell is given for Restore's restart (#434, build 19, IEBACKUP) ==
                    shell.RestoreRestart = new ViewModels.ImportExport.RestoreRestart(
                        ViewModels.ImportExport.RestoreRestart.HandOverFor(start.Example is not null, ProcessRelauncher.ForThisProcess(), SingleInstanceForms.ForThisSystem(), start.Hold.DataRoot),
                        desktop.Args ?? [],
                        () => desktop.Shutdown(0));

                    // == Recovery drafts: the offers at start (#424, build 9, DRAFTS) ==
                    // The offers come after the first render (DesktopWindowStartup.OfferRecoveryDrafts);
                    // here, once the window has closed, a close that was not a shutdown ends this
                    // session's drafts (ShellViewModel.DraftsAtWindowClosed).
                    window.Closed += (_, _) => shell.DraftsAtWindowClosed();

                    // == About and Diagnostics (#435, build 20, ABOUTDIAG) ==
                    // The report's "Installed build:" line, from the updater this start has.
                    ViewModels.Settings.About.DiagnosticsFacts.InstalledBuildAnswer = () => new Updates.GitHubSourceUpdates().IsInstalled;
                };
                bool isExample = start.Example is not null;
                Dispatcher.UIThread.Post(async () => await ViewModels.Startup.OwnLibrary.WindowStartup.RunAsync(steps, isExample));
                base.OnFrameworkInitializationCompleted();
                return;
            }

            if (_session is not null && _measureFile is not null)
            {
                // The measurement makes, times and closes its own window, then
                // ends the app with its exit code.
                ILibrarySession session = _session;
                string file = _measureFile;
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Dispatcher.UIThread.Post(() => desktop.Shutdown(WindowMeasurement.Run(session, file, _daySource, _afterIdle)), DispatcherPriority.Background);
                base.OnFrameworkInitializationCompleted();
                return;
            }

            // The window's shortcuts in the system's key style: the Command
            // keys on macOS, Ctrl and Alt elsewhere (macOS design MC4b).
            ShellViewModel? shell = _session is null ? null : CreateShell(_session, PageCatalog.Standard, KeyStyles.ForThisSystem());
            if (shell is not null)
            {
                // The welcome's example link starts a second copy of this
                // program (start-up design 2.3, L1). Shells that tests make
                // through CreateShell have no relauncher, so no test starts one.
                shell.Board.Relauncher = ProcessRelauncher.ForThisProcess();
            }

            var window = new MainWindow { DataContext = shell };
            window.Activated += (_, _) => theme.Refresh();
            if (shell is not null && _platformCheckFile is not null)
            {
                // The check loads the library once the window is open, then
                // runs. Closing the window before it ends writes what was
                // learnt so far, stops a second copy still running, and
                // stops the app with 1.
                string file = _platformCheckFile;
                bool finished = false;
                bool shutDown = false;
                RelaunchTarget restart = RelaunchTarget.ForThisProcess();
                var check = new PlatformCheckWindow(
                    window,
                    shell,
                    file,
                    new AvaloniaPlatformActions(window),
                    restart,
                    PrivacyScrubber.ForThisProcess(restart.ProgramFile ?? Environment.ProcessPath),
                    Console.Out,
                    PlatformCheck.DefaultRestartLimit,
                    Environment.GetEnvironmentVariable,
                    SystemTextSettings.Read,
                    _skipFileDialog);
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                window.Closed += (_, _) =>
                {
                    if (!finished && !shutDown)
                    {
                        shutDown = true;
                        try
                        {
                            check.CloseEarly();
                            Console.Error.WriteLine("The window was closed before the platform check finished; the JSON holds what was learnt so far.");
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine("The window was closed before the platform check finished, and its JSON could not be written: " + ex.GetType().Name);
                        }

                        desktop.Shutdown(1);
                    }
                };
                window.Opened += async (_, _) =>
                {
                    int code = 1;
                    try
                    {
                        code = await check.RunAsync(beforeClose: () => finished = true);
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("The platform check broke: " + ex.GetType().Name);
                    }
                    finally
                    {
                        finished = true;
                        if (!shutDown)
                        {
                            shutDown = true;
                            desktop.Shutdown(code);
                        }
                    }
                };
            }
            else if (shell is not null)
            {
                // The window shows "Loading…" first; the load starts once it is open.
                window.Opened += (_, _) =>
                {
                    if (shell.LoadCommand.CanExecute(null))
                    {
                        shell.LoadCommand.Execute(null);
                    }
                };
            }

            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
