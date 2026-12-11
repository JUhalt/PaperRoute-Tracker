using System.Runtime.InteropServices;

namespace PaperRoute.Desktop.Errors;

// SIGTERM on Linux and macOS closes PaperRoute as a shutdown (start-up design
// 2.3, "Shutdown signals"; build 6 E1): systemd sends it at log-out, and a
// process manager or "kill" sends it to end a program. Without a handler
// .NET ends the process at once, and the window's close step never runs.
// Start-up's step 5 listens for it (ListenForThisProcess). Once a person's
// window shows, the app gives what closes it (CloseWith): its close step as
// at the operating system's shutdown, which waits for running library work
// and asks nothing, then the page's recovery draft, then the end. The ending
// is held while that runs, up to Limit; a signal before the window shows, or
// after it closed, ends the process as before. Windows sends programs no
// SIGTERM, and nothing is registered there.
public static class ShutdownSignals
{
    // How long the ending is held while the close runs (design 2.3).
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    // The exit code when the close has not ended the process by then: a
    // SIGTERM's own (128 + 15).
    public const int ExitCodeAfterLimit = 143;

    // The line a SIGTERM's close writes to standard error, in the main
    // window's form for a session end (MainWindow.ShutdownLine).
    public const string ClosedLine = "PaperRoute closed for the system's session end (SIGTERM).";

    private static readonly Lock s_gate = new();
    private static PosixSignalRegistration? s_registration;
    private static Func<bool>? s_close;

    // Linux and macOS; never Windows.
    public static bool ListensHere => !OperatingSystem.IsWindows();

    // Start-up's step 5: from now on a SIGTERM asks the app given to
    // CloseWith, if there is one. Once per process.
    public static void ListenForThisProcess()
    {
        if (!ListensHere)
        {
            return;
        }

        lock (s_gate)
        {
            s_registration ??= Listen(TakesTheClose);
        }
    }

    // A registration that asks close on each SIGTERM: when close answers
    // true (it has taken the close on), the default ending is held;
    // otherwise the process ends as it would have. A close that throws
    // answers false.
    public static PosixSignalRegistration Listen(Func<bool> close)
    {
        ArgumentNullException.ThrowIfNull(close);
        return PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
        {
            if (Answer(close))
            {
                context.Cancel = true;
            }
        });
    }

    // What a SIGTERM closes from now on, until the result is disposed: a
    // function that takes the close on (posting it to the interface thread)
    // and answers true, or answers false when there is nothing to close.
    public static IDisposable CloseWith(Func<bool> close)
    {
        ArgumentNullException.ThrowIfNull(close);
        lock (s_gate)
        {
            s_close = close;
        }

        return new Withdrawal(close);
    }

    // After the limit, a process still running ends with the SIGTERM's code.
    public static void EndAfterLimit(Action<int> exit)
    {
        ArgumentNullException.ThrowIfNull(exit);
        _ = Task.Delay(Limit).ContinueWith(_ => exit(ExitCodeAfterLimit), TaskScheduler.Default);
    }

    // What a SIGTERM asks: true when the app given to CloseWith has taken
    // the close on, so the ending is held; false when there is none, or it
    // answered false or threw.
    public static bool TakesTheClose()
    {
        Func<bool>? close;
        lock (s_gate)
        {
            close = s_close;
        }

        return close is not null && Answer(close);
    }

    private static bool Answer(Func<bool> close)
    {
        try
        {
            return close();
        }
        catch (Exception)
        {
            return false;
        }
    }

    private sealed class Withdrawal(Func<bool> close) : IDisposable
    {
        public void Dispose()
        {
            lock (s_gate)
            {
                if (ReferenceEquals(s_close, close))
                {
                    s_close = null;
                }
            }
        }
    }
}
