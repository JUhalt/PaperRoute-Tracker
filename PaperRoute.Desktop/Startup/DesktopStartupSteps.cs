using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using ManuscriptPipeline;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Platform;
using PaperRoute.Desktop.Startup.OwnLibrary;
using PaperRoute.Desktop.Updates;
using PaperRoute.ViewModels.Measurement;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Startup;

// Start-up's real steps 1 to 7 (start-up design 2.4, build 6 I3), which
// StartupSequence calls in today's order after Velopack in Program.Main. It
// names no Friend item of the core: what needs the core's friend grant is in
// the view models (SessionStart). A person's start goes on inside the app,
// which runs steps 8 to 13 (WindowStartup, DesktopWindowStartup; W1a).
//
// The trial's modes run as before (d1 1.3 Modes). With none, the app opens
// the person's own library, which it saves since 1.1.0-preview.1 lifted its
// guard (OwnLibraryGuard); "--example" opens the example, in a session of its own;
// with "--snapshot-from <folder>" a read-only copy of the library in that folder
// (step 11b), refused before anything is read when the folder is, or lies
// inside, one of the real profile's storage folders.
// "--where-check" opens no window and starts nothing: it prints where a plain
// start keeps its files and exits 0 (WhereCheck).
// "--self-check" opens no window: it prints what step 0's OpenSSL probe
// answered, loads the session, checks where storage went, ends the session
// and exits 0 or 1.
// "--measure <file>.json" (d1 7.3) opens a real window, times the rows of d1
// 6.3 on the library, writes them as JSON and exits 0, or 1 if a row could
// not be measured. With "--after-idle <side>" the run is one side of a
// with-and-without comparison of idle preparation (IdleSides): it drives the
// preparation, waits, and times the first switch as
// first-switch-published-after-idle.
// "--platform-check <file>.json" (step 15) opens a real window on the example,
// tries the system's file dialog, its launcher and a restart once each,
// writes each outcome as JSON and exits 0, or 1 if the check itself broke.
// "--start-check <file>.json" with "--test-root <folder>" or "--example" is
// the start-up design's check mode (2.4b), with no window of its own: the
// steps to the hold, then the action. "--action hold" holds (StartCheck.Hold);
// "restart" hands the hold to a replacement (HandOver); "example" and
// "example-window" open the example as a second copy, the last in a real
// window. "--window-check <file>.json" with "--example" opens the example's
// real window, records it at first render and closes (WindowCheckRun). A
// file named after any of the four modes is refused before anything is
// opened unless its path is full, ends in .json and lies in an existing
// folder outside the real profile's storage folders.
public sealed class DesktopStartupSteps : IStartupSteps
{
    private readonly ISingleInstance _instances;
    private readonly Func<ISecretProtector> _secrets;
    private readonly Action<string> _noWindowMessage;
    private readonly Func<OpenSslAnswer> _openSsl;

    private string[] _args = [];
    private TrialOptions? _options;
    private ILibrarySession? _session;
    private IInstanceHold? _hold;
    private DiskLibrarySession? _ownSession;

    // The real forms: this system's single instance, the protector
    // DesktopPlatform registered, this system's no-window message and the
    // OpenSSL probe for this process.
    public DesktopStartupSteps()
        : this(SingleInstanceForms.ForThisSystem(), () => PlatformServices.Secrets, NoWindowMessages.ForThisSystem(), OpenSslProbe.ForThisProcess)
    {
    }

    // For tests: the single instance, the registered protector and the
    // no-window message given, with the OpenSSL probe for this process.
    public DesktopStartupSteps(ISingleInstance instances, Func<ISecretProtector> secrets, Action<string> noWindowMessage)
        : this(instances, secrets, noWindowMessage, OpenSslProbe.ForThisProcess)
    {
    }

    // For tests: every part given, the OpenSSL probe too.
    public DesktopStartupSteps(ISingleInstance instances, Func<ISecretProtector> secrets, Action<string> noWindowMessage, Func<OpenSslAnswer> openSsl)
    {
        _instances = instances ?? throw new ArgumentNullException(nameof(instances));
        _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        _noWindowMessage = noWindowMessage ?? throw new ArgumentNullException(nameof(noWindowMessage));
        _openSsl = openSsl ?? throw new ArgumentNullException(nameof(openSsl));
    }

    // The OpenSSL probe these steps ask at step 0.
    public Func<OpenSslAnswer> OpenSslQuestion => _openSsl;

    // What step 0's probe answered; null before it ran or when it failed.
    public OpenSslAnswer? OpenSsl { get; private set; }

