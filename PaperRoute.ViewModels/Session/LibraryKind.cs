namespace PaperRoute.ViewModels.Session;

// Which library a session holds (d1 3.1): the example, a read-only
// snapshot, the copy of a library folder a person named ("--snapshot-from",
// d1 1.3, step 11b), or the person's own library, which a plain start opens
// (start-up design W1a, build 6): opened only through
// DiskLibrarySession.OpenOwn, with this copy's hold on it and a storage step
// that passed, and saved only once the maintainer lifts its guard
// (OwnLibraryGuard).
public enum LibraryKind
{
    Example,
    Snapshot,
    Own,
}
