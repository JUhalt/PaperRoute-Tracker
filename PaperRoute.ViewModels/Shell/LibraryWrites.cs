using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Shell;

// The read-only rule (the first wave's join, seam S8; OwnLibraryGuard), in
// one place: whether a library may be written to, whether it may be written
// to now, and what a control that writes says when it may not. A person's
// own library opens read-only until the first Preview lifts its guard, and a
// snapshot is read-only for good. On a read-only library nothing that writes
// is offered as if it worked: the control is off or absent, and says why with
// the line given here. The shell shows the one standing line over an own
// library itself (ShowsStandingLine), so a page never shows it again.
//
// While library work runs, writes wait (library save window design W-2 and
// W-3): a control that writes is off, and says so with the busy line.
public static class LibraryWrites
{
    // The standing line over a person's own library that cannot be saved
    // (seam S8): an Info notice the shell shows once, for every page.
    public const string LookOnlyLine = "This build opens your library to look at. It cannot save changes yet.";

    // What a control that writes says on any other library that cannot be
    // saved (a snapshot, whose banner says the rest).
    public const string ReadOnlyLine = "This library is read-only: nothing changed here is saved.";

    // The library may be written to at all: false for a read-only one.
    public static bool MayWrite(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return !session.IsReadOnly;
    }

    // The library may be written to now: it is not read-only and no library
    // work runs (ILibrarySession.IsWorking, the shell's Busy.IsLibraryBusy).
    public static bool MayWriteNow(ILibrarySession session) => MayWrite(session) && !session.IsWorking;

    public static bool MayWriteNow(ShellServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return MayWrite(services.Session) && !services.Busy.IsLibraryBusy;
    }

    // Why a control that writes is off on this library, whatever runs:
    // LookOnlyLine on a person's own library, ReadOnlyLine on any other
    // read-only one, and empty when the library may be written to.
    public static string WhyReadOnly(ILibrarySession session) =>
        MayWrite(session) ? string.Empty
        : session.Kind == LibraryKind.Own ? LookOnlyLine
        : ReadOnlyLine;

    // Why a control that writes is off now: WhyReadOnly first, then the busy
    // line ("Saving your library...") while library work runs, else empty.
    public static string WhyNotNow(ILibrarySession session) =>
        WhyReadOnly(session) is { Length: > 0 } line ? line
        : session.IsWorking ? LibrarySaveReport.SavingText
        : string.Empty;

    public static string WhyNotNow(ShellServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return WhyReadOnly(services.Session) is { Length: > 0 } line ? line
            : services.Busy.IsLibraryBusy ? LibrarySaveReport.SavingText
            : string.Empty;
    }

    // Whether the shell shows LookOnlyLine as its standing notice: over a
    // person's own library that cannot be saved. A snapshot has its banner.
    public static bool ShowsStandingLine(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Kind == LibraryKind.Own && session.IsReadOnly;
    }
}