    // Step 6 makes a SIGTERM end the start check's hold on Linux and macOS;
    // Windows sends programs no SIGTERM, and the check holds as before there.
    public static bool StopsTheHoldOnSigterm => !OperatingSystem.IsWindows();

    // 0 "openssl": the probe these steps were given, in a real start the
    // probe for this process (OpenSslProbe), which asks only on Linux and
    // never stops a start when it cannot answer. There is no switch that
    // skips it or answers for it. The self-check prints its answer.
    public bool LacksOpenSsl()
    {
        OpenSsl = null;
        return OpenSslProbe.Lacks(() => OpenSsl = _openSsl());
    }

    // 1 "options": the command line, then the files and folders it names,
    // each refused with exit code 2 before anything is opened. Reading the
    // command line calls nothing in the core; the refusals read folder names
    // only, and resolve no storage root.
    public StartupMode? ReadOptions(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (!TrialOptions.TryParse(args, out TrialOptions? options, out string? error))
        {
            return Refuse(error);
        }

        if (options.MeasureFile is { } measureFile && BoardMeasurementReport.RefusalFor(measureFile) is { } measureRefusal)
        {
            return Refuse(measureRefusal);
        }

        if (options.PlatformCheckFile is { } checkFile && PlatformCheckReport.RefusalFor(checkFile) is { } checkRefusal)
        {
            return Refuse(checkRefusal);
        }

        if (StartCheck.RecordFileOf(options) is { } recordFile && StartCheck.RefusalFor(recordFile) is { } recordRefusal)
        {
            return Refuse(recordRefusal);
        }

        if (options.TestRoot is { } testRoot && TestRoot.RefusalFor(testRoot) is { } rootRefusal)
        {
            return Refuse(rootRefusal);
        }

        if (options.SnapshotFrom is { } folder && ReadOnlySnapshot.RefusalFor(folder) is { } snapshotRefusal)
        {
            return Refuse(snapshotRefusal);
        }

        if (options.WindowCheckFile is { } windowFile && WindowCheck.RefusalFor(windowFile) is { } windowRefusal)
        {
            return Refuse(windowRefusal);
        }

        if (UpdateCheckRules.RefusalFor(options) is { } updateRefusal)
        {
            return Refuse(updateRefusal);
        }

        // == The recovery check (#421, build 6, LOADFAIL) ==
        if (RecoveryCheck.RecordFileOf(options) is { } recoveryFile && RecoveryCheck.RefusalFor(recoveryFile) is { } recoveryRefusal)
        {
            return Refuse(recoveryRefusal);
        }

        _args = [.. args];
        _options = options;
        return ModeOf(options);
    }

    // A check mode runs a fixed task with no person and exits with a code
    // (StartupMode): the trial's three, which stay (the design's defaults,
    // section 1), the start check, the window check and both copies of the update check. So a second copy in any of them exits 3, never 0,
    // which a caller such as the platform check would read as a pass.
    // A plain start, "--example" and "--snapshot-from" are a person's.
    public static StartupMode ModeOf(TrialOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.SelfCheck || options.MeasureFile is not null || options.PlatformCheckFile is not null || options.StartCheckFile is not null ||
            options.WindowCheckFile is not null || options.UpdateCheck || options.UpdateCheckAfter || options.WhereCheck ||
            options.RecoveryCheckFile is not null
            ? StartupMode.Check
            : StartupMode.Person;
    }

    // 1b "answer": "--where-check" prints where a plain start keeps its
    // files, through this class's own data-root step, and starts nothing
    // (WhereCheck); every other start goes on.
    public int? AnswerWithoutStarting() => Options.WhereCheck ? WhereCheck.Run(FindDataRoot, Console.Out) : null;

    // 2 "platform".
    public void RegisterPlatform() => DesktopPlatform.Register();

    // 3 "session".
    public void BeginSession() => _session = SessionStart.Begin(Options);

    // 4 "data-root". The start check's no-home action fails here as the core
    // does when the system names no home folder (StorageEnvironment.UserFolder),
    // before asking the core, so a test sees the no-window message.
    public string FindDataRoot() => Options.Action == StartCheckAction.NoHome
        ? throw new InvalidOperationException("The user's LocalApplicationData folder could not be located.")
        : StorageMigrationService.CurrentDataRoot();

