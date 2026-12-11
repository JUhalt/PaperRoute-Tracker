namespace PaperRoute.ViewModels.Startup;

// The order of start-up as one class (start-up design 2.4, build 6 Q1): the
// order of today's Program.vb:31-90, kept and tested. Program.Main runs
// Velopack first and then returns Run(args, steps) over the real steps,
// DesktopStartupSteps (build 6, G1 and I3).
//
// The order, by record name (IStartupSteps):
//   openssl, options, then for a mode that only answers (--where-check) its
//   answer and the end, else platform, session, data-root, error-reports, single-instance,
//   then avalonia for the copy that holds the library, or
//   ask-to-come-forward for a second copy, and at the end the hold's release
//   and end-session.
// A Linux system with no OpenSSL library the runtime can use stops first,
// with the no-window message and exit code 4; like a missing home folder it
// is not a kind of the start-up failure window (build 6 F2), which offers to
// recover a library, and no library has been read yet. A copy started again
// (a restart, build 6 L1) is a new process and passes this step again.
// A refused command line stops
// after options with exit code 2. A data root
// that cannot be found, or that is not a fully qualified path, stops with
// the no-window message and exit code 1. A
// second copy stops before any storage step and before the app starts.
public static class StartupSequence
{
    // A command line PaperRoute will not run; nothing was opened (the
    // trial's rule, PlatformCheck.MeaningOfExitCode).
    public const int RefusedExitCode = 2;

    // No data root: the system names no home folder (target map:377).
    public const int NoHomeFolderExitCode = 1;

    // A second copy started by a person exits silently, as today
    // (Program.vb:69-72), whether or not the first copy came forward. Unlike
    // today, which returns before its Try/Finally, it ends the session it
    // began first, so a second copy started with --example leaves no
    // example folder behind (start-up design 2.4, step 6).
    public const int SecondCopyExitCode = 0;

    // A second copy in a check mode: "another copy holds this library and
    // was asked to come forward".
    public const int SecondCopyInACheckModeExitCode = 3;

    // No OpenSSL library that the runtime can use, on Linux (issue #509): in
    // every mode, before anything else, so that the runtime does not end the
    // process later with exit code 134 and its own one line.
    public const int NoOpenSslExitCode = 4;

    // How long a second copy waits to reach the copy that holds the library.
    public static readonly TimeSpan ComeForwardLimit = TimeSpan.FromSeconds(2);

    // Before any window can exist and before error reports are hooked, so
    // this message is the only word the person gets. Today the process
    // crashes with none (start-up design N4).
    public const string NoHomeFolderMessage =
        "PaperRoute could not find your home folder, so it cannot open your library.";

    // What a Linux system with no usable OpenSSL library is told, before any
    // window can exist (issue #509). What is missing is any OpenSSL library
    // the runtime can load. The bundled runtime, 10.0.15, takes OpenSSL 3
    // and OpenSSL 4 alike (and older versions; OpenSslProbe), so the
    // sentence says that none is there and names both current versions by
    // their files (TheMessageNamesOnlyLibrariesTheBundledRuntimeTries), so
    // that a system that offers OpenSSL 4, as Ubuntu 26.10 does, is not sent
    // to OpenSSL 3. Per system it names the package that system offers, and
    // only packages whose release was seen: on the distributions' own
    // package pages, read on 2026-11-28, packages.ubuntu.com (libssl3t64
    // 3.0.13 in 24.04 and 3.5.5 in 26.04), packages.debian.org (libssl3t64
    // in trixie, which is Debian 13, in forky and in sid) and
    // packages.fedoraproject.org (openssl-libs: OpenSSL 3.5.9 in Fedora 43
    // and 44, OpenSSL 4.0.3 in Fedora 45); and libssl4 4.0.3, which holds
    // libssl.so.4, installed in the ubuntu:26.10 image of the job "New app
    // where only OpenSSL 4 is installed (Ubuntu 26.10)" (issue #509).
    public const string NoOpenSslMessage =
        "PaperRoute cannot start: this computer has no OpenSSL library that PaperRoute can use. " +
        "Install the OpenSSL 3 or OpenSSL 4 library (libssl.so.3 or libssl.so.4), then start PaperRoute again: " +
        "the package is libssl4 on Ubuntu 26.10, libssl3t64 on Ubuntu 24.04 and 26.04 and on Debian 13 and newer, " +
        "and openssl-libs on Fedora 43, 44 and 45.";

