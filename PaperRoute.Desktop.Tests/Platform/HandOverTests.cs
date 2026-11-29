using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Platform;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Tests.Startup;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Platform;

// The restart hand-off's process half in this process (start-up design 2.6;
// build 6, L1): the replacement's wait in start-up's step 6 on a clock that
// moves only as the wait asks (a fake single instance tries once), the
// arguments a replacement gets, and the real forms' wait on the lock itself,
// in which a third copy is refused at every moment. The two-process proofs
// are RelaunchProcessTests'.
[TestClass]
public sealed class HandOverTests
{
    private static readonly string s_dataRoot = Path.Combine(Path.GetTempPath(), "hand-over data root");

    private readonly List<string> _folders = [];

    [TestCleanup]
    public void DeleteTheFolders()
    {
        foreach (string folder in _folders.Where(Directory.Exists))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // The old copy lets its hold go 1 s into the wait: the replacement takes
    // it then, retrying every 200 ms, and asks nobody to come forward. Without
    // the wait it would find the library held at once and exit as a second
    // copy (null).
    [TestMethod]
    public void ARestartedCopyWaitsForTheHold()
    {
        var instances = new FakeSingleInstance();
        IInstanceHold old = instances.TryHold(s_dataRoot) ?? throw new AssertFailedException("The fake gave the old copy no hold.");
        var clock = new SteppingClock();
        clock.Moved += elapsed =>
        {
            if (elapsed >= TimeSpan.FromSeconds(1))
            {
                old.Dispose();
            }
        };

        DesktopStartupSteps steps = Restarted(instances, clock);
        using IDisposable? hold = steps.TryHold(s_dataRoot);

        Assert.IsNotNull(hold, "The replacement did not wait for the old copy's hold.");
        Assert.AreEqual(TimeSpan.FromSeconds(1), clock.Elapsed, "The replacement took the hold later than the first try after it was let go.");
        string[] tries = [.. instances.Calls.Where(call => call.EndsWith(s_dataRoot, StringComparison.Ordinal))];
        Assert.AreEqual(5, tries.Count(call => call.StartsWith("refused ", StringComparison.Ordinal)), string.Join("\n", tries));
        Assert.AreEqual("hold " + s_dataRoot, tries[^1], string.Join("\n", tries));
        Assert.IsFalse(tries.Any(call => call.StartsWith("ask ", StringComparison.Ordinal)), "The replacement asked a copy to come forward.");
    }

    // The old copy never lets go: the replacement gives up at 30 s on the
    // clock, not before and not after, and start-up then asks the old copy
    // to come forward and ends the replacement as a second copy: the real
    // step answers the old copy's listener, and the sequence, given no hold,
    // asks before it exits.
    [TestMethod]
    public void ARestartedCopyGivesUpAfterThirtySecondsAndAsksTheOldWindowForward()
    {
        var instances = new FakeSingleInstance();
        using IInstanceHold old = instances.TryHold(s_dataRoot) ?? throw new AssertFailedException("The fake gave the old copy no hold.");
        using var cameForward = new ManualResetEventSlim();
        old.Listen(cameForward.Set);
        var clock = new SteppingClock();

        DesktopStartupSteps steps = Restarted(instances, clock);
        IDisposable? hold = steps.TryHold(s_dataRoot);

        Assert.IsNull(hold, "The replacement took a hold the old copy never let go.");
        Assert.AreEqual(HandOver.WaitLimit, clock.Elapsed, "The replacement did not wait exactly the limit.");
        Assert.AreEqual(TimeSpan.FromSeconds(30), HandOver.WaitLimit, "The design's limit is 30 s (2.6).");
        Assert.IsFalse(cameForward.IsSet, "The replacement asked the old copy forward while it waited.");

        Assert.IsTrue(steps.AskToComeForward(s_dataRoot, StartupSequence.ComeForwardLimit), "The old copy could not be reached.");
        Assert.IsTrue(cameForward.Wait(TimeSpan.FromSeconds(20)), "The old copy was not asked to come forward.");

        var sequence = new FakeStartupSteps { Mode = StartupMode.Check, HeldByAnotherCopy = true };
        Assert.AreEqual(StartupSequence.SecondCopyInACheckModeExitCode, StartupSequence.Run(["--restarted-by", "4242"], sequence));
        int single = sequence.Calls.ToList().IndexOf("single-instance");
        Assert.IsGreaterThanOrEqualTo(0, single, string.Join(", ", sequence.Calls));
        Assert.AreEqual("ask-to-come-forward", sequence.Calls[single + 1], "With no hold the sequence does not ask the old copy forward next.");
    }

    // A start that replaces no copy tries once, as before.
    [TestMethod]
    public void AStartThatReplacesNoCopyDoesNotWait()
    {
        var instances = new FakeSingleInstance();
        instances.HoldElsewhere(s_dataRoot);
        var clock = new SteppingClock();
        var steps = new DesktopStartupSteps(instances, () => null!, NoMessage) { Clock = clock };
        Assert.IsNotNull(steps.ReadOptions(["--example"]));

        Assert.IsNull(steps.TryHold(s_dataRoot));
        Assert.AreEqual(TimeSpan.Zero, clock.Elapsed, "A start that replaces no copy waited.");
        Assert.AreEqual(1, instances.Calls.Count(call => call.StartsWith("refused ", StringComparison.Ordinal)));
    }

    // TD 66: today's restart passes its own arguments again. The replacement
    // gets exactly the arguments of this start, then "--restarted-by" and
    // this process's id, which replaces an earlier pair: through each form of
    // the relauncher, the bundle's after "--args".
    [TestMethod]
    public void ARestartPassesTheSameArguments()
    {
        string[] start = ["--example", "--work-offline", "--services-off=openalex,crossref", "--restarted-by", "77"];
        string[] expected = ["--example", "--work-offline", "--services-off=openalex,crossref", "--restarted-by", "4242"];
        CollectionAssert.AreEqual(expected, HandOver.ReplacementArguments(start, 4242).ToArray());

        foreach ((RelaunchTarget target, string[] before) in new (RelaunchTarget Target, string[] Before)[]
        {
            (RelaunchTarget.For(null, null, "/opt/paperroute/PaperRouteTracker", _ => true), Array.Empty<string>()),
            (RelaunchTarget.For("/home/person/PaperRoute.AppImage", "/tmp/.mount_x", "/tmp/.mount_x/usr/bin/PaperRouteTracker", _ => true), []),
            (RelaunchTarget.For(null, null, "/Applications/PaperRoute Tracker.app/Contents/MacOS/PaperRouteTracker", _ => true, isMacOS: true),
                ["-n", "/Applications/PaperRoute Tracker.app", "--args"]),
        })
        {
            var started = new List<(string File, string[] Arguments)>();
            var relauncher = new ProcessRelauncher(target, 4242, (file, arguments) =>
            {
                started.Add((file, [.. arguments]));
                return new NothingStarted();
            });

            StartResult result = relauncher.StartReplacement(start);

            Assert.IsTrue(result.Started, target.Source);
            Assert.HasCount(1, started, target.Source);
            Assert.AreEqual(target.FileName, started[0].File, target.Source);
            CollectionAssert.AreEqual(before.Concat(expected).ToArray(), started[0].Arguments, target.Source);
        }
    }

    // The real forms' wait, on this system's form: while a waiting
    // replacement waits, and after it has the hold, a third copy is refused;
    // the waiter takes the hold as the old copy lets it go; and once the
    // waiter lets it go, the library is free. On Windows the waited hold is
    // the Windows Forms app's lock (its key and object names), and a request
    // to come forward reaches it.
    [TestMethod]
    public void AWaitingReplacementTakesTheHoldTheMomentTheOldCopyLetsItGo()
    {
        string root = NewTestRoot();
        string dataRoot = Path.Combine(root, "current-data");
        ISingleInstance oldCopy = SingleInstanceForms.ForThisSystem();
        ISingleInstance replacement = SingleInstanceForms.ForThisSystem();
        ISingleInstance third = SingleInstanceForms.ForThisSystem();

        IInstanceHold old = oldCopy.TryHold(dataRoot) ?? throw new AssertFailedException("Nothing else should hold a new test root.");
        using IReplacementWatch watch = oldCopy.WatchForReplacement(dataRoot, 4242);
        using var waiting = new ManualResetEventSlim();
        using var letGo = new ManualResetEventSlim();
        using var cameForward = new ManualResetEventSlim();
        IInstanceHold? waited = null;
        Exception? failed = null;
        bool refusedWhileHeld = false;
        bool windowsFormsRefused = false;
        bool signalled = false;

        // The waiter's own thread takes and lets go of the hold, as a copy's
        // start-up thread does (the Windows mutex belongs to that thread).
        var thread = new Thread(() =>
        {
            try
            {
                Assert.IsNull(replacement.WaitToHold(dataRoot, TimeSpan.FromMilliseconds(200)), "The waiter took a held library.");
                replacement.SayWaiting(dataRoot, 4242);
                waiting.Set();
                waited = replacement.WaitToHold(dataRoot, TimeSpan.FromSeconds(60));
                if (waited is null)
                {
                    return;
                }

                using (IInstanceHold? stolen = third.TryHold(dataRoot))
                {
                    refusedWhileHeld = stolen is null;
                }

                if (OperatingSystem.IsWindows())
                {
                    string key = SingleInstanceService.KeyFor(dataRoot);
                    using (SingleInstanceService? windowsForms = SingleInstanceService.TryStart(key))
                    {
                        windowsFormsRefused = windowsForms is null;
                    }

                    waited.Listen(cameForward.Set);
                    signalled = SingleInstanceService.SignalExisting(key) && cameForward.Wait(TimeSpan.FromSeconds(20));
                }

                letGo.Wait(TimeSpan.FromMinutes(1));
                waited.Dispose();
            }
            catch (Exception ex)
            {
                failed = ex;
            }
        })
        { IsBackground = true, Name = "The replacement" };
        thread.Start();

        Assert.IsTrue(waiting.Wait(TimeSpan.FromMinutes(1)), "The waiter did not start waiting.");
        Assert.IsTrue(watch.Wait(TimeSpan.FromMinutes(1)), "The old copy never heard that its replacement waits.");
        using (IInstanceHold? stolen = third.TryHold(dataRoot))
        {
            Assert.IsNull(stolen, "A third copy took the library while the old copy held it and the replacement waited.");
        }

        old.Dispose();
        letGo.Set();
        Assert.IsTrue(thread.Join(TimeSpan.FromMinutes(2)), "The waiter did not end.");
        Assert.IsNull(failed, failed?.ToString());
        Assert.IsNotNull(waited, "The waiter did not take the hold the old copy let go.");
        Assert.IsTrue(refusedWhileHeld, "A third copy took the library from the waiter.");
        if (OperatingSystem.IsWindows())
        {
            Assert.IsTrue(windowsFormsRefused, "The Windows Forms app's lock did not see the waited hold: the object names differ.");
            Assert.IsTrue(signalled, "A request to come forward by the Windows Forms app's event did not reach the waited hold.");
        }

        using IInstanceHold? free = third.TryHold(dataRoot);
        Assert.IsNotNull(free, "The library stayed held after the waiter let it go.");
    }

    // A replacement that gives up lets the lock go if its wait got it after
    // all, so the library is never held by a copy that is leaving.
    [TestMethod]
    public void AReplacementThatStopsWaitingLeavesTheLibraryFree()
    {
        string root = NewTestRoot();
        string dataRoot = Path.Combine(root, "current-data");
        ISingleInstance oldCopy = SingleInstanceForms.ForThisSystem();
        ISingleInstance replacement = SingleInstanceForms.ForThisSystem();

        IInstanceHold old = oldCopy.TryHold(dataRoot) ?? throw new AssertFailedException("Nothing else should hold a new test root.");
        IInstanceHold? taken = null;
        var thread = new Thread(() =>
        {
            taken = replacement.WaitToHold(dataRoot, TimeSpan.FromMilliseconds(200));
            replacement.StopWaiting(dataRoot);
        })
        { IsBackground = true, Name = "The replacement" };
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromMinutes(1)), "The waiter did not end.");
        Assert.IsNull(taken, "The waiter took a held library.");
        old.Dispose();