    // 5 "error-reports": a report in the data root's logs folder for a crash
    // anywhere in the process and for a faulted task nobody awaited
    // (Program.vb:56-62). In this build the root is the example's session or
    // a test root, inside the temporary folder.
    //
    // == Unexpected errors: the report, and SIGTERM as a shutdown (#421, build 6, ERRORS): this method ==
    public void HookErrorReports()
    {
        var reports = new ErrorReportService(VersionText);
        AppDomain.CurrentDomain.UnhandledException += reports.OnUnhandledException;
        TaskScheduler.UnobservedTaskException += reports.OnUnobservedTaskException;

        // From here a SIGTERM on Linux and macOS closes a person's window as a
        // shutdown once it shows (Errors.ShutdownSignals); before it shows, and
        // in every check mode, the process ends as before.
        Errors.ShutdownSignals.ListenForThisProcess();
    }

    // 6 "single-instance". Null when another copy holds the library. An
    // exception while the hold is taken goes on to the sequence, which
    // treats it as any failed step: its catch ends the session and throws
    // the error on, and Main, which may not catch it, leaves it unhandled,
    // so the report hooked at step 5 records it and the runtime ends the
    // process (StartupSequence.Run says where E1's handling goes). It is
    // never read as another copy holding the library, so a start never
    // exits as a second copy without a word. Only after a hold is taken may
    // the keyring's protector make a master key (design 2.7).
    //
    // A copy started with "--restarted-by" replaces one that still holds the
    // library (a restart, design 2.6; build 6, L1): it waits here for that
    // copy's hold (HandOver.WaitForHold, on Clock), so the sequence itself
    // does not change. After 30 s it gives up, and the sequence asks the old
    // copy to come forward and ends this one as a second copy.
    public IDisposable? TryHold(string dataRoot)
    {
        IInstanceHold? hold = _options?.RestartedBy is not { } replaced
            ? _instances.TryHold(dataRoot)
            : HandOver.WaitForHold(_instances, dataRoot, Clock, replaced);
        if (hold is null)
        {
            return null;
        }

        try
        {
            if (_secrets() is KeyringSecretProtector keyring)
            {
                keyring.AllowMasterKeyCreation();
            }
        }
        catch
        {
            hold.Dispose();
            throw;
        }

        _hold = hold;
        return hold;
    }

    // The clock a restarted copy's wait for the hold runs on: the system's,
    // or a test's.
    public TimeProvider Clock { get; init; } = TimeProvider.System;

    // 6 "ask-to-come-forward".
    public bool AskToComeForward(string dataRoot, TimeSpan limit) => _instances.AskToComeForward(dataRoot, limit);

    // 7 "avalonia": the trial's mode, or the start check's action.
    public int RunApp()
    {
        TrialOptions options = Options;
        if (options.StartCheckFile is { } record)
        {
            return RunTheStartCheck(options, record);
        }

        // The update check (release design 2.7; build 22, U1): "--update-check"
        // with "--test-root", "--feed", "--record" and "--track", and
        // "--update-check-after", the copy Velopack starts after the update
        // with the same four. Like the start check it needs a test root, so
        // step 3 began no library session, and it opens no window: an
        // installed copy checks the feed folder (VelopackUpdates, which never
        // reaches the network), downloads, writes its record and hands the
        // update to Velopack's updater (UpdateCheckRun), which starts the new
        // version in the same test root; a copy Velopack did not install
        // writes so and exits 2.
        if (options.UpdateCheck || options.UpdateCheckAfter)
        {
            return UpdateCheckRun.Run(options, VelopackUpdates.FromFolder(options.Feed!, options.Track!.Value), Console.Out);
        }

        // == The recovery check (#421, build 6, LOADFAIL) ==
        // "--recovery-check" with "--test-root": like the start check it
        // began no library session at step 3. Its first copy makes a library
        // in the test root, damages it and opens the real window on it, where
        // the recovery panel restores a backup and restarts; the restarted
        // copy reads the restored library with no window (RecoveryCheckRun).
        if (options.RecoveryCheckFile is { } recoveryRecord)
        {
            IInstanceHold recoveryHold = _hold ?? throw new InvalidOperationException("The recovery check holds no library.");
            return MidSession.RecoveryCheckRun.Run(options, recoveryRecord, recoveryHold, _instances, _args);
        }

        // == The update offer's source for a person's start (#435, build 20, UPDATENOTICE) ==

        if (SessionStart.OpensTheOwnLibrary(options) || (options.Example && ModeOf(options) == StartupMode.Person))
        {
            // A person's start, the own library or the example (build 6
            // W1a): the app runs start-up's window steps 8 to 13 with this
            // copy's hold, and opens the own library only once the storage
            // step has passed.
            IInstanceHold hold = _hold ?? throw new InvalidOperationException("A person's start holds no library.");
            App? app = null;
            int code = Program.Configure(AppBuilder.Configure(() => app = new App(new PersonStart(_session, hold)))).StartWithClassicDesktopLifetime(_args);
            _ownSession = app?.PersonWindowSteps?.Session is DiskLibrarySession { Kind: LibraryKind.Own } own ? own : null;
            return code;
        }

        ILibrarySession session = _session ?? throw new InvalidOperationException("Start-up began no library session.");
        if (options.SelfCheck)
        {
            Console.Out.WriteLine(OpenSslProbe.Describe(OpenSsl, OpenSslProbe.BundledRuntime()));
            return TrialStartup.RunSelfCheck(session, Console.Out);
        }

        if (options.WindowCheckFile is { } windowFile)
        {
            return Program.Configure(AppBuilder.Configure(() => new App(session)))
                .AfterSetup(_ => WindowCheckRun.Arm(session, windowFile))
                .StartWithClassicDesktopLifetime(_args);
        }

        if (options.MeasureFile is { } file)
        {
            string daySource = options.Today is null ? "the computer's date" : TrialOptions.TodayArgument;
            return Program.Configure(AppBuilder.Configure(() => new App(session, file, daySource, options.AfterIdle))).StartWithClassicDesktopLifetime(_args);
        }

        if (options.PlatformCheckFile is { } platformFile)
        {
            return Program.Configure(AppBuilder.Configure(() => new App(session, platformFile, platformCheck: true, options.SkipFileDialog))).StartWithClassicDesktopLifetime(_args);
        }

        return Program.Configure(AppBuilder.Configure(() => new App(session))).StartWithClassicDesktopLifetime(_args);
    }

