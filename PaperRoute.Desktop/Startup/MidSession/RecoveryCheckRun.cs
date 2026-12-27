using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using PaperRoute.Desktop.Platform;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Startup.MidSession;

// "--recovery-check <file>.json --test-root <folder>" in the running app
// (RecoveryCheck; #421, build 6, LOADFAIL). The first copy makes and damages
// its own library in the test root, opens the real main window on it as a
// plain start opens one, and lets RecoveryCheckDriver take the panel's
// Restore From Backup... and Open PaperRoute; it writes its record and ends
// with 0 once the restarted copy waits for the library, with 1 otherwise.
// The restarted copy opens no window (RecoveryCheck.RunReplacement).
internal static class RecoveryCheckRun
{
    // How often a window that is not there yet is looked for again.
    private const int WindowTries = 200;

    public static int Run(TrialOptions options, string recordPath, IInstanceHold hold, ISingleInstance instances, string[] args)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(recordPath);
        ArgumentNullException.ThrowIfNull(hold);
        ArgumentNullException.ThrowIfNull(instances);
        ArgumentNullException.ThrowIfNull(args);
        string startedFrom = RelaunchTarget.ForThisProcess().Source;
        if (options.RestartedBy is { } replaced)
        {
            return RecoveryCheck.RunReplacement(hold, RecoveryCheck.ReplacementRecordFor(recordPath), startedFrom, replaced, Console.Out);
        }

        var record = new RecoveryCheckRecord(RecoveryCheck.FirstRole, startedFrom);
        string testRoot = options.TestRoot ?? throw new InvalidOperationException("The recovery check has no test root.");
        DiskLibrarySession? session = RecoveryCheck.OpenDamagedLibrary(hold, testRoot, record);
        if (session is null)
        {
            RecoveryCheck.TryWrite(recordPath, record);
            Console.Error.WriteLine("recovery-check: " + record.Error);
            return 1;
        }

        try
        {
            // Posted first in line, so the window is given what a recovery
            // needs before its load, which starts as it opens, can end.
            return Program.Configure(AppBuilder.Configure(() => new App(session)))
                .AfterSetup(_ => Dispatcher.UIThread.Post(() => Begin(session, recordPath, record, hold, instances, args, tries: 0), DispatcherPriority.Send))
                .StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            SessionStart.EndLibrary(session);
        }
    }

    private static void Begin(DiskLibrarySession session, string recordPath, RecoveryCheckRecord record, IInstanceHold hold, ISingleInstance instances, string[] args, int tries)
    {
        var lifetime = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        if (lifetime is null)
        {
            record.Error = "The app has no desktop lifetime.";
            RecoveryCheck.TryWrite(recordPath, record);
            return;
        }

        if (lifetime.MainWindow is null && tries < WindowTries)
        {
            DispatcherTimer.RunOnce(() => Begin(session, recordPath, record, hold, instances, args, tries + 1), RecoveryCheck.Poll);
            return;
        }

        if (lifetime.MainWindow is not MainWindow window || window.DataContext is not ShellViewModel shell)
        {
            record.Error = "The app has no main window.";
            RecoveryCheck.TryWrite(recordPath, record);
            lifetime.Shutdown(1);
            return;
        }

        PrivacyScrubber scrubber = PrivacyScrubber.ForThisProcess(programFile: null);
        var driver = new RecoveryCheckDriver(window, shell, session, record, () => new StartupRecovery(),
            new HandOver(ProcessRelauncher.ForThisProcess(), instances, hold.DataRoot), args, scrubber.Scrub);
        var clock = Stopwatch.StartNew();
        DispatcherTimer? poll = null;
        poll = new DispatcherTimer(RecoveryCheck.Poll, DispatcherPriority.Background, Dispatcher.UIThread, (_, _) =>
        {
            int? code;
            try
            {
                code = driver.Step();
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                record.Error = "The check broke while it waited for " + driver.WaitingFor + ": " + ex.GetType().Name;
                code = 1;
            }

            if (code is null && clock.Elapsed > RecoveryCheck.Limit)
            {
                record.Error = $"The check did not end within {RecoveryCheck.Limit.TotalMinutes:0} minutes: it waited for {driver.WaitingFor}.";
                code = 1;
            }

            if (code is not { } ended)
            {
                return;
            }

            poll!.Stop();
            bool written = RecoveryCheck.TryWrite(recordPath, record);
            Console.Out.WriteLine(record.Passed
                ? "recovery-check: restored from the backup and handed over to the restarted copy"
                : "recovery-check: " + (record.Error ?? "not passed; the record says which part"));
            Console.Out.Flush();
            lifetime.Shutdown(written && record.Passed ? ended : 1);
        });
        poll.Start();
    }
}
