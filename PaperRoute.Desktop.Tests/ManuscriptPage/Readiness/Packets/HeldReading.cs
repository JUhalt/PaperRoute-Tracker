using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Readiness.Packets;

// The worker held before it reads, after some files, until it is let go:
// stopped or not, so that a test with no interface thread sees what Stop did
// before the run's end reaches it.
internal sealed class HeldReading : IDisposable
{
    private readonly PacketsList _list;
    private readonly ManualResetEventSlim _reading = new();
    private readonly ManualResetEventSlim _letGo = new();
    private int _left;

    public HeldReading(PacketsList list, int letThrough = 0)
    {
        _list = list;
        _left = letThrough;
        list.BeforeReading = _ =>
        {
            if (Interlocked.Decrement(ref _left) >= 0)
            {
                return;
            }

            _reading.Set();
            _letGo.Wait(TimeSpan.FromSeconds(60), CancellationToken.None);
        };
    }

    public void WaitUntilReading() => Assert.IsTrue(_reading.Wait(TimeSpan.FromSeconds(30)), "No file was read.");

    public void LetGo() => _letGo.Set();

    public void Dispose()
    {
        _letGo.Set();
        _list.BeforeReading = null;
    }
}
