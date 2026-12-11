using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Shell;

// What a page's factory is given (shell design 2.1, 2.3): the library
// session, notices, the navigator (the one way to switch pages), the
// interface thread's dispatcher and debouncer, and the online gate, the one
// caller of the core's OnlineAccess.Configure (Stage panel design 2.6); the
// names of the shortcuts the window binds (macOS design MC4a), from which a
// page takes every key name it shows; and whether library work runs
// (Busy.IsLibraryBusy), the shell's one flag over the session's IsWorking.
public sealed record ShellServices(
    ILibrarySession Session,
    IInteractions Interactions,
    INavigator Navigator,
    IUiDispatcher Dispatcher,
    IDebouncer Debouncer,
    OnlineGate Online,
    ShortcutNames ShortcutNames,
    LibraryBusy Busy);
