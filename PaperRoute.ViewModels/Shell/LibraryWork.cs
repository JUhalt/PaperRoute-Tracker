using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Shell;

// The wait for library work to end (library save window design W-3 and W-4),
// for a move or a close that has asked its question while a save started:
// today's window was disabled for the whole of the work, so a question
// answered meanwhile acted only once the work had ended
// (Form1.LibraryWork.vb RunLibraryWork, :58-130).
public static class LibraryWork
{
    // Complete at once when no library work runs; otherwise complete on the
    // first StateChanged or LibraryChanged after which IsWorking is false. The
    // continuation never runs inside the session's event: it is posted to the
    // awaiting context, so a move or a close goes on after the session has
    // published the save's end (the Board renders on LibraryChanged first).
    // An awaiting caller checks IsWorking again before it acts, in the same
    // turn, because another save may start before it runs.
    public static Task WhenIdleAsync(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!session.IsWorking)
        {
            return Task.CompletedTask;
        }

        var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void Check(object? sender, EventArgs e)
        {
            if (!session.IsWorking)
            {
                session.StateChanged -= Check;
                session.LibraryChanged -= Check;
                idle.TrySetResult();
            }
        }

        session.StateChanged += Check;
        session.LibraryChanged += Check;
        return idle.Task;
    }
}
