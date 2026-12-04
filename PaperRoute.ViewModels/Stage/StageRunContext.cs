namespace PaperRoute.ViewModels.Stage;

// What a run gets on its worker (build 7's design, 2.3): the snapshot taken
// on the interface thread when Run was pressed, the run's token, and a way to
// say how far it has got. A run reads only Snapshot, never the session, its
// Manuscripts or a working copy (rule 12): a library save normalises records
// in place on its own worker, and with runs going on while their page is
// hidden, such a save can start at any time.
public sealed class StageRunContext
{
    private readonly Action<string> _progress;

    internal StageRunContext(object snapshot, CancellationToken cancel, Action<string> progress)
    {
        Snapshot = snapshot;
        Cancel = cancel;
        _progress = progress;
    }

    public object Snapshot { get; }

    // Cancelled by Stop, by Abandon, and by closing the panel.
    public CancellationToken Cancel { get; }

    // A progress sentence for the run line ("Looking up 2 of 6..."). Called
    // on the worker; the sentence reaches the panel on the interface thread,
    // after the sentences said before it, and is dropped once the run has
    // ended or been stopped.
    public void Progress(string sentence)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        _progress(sentence);
    }
}
