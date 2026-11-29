using System.Globalization;

namespace PaperRoute.ViewModels.Platform;

// The restart hand-off (start-up design 2.6; build 6, L1 builds the process's
// half, W2 the session's): one copy holds the library at every moment. Today
// the old copy lets the library go first and starts the new one before it
// has ended (Program.vb:95-103). Here:
//   1  the old copy starts its replacement through the relauncher, with the
//      arguments of its own start and "--restarted-by <its id>";
//   2  it waits until the replacement says that its wait on the lock is in
//      place (ISingleInstance.SayWaiting), which is the moment from which
//      the replacement, not a third copy, gets the library the old copy
//      lets go; a replacement still starting would leave it free;
//   3  it shuts down, and its hold ends with it;
//   4  the replacement, which waits for the hold in start-up's step 6
//      (WaitForHold), takes it and starts normally.
// If the replacement cannot be started, or never says it waits, nothing
// closes: the hand-off ends, and the copy says so (CouldNotRestartText). If
// the old copy has not ended after 30 s, the replacement asks it to come
// forward and exits, so the person sees the old window and no second copy.
public sealed class HandOver
{
    public const string RestartedByArgument = "--restarted-by";

    // The design's Failure notice (2.6). W2 shows it in the window.
    public const string CouldNotRestartText = "PaperRoute could not restart. Close it and start it again to open the restored library.";

    // Why, when the replacement started but never said that it waits.
    public const string ReplacementSilentText = "The new copy did not say that it waits for the library within {0:0} s.";

    // How long a replacement waits for the old copy's hold, and how often it
    // tries when the form cannot wait on the lock itself.
    public static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan RetryEvery = TimeSpan.FromMilliseconds(200);

    // How long the old copy waits for its replacement to say it waits: the
    // replacement's start, about four times slower on the Intel Mac runner
    // (#451) than elsewhere.
    public static readonly TimeSpan ReplacementLimit = TimeSpan.FromSeconds(60);

    private readonly IRelauncher _relauncher;
    private readonly ISingleInstance? _instances;
    private readonly string? _dataRoot;
    private readonly int _processId;

    // instances and dataRoot are the old copy's hold's, whose replacement it
    // waits for before it shuts down; without them (a test's relauncher
    // alone) there is nothing to wait for. processId is this copy's.
    public HandOver(IRelauncher relauncher, ISingleInstance? instances = null, string? dataRoot = null, int? processId = null)
    {
        ArgumentNullException.ThrowIfNull(relauncher);
        _relauncher = relauncher;
        _instances = instances;
        _dataRoot = dataRoot;
        _processId = processId ?? Environment.ProcessId;
    }

    // True from the start of Restart until the replacement has been started
    // (then this copy shuts down) or could not be (then work goes on). W2's
    // close step reads it, so a hand-off asks nothing and saves nothing.
    public bool IsHandingOver { get; private set; }

    // Starts the replacement with the arguments of this copy's start, then
    // calls shutdown. When the replacement cannot be started, shutdown is not
    // called and the outcome carries the notice.
    // It blocks: it waits on the calling thread until the replacement says it
    // waits, up to ReplacementLimit (the replacement's whole start-up, and a
    // full minute when it never answers), and then calls shutdown on that
    // same thread. So it must never run on the interface thread: a window's
    // caller (W2's "recovered, then restart") runs it off that thread and
    // passes a shutdown that posts to the dispatcher.
    public HandOverOutcome Restart(IReadOnlyList<string> argumentsOfThisStart, Action shutdown)
    {
        ArgumentNullException.ThrowIfNull(argumentsOfThisStart);
        ArgumentNullException.ThrowIfNull(shutdown);
        IsHandingOver = true;
        try
        {
            using IReplacementWatch watch = _instances is not null && _dataRoot is not null
                ? _instances.WatchForReplacement(_dataRoot, _processId)
                : ReplacementWatch.NothingToWaitFor;
            StartResult started = _relauncher.StartReplacement(argumentsOfThisStart);
            started.Program?.Dispose();
            if (!started.Started)
            {
                IsHandingOver = false;
                return new HandOverOutcome(false, _relauncher.Target, CouldNotRestartText, started.WhyNot);
            }

            if (!watch.Wait(ReplacementLimit))
            {
                IsHandingOver = false;
                return new HandOverOutcome(false, _relauncher.Target, CouldNotRestartText,
                    string.Format(CultureInfo.InvariantCulture, ReplacementSilentText, ReplacementLimit.TotalSeconds));
            }
        }
        catch
        {
            IsHandingOver = false;
            throw;
        }

        shutdown();
        return new HandOverOutcome(true, _relauncher.Target, null, null);
    }