        ISingleInstance next = SingleInstanceForms.ForThisSystem();
        IInstanceHold? free = null;
        Assert.IsTrue(SpinWait.SpinUntil(() => (free = next.TryHold(dataRoot)) is not null, TimeSpan.FromSeconds(30)),
            "The library stayed held by a replacement that stopped waiting.");
        free!.Dispose();
    }

    private static DesktopStartupSteps Restarted(FakeSingleInstance instances, TimeProvider clock)
    {
        var steps = new DesktopStartupSteps(instances, () => null!, NoMessage) { Clock = clock };
        Assert.IsNotNull(steps.ReadOptions(["--example", "--restarted-by", "4242"]), "The options were refused.");
        return steps;
    }

    private static void NoMessage(string text) => Assert.Fail($"No no-window message was expected: {text}");

    private string NewTestRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), TestRoot.Prefix + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        _folders.Add(root);
        return root;
    }

    // A clock that moves only when a wait asks it to: a timer fires at once,
    // on the thread that set it, after the clock has moved by its due time.
    // Moved is told the time since the start after each move.
    private sealed class SteppingClock : TimeProvider
    {
        private readonly DateTimeOffset _start = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        private DateTimeOffset _now;

        public SteppingClock() => _now = _start;

        public event Action<TimeSpan>? Moved;

        public TimeSpan Elapsed => _now - _start;

        public override DateTimeOffset GetUtcNow() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _now += dueTime;
            Moved?.Invoke(Elapsed);
            callback(state);
            return new SpentTimer();
        }

        private sealed class SpentTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => false;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    // A started program that is not there: the relauncher's tests start
    // nothing.
    private sealed class NothingStarted : IStartedProgram
    {
        public int ExitCode => 0;

        public Task<bool> WaitForExitAsync(TimeSpan limit) => Task.FromResult(true);

        public void Stop()
        {
        }

        public void Dispose()
        {
        }
    }
}
