using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Shell;

// Whether library work runs, for the whole window (shell design 2.6): the
// session's IsWorking, read where every page can reach it
// (ShellServices.Busy) and said when it changes. One per shell, made with
// the navigator from the same session. While it is true (library save window
// design SV3a and SV3b, #422 and #423) the shell shows "Saving your
// library...", the window holds keys, clicks and the wheel without greying
// (MainWindow), the navigator refuses to move, and an ordinary close is
// refused; the manuscript page's IsInputBlocked reads it too.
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

        // Read again on LibraryChanged, raised after a save's end in a
        // finally: a listener of StateChanged that throws stops the later
        // ones, and the flag must not stay up after the save.
        session.LibraryChanged += OnStateChanged;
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
