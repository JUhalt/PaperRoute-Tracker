namespace PaperRoute.ViewModels.Stage;

// The clock of a run's elapsed time (build 7's design, 2.2 rule 11): one tick
// a second while started, on the interface thread. The elapsed time is read
// from the run's start stamp (Now when the run began), never counted from
// ticks, so a tick missed while the page was hidden loses nothing. The app's
// ticker is a DispatcherTimer; tests and catalog pictures use a manual one.
// A hidden page stops its timers (IPage.Hidden), so the machine stops the
// ticker while its page is hidden and starts it again when shown.
public interface ITicker
{
    DateTimeOffset Now { get; }

    event EventHandler? Tick;

    void Start();

    void Stop();
}
