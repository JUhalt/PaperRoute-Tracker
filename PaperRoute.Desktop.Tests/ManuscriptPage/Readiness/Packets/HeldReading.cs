using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Readiness.Packets;

// The worker held before it reads, after some files, until it is stopped.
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
        list.BeforeReading = stop =>
        {
            if (Interlocked.Decrement(ref _left) >= 0)
            {
                return;
            }

            _reading.Set();
            WaitHandle.WaitAny([stop.WaitHandle, _letGo.WaitHandle], TimeSpan.FromSeconds(60));
        };
    }

    public void WaitUntilReading() => Assert.IsTrue(_reading.Wait(TimeSpan.FromSeconds(30)), "No file was read.");

    public void Dispose()
    {
        _letGo.Set();
        _list.BeforeReading = null;
    }
}
