using System.Diagnostics;

namespace PaperRoute.Desktop.Tests;

// Every headless view test runs its whole body through this helper, in one
// Dispatch call: with PerTest isolation each Dispatch gets a fresh application,
// so a window does not survive from one call to the next (d1 6.1).
//
// The test thread blocks on the dispatched work with a time limit and never
// awaits it: Dispatch completes its task on the dispatcher thread, so an await
// would continue there, and a session disposed from there deadlocks.
internal static class Headless
{
    // The limit only catches a test that hangs; no test measures speed by it.
    // It was one minute until GitHub's Apple silicon Mac stopped for 13 to 67
    // seconds at about every fourteenth test near the end of the whole run,
    // in tests that take one second, and one of them passed the minute. CI's
    // own limit for a hang is five minutes.
    private static readonly TimeSpan s_timeout = TimeSpan.FromMinutes(3);

    // A body that took longer says what the runtime did meanwhile, in the
    // test's own output, so that such a stop can be explained.
    private static readonly TimeSpan s_slow = TimeSpan.FromSeconds(10);

    public static void Run(Action body)
    {
        ArgumentNullException.ThrowIfNull(body);
        Run(() =>
        {
            body();
            return true;
        });
    }

    public static T Run<T>(Func<T> body) => Run(body, s_timeout);

    // With a longer limit, for the budget tests' runs over the 500 library,
    // which a Debug build on a busy host can take more than a minute over.
    public static T Run<T>(Func<T> body, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(body);
        var clock = Stopwatch.StartNew();
        TimeSpan paused = GC.GetTotalPauseDuration();
        int full = GC.CollectionCount(2);
        try
        {
            Task<T> work = AssemblySetup.Session.Dispatch(() => SharedFonts.During(body), CancellationToken.None);
            return work.WaitAsync(timeout).GetAwaiter().GetResult();
        }
        finally
        {
            if (clock.Elapsed > s_slow)
            {
                GCMemoryInfo memory = GC.GetGCMemoryInfo();
                Console.WriteLine(FormattableString.Invariant(
                    $"Slow test body: {clock.Elapsed.TotalSeconds:0.0} s, of which the garbage collector stopped the program for {(GC.GetTotalPauseDuration() - paused).TotalSeconds:0.0} s in {GC.CollectionCount(2) - full} full collections; heap {memory.HeapSizeBytes >> 20} MB, machine's memory in use {memory.MemoryLoadBytes >> 20} of {memory.TotalAvailableMemoryBytes >> 20} MB."));
            }
        }
    }
}