    // The end, "end-session": the person's own library too, once the app
    // has opened it.
    public void EndSession()
    {
        SessionStart.EndLibrary(_ownSession);
        _ownSession = null;
        SessionStart.End(_session);
    }

    // "no-window-message".
    public void NoWindowMessage(string text) => _noWindowMessage(text);

    private TrialOptions Options => _options ?? throw new InvalidOperationException("The options step has not run.");

    // The start check's action, once step 6 has taken the hold (design 2.4b):
    // hold, or for the restarted copy of a restart hold as its replacement;
    // hand the hold over; or open the example as a second copy, with the
    // Online services choices of this start.
    private int RunTheStartCheck(TrialOptions options, string record)
    {
        IInstanceHold hold = _hold ?? throw new InvalidOperationException("The start check holds no library.");
        PrivacyScrubber scrubber = PrivacyScrubber.ForThisProcess(programFile: null);
        switch (options.Action)
        {
            case StartCheckAction.Restart when options.RestartedBy is { } replaced:
                return HoldForTheStartCheck(hold, StartCheck.ReplacementRecordFor(record), StartCheckAction.Restart, replaced);
            case StartCheckAction.Restart:
                return StartCheck.Restart(hold, record, new HandOver(ProcessRelauncher.ForThisProcess(), _instances, hold.DataRoot), _args, Console.Out, scrubber);
            case StartCheckAction.Example:
            case StartCheckAction.ExampleWindow:
                string? windowRecord = options.Action == StartCheckAction.ExampleWindow ? StartCheck.WindowRecordFor(record) : null;
                return StartCheck.OpenExample(hold, record, ProcessRelauncher.ForThisProcess(), SessionStart.OnlineSettingsFrom(options), windowRecord,
                    StartCheck.ExampleLimit, Console.Out, scrubber);
            default:
                return HoldForTheStartCheck(hold, record, StartCheckAction.Hold, restartedBy: null);
        }
    }

    private static int HoldForTheStartCheck(IInstanceHold hold, string record, StartCheckAction action, int? restartedBy)
    {
        using var stop = new CancellationTokenSource();
        using PosixSignalRegistration? sigterm = StopsTheHoldOnSigterm
            ? PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
            {
                // Handled: the check ends its hold and writes its record.
                context.Cancel = true;
                try
                {
                    stop.Cancel();
                }
                catch (ObjectDisposedException)
                {
                    // The check has already ended.
                }
            })
            : null;
        return StartCheck.Hold(hold, record, StartCheck.HoldLimit, stop.Token, Console.Out, PrivacyScrubber.ForThisProcess(programFile: null), action, restartedBy);
    }

    private static StartupMode? Refuse(string message)
    {
        Console.Error.WriteLine(message);
        return null;
    }

    // The app's version for the reports' "Version:" line, without the
    // "+commit" metadata, as UpdateService.CurrentVersionText gives it.
    private static string VersionText()
    {
        string? version = typeof(DesktopStartupSteps).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(version))
        {
            return "unknown";
        }

        int plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? version : version[..plus];
    }
}
