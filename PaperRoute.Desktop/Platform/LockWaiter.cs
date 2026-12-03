using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PaperRoute.Desktop.Platform;

// A blocking wait for the Unix form's lock file (start-up design 2.6; build
// 6, L1), for a restart's replacement. .NET opens a file for FileShare.None
// with flock(LOCK_EX | LOCK_NB), which only tries, and takes a shared lock
// for the other shares, which fails while the old copy holds the file; so the
// file is opened here by open(2) read-only, which takes no lock, and a thread
// of its own blocks in flock(2) with LOCK_EX until the kernel gives it the
// lock, as the old copy's lock ends (with its process at the latest). Only
// the non-variadic forms are called: open with two arguments (no O_CREAT, so
// no mode is passed), flock and close, as the K2 rule for native calls asks.
// A waiter that is abandoned before it has the lock closes its file as soon
// as it gets it; one abandoned after closes it at once.
internal sealed class LockWaiter
{
    // open(2) and flock(2) values, the same on Linux (x64, arm64) and macOS
    // but for O_CLOEXEC, which keeps the file from programs this one starts.
    private const int ReadOnly = 0;
    private const int LinuxCloseOnExec = 0x80000;
    private const int MacCloseOnExec = 0x1000000;
    private const int LockExclusive = 2;
    private const int Interrupted = 4;

    private readonly object _gate = new();
    private readonly ManualResetEventSlim _done = new();
    private readonly int _file;
    private bool _locked;
    private bool _abandoned;
    private bool _taken;
    private bool _closed;

    private LockWaiter(int file) => _file = file;

    // True once flock failed for a reason other than an interruption; the
    // file is closed then, and the next try starts a new waiter.
    public bool Failed { get; private set; }

    // A waiter for the lock file at lockPath, its thread started, or null when
    // the file cannot be opened (it is not there: nobody holds the library).
    public static LockWaiter? Start(string lockPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lockPath);
        int file = OperatingSystem.IsMacOS()
            ? MacCalls.Open(lockPath, ReadOnly | MacCloseOnExec)
            : LinuxCalls.Open(lockPath, ReadOnly | LinuxCloseOnExec);
        if (file < 0)
        {
            return null;
        }

        var waiter = new LockWaiter(file);
        new Thread(waiter.Run) { IsBackground = true, Name = "PaperRoute waits for its library" }.Start();
        return waiter;
    }

    // True, with the lock file holding the lock, once the waiter has it,
    // within the limit; the caller then owns the file.
    public bool Wait(TimeSpan limit, [NotNullWhen(true)] out FileStream? lockFile)
    {
        lockFile = null;
        if (!_done.Wait(limit))
        {
            return false;
        }

        lock (_gate)
        {
            if (!_locked || _taken || _abandoned)
            {
                return false;
            }

            _taken = true;
            lockFile = new FileStream(new SafeFileHandle(_file, ownsHandle: true), FileAccess.Read);
            return true;
        }
    }

    // This copy stops waiting: the lock, once got, is let go at once.
    public void Abandon()
    {
        lock (_gate)
        {
            _abandoned = true;
            if (_locked && !_taken)
            {
                CloseFile();
            }
        }
    }

    private void Run()
    {
        int result;
        do
        {
            result = OperatingSystem.IsMacOS() ? MacCalls.Flock(_file, LockExclusive) : LinuxCalls.Flock(_file, LockExclusive);
        }
        while (result != 0 && Marshal.GetLastPInvokeError() == Interrupted);

        lock (_gate)
        {
            if (result != 0)
            {
                Failed = true;
                CloseFile();
            }
            else if (_abandoned)
            {
                CloseFile();
            }
            else
            {
                _locked = true;
            }
        }

        _done.Set();
    }

    private void CloseFile()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        _ = OperatingSystem.IsMacOS() ? MacCalls.Close(_file) : LinuxCalls.Close(_file);
    }

    private static class LinuxCalls
    {
        [DllImport("libc.so.6", EntryPoint = "open", SetLastError = true)]
        public static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

        [DllImport("libc.so.6", EntryPoint = "flock", SetLastError = true)]
        public static extern int Flock(int file, int operation);

        [DllImport("libc.so.6", EntryPoint = "close", SetLastError = true)]
        public static extern int Close(int file);
    }

    private static class MacCalls
    {
        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "open", SetLastError = true)]
        public static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "flock", SetLastError = true)]
        public static extern int Flock(int file, int operation);

        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "close", SetLastError = true)]
        public static extern int Close(int file);
    }
}
