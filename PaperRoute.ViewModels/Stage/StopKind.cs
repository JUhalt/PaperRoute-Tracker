namespace PaperRoute.ViewModels.Stage;

// What Stop does to a run, named by the adapter (build 7's design, 2.2 rule 4).
public enum StopKind
{
    // The run's token is cancelled and the panel goes back to Input at once,
    // with the adapter's stop sentence; the late result is dropped.
    Discard,

    // The run's token is cancelled and the panel shows "Stopping..." until
    // the run returns what it found so far, which goes to Review with the
    // adapter's "Stopped early" line. Fill Blanks and Check for Publications
    // keep what was found today.
    KeepFound,
}
