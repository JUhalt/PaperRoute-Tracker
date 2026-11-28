using System.Runtime.ExceptionServices;

namespace PaperRoute.Desktop.Tests;

// A call run on a thread of its own, for a test that checks that a call
// waits, or that it does not (#474).
//
// A call given to the thread pool (Task.Run) starts when the pool has a
// thread for it, which on a runner with few cores and a pool thread already
// held by the test can be later than the test's next step. A check that
// such a call "has not returned yet" then passes because the call has not
// started, and the test's next step (releasing what the call should wait
// for) can come before the call begins, so the call sees a world the test
// did not mean. Here the thread starts at once and signals that it runs
// before it makes the call, and WaitUntilBlocked goes on only once the
// thread is blocked in the call (or the call has returned).
internal sealed class OwnThread<T>
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);
    private readonly ManualResetEventSlim _running = new();
    private readonly ManualResetEventSlim _returned = new();
    private readonly Thread _thread;
    private T? _result;
    private ExceptionDispatchInfo? _error;

    public OwnThread(Func<T> call, string name)
    {
        ArgumentNullException.ThrowIfNull(call);
        _thread = new Thread(() =>
        {
            _running.Set();
            try
            {
                _result = call();
            }
            catch (Exception error)
            {
                _error = ExceptionDispatchInfo.Capture(error);
            }
            finally
            {
                _returned.Set();
            }
        })
        {
            IsBackground = true,
            Name = name,
        };
        _thread.Start();
        Assert.IsTrue(_running.Wait(s_limit), $"The thread for {name} did not start within {s_limit.TotalSeconds} s.");
    }

    // The result, once the call has returned; what it threw, thrown again.
    public T Result
    {
        get
        {
            Assert.IsTrue(_returned.IsSet, $"{_thread.Name} has not returned.");
            _error?.Throw();
            return _result!;
        }
    }

    // Goes on once the thread is blocked in the call, waiting on something
    // (or once the call has returned, which the test's next check then sees).
    public void WaitUntilBlocked() =>
        Assert.IsTrue(
            SpinWait.SpinUntil(() => _returned.IsSet || (_thread.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0, s_limit),
            $"{_thread.Name} neither blocked nor returned within {s_limit.TotalSeconds} s.");

    // Whether the call returns within the limit.
    public bool Returned(TimeSpan limit) => _returned.Wait(limit);
}
