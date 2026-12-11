using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Shell;

// Whether library work runs, for the whole window (shell design 2.6): the
// session's IsWorking, read where every page can reach it
// (ShellServices.Busy) and said when it changes. One per shell, made with
// the navigator from the same session. It has no behaviour of its own yet:
// the busy line, the input wait and the refused close come with the library
// save in the window (#423).
public sealed class LibraryBusy : ObservableObject
{
    private readonly ILibrarySession _session;

    // The value last said, so a StateChanged that leaves IsWorking as it was
    // (SaveFailed changing alone) says nothing.
    private bool _said;

    public LibraryBusy(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _said = session.IsWorking;
        session.StateChanged += OnStateChanged;
    }

    // True while a library save runs (ILibrarySession.IsWorking): no page
    // reads the session's Manuscripts then. Raised on the thread the session
    // raises StateChanged on, the interface thread.
    public bool IsLibraryBusy => _session.IsWorking;

    private void OnStateChanged(object? sender, EventArgs e)
    {
        bool now = _session.IsWorking;
        if (now != _said)
        {
            _said = now;
            OnPropertyChanged(nameof(IsLibraryBusy));
        }
    }
}
