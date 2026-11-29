using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Startup;

// What the failure window asks the system to open, as a stand-in (start-up
// design 5.2, build 6 F2): each call is recorded ("folder <path>" or
// "link <address>"), and answers as the test sets it: opened, not opened, or
// a throw, as a launcher whose folder cannot be made would. Nothing is opened.
internal sealed class RecordingOpenActions : IOpenActions
{
    private readonly List<string> _calls = [];

    public IReadOnlyList<string> Calls => _calls;

    // The answer of every call: true, the system opened it.
    public bool Opens { get; set; } = true;

    // Thrown by every call instead of answering, when set.
    public Exception? Throws { get; set; }

    public Task<bool> OpenFolderAsync(string path)
    {
        _calls.Add("folder " + path);
        return Answer();
    }

    public Task<bool> OpenLinkAsync(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        _calls.Add("link " + address.AbsoluteUri);
        return Answer();
    }

    private Task<bool> Answer() => Throws is null ? Task.FromResult(Opens) : throw Throws;
}