    // The arguments of this copy's start with "--restarted-by <processId>"
    // after them, in place of any the start already had: a restarted copy that
    // restarts again names only the copy it replaces.
    public static IReadOnlyList<string> ReplacementArguments(IReadOnlyList<string> argumentsOfThisStart, int processId)
    {
        ArgumentNullException.ThrowIfNull(argumentsOfThisStart);
        var arguments = new List<string>(argumentsOfThisStart.Count + 2);
        for (int index = 0; index < argumentsOfThisStart.Count; index++)
        {
            if (string.Equals(argumentsOfThisStart[index], RestartedByArgument, StringComparison.OrdinalIgnoreCase))
            {
                index++;
                continue;
            }

            arguments.Add(argumentsOfThisStart[index]);
        }

        arguments.Add(RestartedByArgument);
        arguments.Add(processId.ToString(CultureInfo.InvariantCulture));
        return arguments;
    }

    // The replacement's wait (start-up design 2.4, step 6, with
    // "--restarted-by"): the hold, once the old copy has let it go, or null
    // after WaitLimit, when start-up asks the old copy to come forward and
    // exits as a second copy does. Each try waits on the lock for up to
    // RetryEvery (ISingleInstance.WaitToHold), and the clock makes up what a
    // try did not wait, so a form that only tries once (a test's) still
    // retries every RetryEvery. The clock is the system's in the app and a
    // test's own in tests. Once the first try has its wait in place, the old
    // copy (replacedProcessId) is told that it may end.
    public static IInstanceHold? WaitForHold(ISingleInstance instances, string dataRoot, TimeProvider clock, int replacedProcessId)
    {
        ArgumentNullException.ThrowIfNull(instances);
        ArgumentNullException.ThrowIfNull(dataRoot);
        ArgumentNullException.ThrowIfNull(clock);
        DateTimeOffset start = clock.GetUtcNow();
        IInstanceHold? hold = null;
        bool said = false;
        try
        {
            while (true)
            {
                TimeSpan left = WaitLimit - (clock.GetUtcNow() - start);
                if (left <= TimeSpan.Zero)
                {
                    return null;
                }

                TimeSpan slice = left < RetryEvery ? left : RetryEvery;
                DateTimeOffset tried = clock.GetUtcNow();
                hold = instances.WaitToHold(dataRoot, slice);
                if (hold is not null)
                {
                    return hold;
                }

                if (!said)
                {
                    said = true;
                    instances.SayWaiting(dataRoot, replacedProcessId);
                }

                TimeSpan rest = slice - (clock.GetUtcNow() - tried);
                if (rest > TimeSpan.Zero)
                {
                    Sleep(clock, rest);
                }
            }
        }
        finally
        {
            if (hold is null)
            {
                instances.StopWaiting(dataRoot);
            }
        }
    }

    private static void Sleep(TimeProvider clock, TimeSpan time)
    {
        using var due = new ManualResetEventSlim();
        using (clock.CreateTimer(_ => due.Set(), null, time, Timeout.InfiniteTimeSpan))
        {
            due.Wait();
        }
    }
}

// What a restart did: whether it handed over, the target it started from,
// and, when it did not, the notice for the person and the relauncher's
// reason.
public sealed record HandOverOutcome(bool HandedOver, RelaunchTarget Target, string? Notice, string? WhyNot);
