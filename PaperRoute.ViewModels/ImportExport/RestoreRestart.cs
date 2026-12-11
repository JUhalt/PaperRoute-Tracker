using PaperRoute.ViewModels.Platform;

namespace PaperRoute.ViewModels.ImportExport;

// The restart after a restore (start-up design 2.6; #116, #421): today's
// RestartOnTheLibraryOnDisk (Form1.vb:4572-4577) as a hand-over. The app gives
// the shell one (App, Prepare, ShellViewModel.RestoreRestart): the hand-over
// through this system's relauncher and single instance on this copy's data
// root, the arguments of this copy's start, and the window's shutdown. Tests
// give a hand-over over a fake relauncher. With none, a restore that went
// through says that PaperRoute could not restart (HandOver.CouldNotRestartText).
public sealed class RestoreRestart
{
    public RestoreRestart(HandOver handOver, IReadOnlyList<string> argumentsOfThisStart, Action shutdown)
    {
        ArgumentNullException.ThrowIfNull(handOver);
        ArgumentNullException.ThrowIfNull(argumentsOfThisStart);
        ArgumentNullException.ThrowIfNull(shutdown);
        HandOver = handOver;
        ArgumentsOfThisStart = [.. argumentsOfThisStart];
        Shutdown = shutdown;
    }

    public HandOver HandOver { get; }

    public IReadOnlyList<string> ArgumentsOfThisStart { get; }

    // Ends this copy once its replacement waits for the library. Called on
    // the interface thread (the page posts it there).
    public Action Shutdown { get; }

    // Starts the replacement and, once it waits, posts the shutdown to the
    // interface thread. HandOver.Restart blocks while the replacement starts,
    // so it runs off the interface thread; the outcome comes back to the
    // caller's context.
    public Task<HandOverOutcome> RunAsync(IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        return Task.Run(() => HandOver.Restart(ArgumentsOfThisStart, () => dispatcher.Post(Shutdown)));
    }
}