    // Runs start-up and returns the process's exit code. The hold is
    // released on the thread that calls Run (the mutex must be released on
    // the thread that took it, SingleInstanceService.vb:105-107), and then
    // the session is ended, whatever happened after the session step began.
    //
    // A step that throws: its error is caught here, the hold released and
    // the session ended, and then it goes on with "throw;". The catch is what
    // makes that cleanup real. Main has nothing around this call (its source
    // test), so in a real process the error is unhandled, and the runtime
    // ends the process once it finds no handler, before any finally block
    // has run. A finally alone would release nothing and leave the example's
    // folder in the temporary folder, as only a caller that catches, a test,
    // would not see. After the cleanup the error goes on unhandled: the
    // report hooked at step 5 writes it, into the logs folder that the
    // report's constructor found, which for the example lies inside its
    // ended session, so that one folder is made again for the report. E1's
    // before-Avalonia handling belongs in this catch, since Main may hold
    // nothing else: it writes the report and the no-window message before
    // the session is ended.
    public static int Run(IReadOnlyList<string> args, IStartupSteps steps)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(steps);

        // First, before anything could use cryptography: on Linux the
        // runtime ends the process at that first use when it finds no
        // OpenSSL (issue #509). Before the options too, so every mode and
        // every command line gets the same words. No window can exist yet:
        // the no-window message is standard error off Windows.
        if (steps.LacksOpenSsl())
        {
            steps.NoWindowMessage(NoOpenSslMessage);
            return NoOpenSslExitCode;
        }

        if (steps.ReadOptions(args) is not { } mode)
        {
            return RefusedExitCode;
        }

        if (steps.AnswerWithoutStarting() is { } answered)
        {
            return answered;
        }

        steps.RegisterPlatform();
        int exitCode;
        try
        {
            exitCode = FromTheSession(steps, mode);
        }
        catch
        {
            steps.EndSession();
            throw;
        }

        steps.EndSession();
        return exitCode;
    }

    // Steps 3 to 7: the session, the data root, the reports, the hold and
    // then the app, or the request to come forward. The hold is released
    // here, before Run ends the session.
    private static int FromTheSession(IStartupSteps steps, StartupMode mode)
    {
        steps.BeginSession();
        if (FindDataRoot(steps) is not { } dataRoot)
        {
            steps.NoWindowMessage(NoHomeFolderMessage);
            return NoHomeFolderExitCode;
        }

        steps.HookErrorReports();

        // A hold that throws is a failed step, not a second copy: its error
        // goes on to Run's catch, with no request to come forward and no exit
        // as a second copy.
        IDisposable? hold = steps.TryHold(dataRoot);
        if (hold is null)
        {
            // The answer does not change the exit: a first copy that cannot
            // be reached still holds the library.
            steps.AskToComeForward(dataRoot, ComeForwardLimit);
            return mode == StartupMode.Check ? SecondCopyInACheckModeExitCode : SecondCopyExitCode;
        }

        using (hold)
        {
            return steps.RunApp();
        }
    }

    // Null when the data root cannot be found. Every failure here counts:
    // no window and no logs folder exist yet, so an error that escaped would
    // end the process with no word at all. Any answer that is not a fully
    // qualified path is refused too, so no root becomes a path inside the
    // folder PaperRoute started from. On Windows the real step can give
    // such an answer without throwing: a redirected folder that is missing
    // right now answers empty (StorageEnvironment.UserFolder), and the root
    // then comes back as the bare folder name, "PaperRoute"
    // (StorageMigrationService.CurrentDataRoot).
    private static string? FindDataRoot(IStartupSteps steps)
    {
        string dataRoot;
        try
        {
            dataRoot = steps.FindDataRoot();
        }
        catch (Exception)
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(dataRoot) || !Path.IsPathFullyQualified(dataRoot) ? null : dataRoot;
    }
}
