using System.Runtime.Versioning;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Platform;

namespace PaperRoute.Desktop.Platform;

// Single instance on Windows (start-up design 2.3, pull request I1): today's
// SingleInstanceService, unchanged, upper-cased key included. The key and
// the object names are PaperRoute 1.0.x's (SingleInstanceKeyPinTest), so 1.0.x
// and the new app refuse to open one library twice. Windows paths ignore
// case, so the upper-cased key is the case-correct rule here.
[SupportedOSPlatform("windows")]
public sealed class WindowsSingleInstance : ISingleInstance
{
    // The mutexes a replacement keeps open while it waits, by key.
    private readonly Dictionary<string, Mutex> _waiting = new(StringComparer.Ordinal);

    public IInstanceHold? TryHold(string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        SingleInstanceService? service = SingleInstanceService.TryStart(SingleInstanceService.KeyFor(dataRoot));
        return service is null ? null : new Hold(dataRoot, service);
    }

    // The signal is a named event, set at once: the limit is not needed here.
    public bool AskToComeForward(string dataRoot, TimeSpan limit)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        return SingleInstanceService.SignalExisting(SingleInstanceService.KeyFor(dataRoot));
    }

    // A restart's replacement (start-up design 2.6; build 6, L1) waits on the
    // mutex itself. It keeps the mutex open from its first wait until it holds
    // it or stops waiting, so the named object never ends while it waits: a
    // third copy's SingleInstanceService.TryStart (1.0.x's, too) then finds it
    // and is refused, and when the old copy releases it, Windows gives it to
    // this waiter at once (or, when the old copy ended without releasing it,
    // as an abandoned mutex, which this copy then owns). So there is no moment
    // in which another copy could take the library. The wait runs on the
    // calling thread, which then owns the mutex, as the hold's release needs.
    public IInstanceHold? WaitToHold(string dataRoot, TimeSpan limit)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        string key = SingleInstanceService.KeyFor(dataRoot);
        Mutex mutex;
        lock (_waiting)
        {
            if (!_waiting.TryGetValue(key, out Mutex? open))
            {
                open = new Mutex(initiallyOwned: false, InstanceName(key), out _);
                _waiting.Add(key, open);
            }

            mutex = open;
        }

        bool owned;
        try
        {
            owned = mutex.WaitOne(limit);
        }
        catch (AbandonedMutexException)
        {
            owned = true;
        }

        if (!owned)
        {
            return null;
        }

        lock (_waiting)
        {
            _waiting.Remove(key);
        }

        try
        {
            return new WaitedHold(dataRoot, mutex, new EventWaitHandle(false, EventResetMode.AutoReset, ActivateName(key)));
        }
        catch
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
            throw;
        }
    }

    public void StopWaiting(string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        string key = SingleInstanceService.KeyFor(dataRoot);
        lock (_waiting)
        {
            if (_waiting.Remove(key, out Mutex? open))
            {
                open.Dispose();
            }
        }
    }

    // The old copy's watch: a named event of its own, which the replacement
    // sets once its wait on the mutex is in place.
    public IReplacementWatch WatchForReplacement(string dataRoot, int processId)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        return new EventWatch(new EventWaitHandle(false, EventResetMode.ManualReset, WaitingName(SingleInstanceService.KeyFor(dataRoot), processId)));
    }

    public void SayWaiting(string dataRoot, int replacedProcessId)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        using var waiting = new EventWaitHandle(false, EventResetMode.ManualReset, WaitingName(SingleInstanceService.KeyFor(dataRoot), replacedProcessId));
        waiting.Set();
    }

    internal static string WaitingName(string key, int processId) =>
        @"Local\" + key + "-replacing-" + processId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // SingleInstanceService's object names for a key (SingleInstanceService.vb:
    // 56, 63, 72); SingleInstanceKeyPinTest pins the key, and
    // HandOverTests.AWaitingReplacementTakesTheHoldTheMomentTheOldCopyLetsItGo
    // checks these names against the service on Windows.
    internal static string InstanceName(string key) => @"Local\" + key + "-instance";

    internal static string ActivateName(string key) => @"Local\" + key + "-activate";

    private sealed class EventWatch(EventWaitHandle waiting) : IReplacementWatch
    {
        public bool Wait(TimeSpan limit) => waiting.WaitOne(limit);

        public void Dispose() => waiting.Dispose();
    }

    // A hold taken by waiting: the owned mutex and the come-forward event, as
    // SingleInstanceService keeps them (SingleInstanceService.vb:87-121).
    private sealed class WaitedHold(string dataRoot, Mutex mutex, EventWaitHandle activate) : IInstanceHold
    {
        private readonly EventWaitHandle _stop = new(false, EventResetMode.ManualReset);
        private Thread? _listener;
        private int _listening;
        private bool _disposed;

        public string DataRoot { get; } = dataRoot;

        public void Listen(Action comeForward)
        {
            ArgumentNullException.ThrowIfNull(comeForward);
            if (Interlocked.Exchange(ref _listening, 1) != 0)
            {
                throw new InvalidOperationException("This hold is already listening.");
            }

            _listener = new Thread(() =>
            {
                WaitHandle[] signals = [activate, _stop];
                while (WaitHandle.WaitAny(signals) == 0)
                {
                    try
                    {
                        comeForward();
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
                    {
                        // The window is closing; there is nothing to bring forward.
                    }
                }
            })
            { IsBackground = true, Name = "PaperRoute single instance" };
            _listener.Start();
        }

        // On the thread that waited for the mutex, as the service's own.
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _stop.Set();
            _listener?.Join(TimeSpan.FromSeconds(2));
            try
            {
                mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Not owned by this thread. Closing the handle does not release
                // it: it is released, as abandoned, when its owning thread
                // ends, and a copy waiting on it then owns it (WaitToHold).
            }

            mutex.Dispose();
            activate.Dispose();
            _stop.Dispose();
        }
    }

    private sealed class Hold(string dataRoot, SingleInstanceService service) : IInstanceHold
    {
        private int _listening;

        public string DataRoot { get; } = dataRoot;

        // The event stays set until the listener's first wait, so a request
        // that came before Listen is delivered once, at once.
        public void Listen(Action comeForward)
        {
            ArgumentNullException.ThrowIfNull(comeForward);
            if (Interlocked.Exchange(ref _listening, 1) != 0)
            {
                throw new InvalidOperationException("This hold is already listening.");
            }

            service.Listen(comeForward);
        }

        // On the calling thread, which must be the one that took the hold: a
        // release from another thread leaves the mutex owned by the taker for
        // as long as anyone has it open (TheHoldIsReleasedOnTheThreadThatTookIt).
        // The service ignores a second call.
        public void Dispose() => service.Dispose();
    }
}
