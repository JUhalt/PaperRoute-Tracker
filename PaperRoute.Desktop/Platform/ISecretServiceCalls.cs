namespace PaperRoute.Desktop.Platform;

// Whether the system's libsecret could be used (start-up design 2.7, pull
// request K2).
public enum LibsecretState
{
    Loaded,

    // libsecret-1.so.0, or one of the GLib libraries it needs, is not there.
    Missing,

    // The library is there, but it lacks a call PaperRoute makes.
    TooOld,
}

// An error libsecret gave, by its GLib error domain ("secret-error",
// "g-dbus-error-quark", "g-io-error-quark") and code. Its message is never
// kept: it is not needed to decide anything, and nothing of a key belongs in
// a message or a log.
public sealed record GlibError(string Domain, int Code);

// The calls SecretServiceKeyring makes to libsecret, one member per call,
// so the keyring's rules (the probe's answers, the mapping of each error, the
// locked check, the key as text) are tested on every system with a fake
// (start-up design 2.7). LibsecretCalls makes them for real. Each member
// returns the error libsecret gave, or null; none throws for an answer the
// keyring gave. A secret crosses this seam as the bytes of its stored text,
// without a terminating zero.
public interface ISecretServiceCalls
{
    // Loads the libraries once; every other member is called only after
    // this answered Loaded.
    LibsecretState Load();

    // secret_service_get_sync with a session opened and the collections
    // loaded: whether a session bus is reachable and a Secret Service
    // provider answers on it.
    GlibError? Connect();

    // secret_password_lookupv_sync. A null secret with no error: no unlocked
    // item matches (none at all, or only locked ones).
    GlibError? Lookup(string service, string account, out byte[]? secret);

    // secret_service_search_sync over every item, without unlocking any:
    // whether a matching item is there and locked.
    GlibError? AnyLocked(string service, string account, out bool locked);

    // secret_password_storev_sync into the default collection, replacing an
    // item of the same service and account.
    GlibError? Store(string service, string account, string label, byte[] secret, out bool stored);

    // secret_password_clearv_sync: whether an item was removed.
    GlibError? Clear(string service, string account, out bool removed);
}
