using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.Stage;

// The elapsed time's clock, moved by hand: no test waits a second.
internal sealed class ManualTicker : ITicker
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    public bool IsRunning { get; private set; }

    public event EventHandler? Tick;

    public void Start() => IsRunning = true;

    public void Stop() => IsRunning = false;

    // Time passes; the tick comes only while started, as a stopped
    // DispatcherTimer raises none.
    public void Advance(TimeSpan by)
    {
        Now += by;
        if (IsRunning)
        {
            Tick?.Invoke(this, EventArgs.Empty);
        }
    }
}
