namespace PaperRoute.ViewModels.Library;

// The Library's own filter wait (#430's comment): ShellServices hands every
// page one shared debouncer, a single-slot timer, so a page that waits on
// its own keystrokes makes a debouncer of its own. This one waits on a
// TimeProvider timer and runs the action on the interface thread through the
// page's dispatcher, so it needs no Avalonia type. Restart and Stop are
// called on the interface thread; a tick that a later Restart or Stop has
// overtaken runs nothing.
public sealed class PostedDebouncer : IDebouncer, IDisposable
{
    private readonly TimeProvider _clock;
    private readonly IUiDispatcher _dispatcher;
    private ITimer? _timer;
    private Action? _action;

    // Raised by every Restart and Stop; a tick runs only the wait it belongs to.
    private int _wait;

    public PostedDebouncer(TimeProvider clock, IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(dispatcher);
        _clock = clock;
        _dispatcher = dispatcher;
    }

    public void Restart(TimeSpan delay, Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        Interlocked.Increment(ref _wait);
        _action = action;
        _timer ??= _clock.CreateTimer(OnTick, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _timer.Change(delay, Timeout.InfiniteTimeSpan);
    }

    public void Stop()
    {
        Interlocked.Increment(ref _wait);
        _action = null;
        _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        Stop();
        _timer?.Dispose();
        _timer = null;
    }

    // On the timer's thread: the wait that ended goes to the interface thread.
    private void OnTick(object? state)
    {
        int wait = Volatile.Read(ref _wait);
        _dispatcher.Post(() => Run(wait));
    }

    private void Run(int wait)
    {
        if (wait != Volatile.Read(ref _wait) || _action is not { } action)
        {
            return;
        }

        _action = null;
        action();
    }
}
