using System.Diagnostics;

namespace PaperRoute.Desktop.Tests.Stage;

// An interface thread the test drives: what is posted to it waits in a
// queue until the test runs it on its own thread, so a test can tell work
// done on the caller's context from work done on a worker.
//
// A copy of LibrarySaveTests' private class of the same name (its Post,
// Enter and RunPosted, unchanged), kept here so the Stage tests share it
// without editing that file; Do and RunUntil are this copy's additions.
internal sealed class InterfaceThread : SynchronizationContext
{
    private readonly Queue<(SendOrPostCallback Callback, object? State)> _posted = new();

    private int Pending
    {
        get
        {
            lock (_posted)
            {
                return _posted.Count;
            }
        }
    }

    public override void Post(SendOrPostCallback d, object? state)
    {
        lock (_posted)
        {
            _posted.Enqueue((d, state));
        }
    }

    public override SynchronizationContext CreateCopy() => this;

    // Runs start with this as the current context, so the awaits it
    // begins come back here.
    public T Enter<T>(Func<T> start)
    {
        SynchronizationContext? previous = Current;
        SetSynchronizationContext(this);
        try
        {
            return start();
        }
        finally
        {
            SetSynchronizationContext(previous);
        }
    }

    // Enter, for a call that returns nothing.
    public void Do(Action action) => Enter(() =>
    {
        action();
        return 0;
    });

    // Waits for a first post (the limit only bounds a failure), then runs
    // on this thread the callbacks queued at that moment and returns how
    // many.
    public int RunPosted(TimeSpan wait)
    {
        if (!SpinWait.SpinUntil(() => Pending > 0, wait))
        {
            return 0;
        }

        int count = Pending;
        for (int i = 0; i < count; i++)
        {
            (SendOrPostCallback callback, object? state) next;
            lock (_posted)
            {
                next = _posted.Dequeue();
            }

            Enter(() =>
            {
                next.callback(next.state);
                return 0;
            });
        }

        return count;
    }

    // Runs what is posted, as it comes, until done holds; false if the limit
    // (which only bounds a failure) passed first. done is read on this thread.
    public bool RunUntil(Func<bool> done, TimeSpan limit)
    {
        var watch = Stopwatch.StartNew();
        while (!done())
        {
            TimeSpan left = limit - watch.Elapsed;
            if (left <= TimeSpan.Zero)
            {
                return false;
            }

            RunPosted(left);
        }

        return true;
    }
}
