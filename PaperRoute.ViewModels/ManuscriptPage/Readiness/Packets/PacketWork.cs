namespace PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

// One long reading of a packet's files (#428, build 13, PACKETCHECK): a
// check, a fingerprint's recording or an export. The core reads on a worker,
// never on the interface thread, and looks at the token every 80 KB, so
// Stop answers inside a large file too. Ended is done once whoever began
// the work has dealt with how it ended, a stopped export's unfinished .zip
// deleted by the core before that: leaving the page waits for it.
//
// It is not the session's library work: that covers the whole page, Stop
// included, and refuses every leave, for a step that writes no library file.
internal sealed class PacketWork(Action<CancellationToken>? beforeReading)
{
    // It has no timer and no wait handle, so nothing is left to dispose.
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool IsStopped => _stop.IsCancellationRequested;

    public Task Ended => _ended.Task;

    public void Stop() => _stop.Cancel();

    public void End() => _ended.TrySetResult();

    public Task<T> Run<T>(Func<CancellationToken, T> read) => Task.Run(() =>
    {
        beforeReading?.Invoke(_stop.Token);
        return read(_stop.Token);
    });
}
