namespace PaperRoute.ViewModels.Stage;

// The app's ticker of a run's elapsed time: a TimeProvider timer, one tick a
// second, raised on the interface thread through the page's dispatcher, as
// the Library's own wait is (Library/PostedDebouncer), so it needs no
// Avalonia type. Start and Stop are called on the interface thread; a tick
// that a Stop has overtaken raises nothing.
public sealed class PostedTicker : ITicker, IDisposable
{
    private static readonly TimeSpan s_second = TimeSpan.FromSeconds(1);

    private readonly TimeProvider _clock;
    private readonly IUiDispatcher _dispatcher;
    private ITimer? _timer;
    private bool _running;

    public PostedTicker(TimeProvider clock, IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(dispatcher);
        _clock = clock;
        _dispatcher = dispatcher;
    }

    public event EventHandler? Tick;

    public DateTimeOffset Now => _clock.GetUtcNow();

    public void Start()
    {
        _running = true;
        _timer ??= _clock.CreateTimer(OnTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _timer.Change(s_second, s_second);
    }

    public void Stop()
    {
        _running = false;
        _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        Stop();
        _timer?.Dispose();
        _timer = null;
    }

    // On the timer's thread.
    private void OnTimer(object? state) => _dispatcher.Post(() =>
    {
        if (_running)
        {
            Tick?.Invoke(this, EventArgs.Empty);
        }
    });
}
