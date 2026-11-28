using PaperRoute.Desktop.Platform;

namespace PaperRoute.Desktop.Tests.Keys;

// libsecret's calls in memory, for SecretServiceKeyring's tests (start-up
// design 2.7, pull request K2): it keeps items by service and account as a
// keyring would, and plays a missing or old library, an error for each call,
// a locked item and a store the keyring did not take. It counts every call
// and keeps a copy of each text offered to Store. Every secret in it is made
// by the test, never printed.
internal sealed class FakeSecretServiceCalls : ISecretServiceCalls
{
    private readonly object _gate = new();
    private readonly Dictionary<(string Service, string Account), byte[]> _items = [];
    private readonly List<byte[]> _offered = [];
    private int _calls;

    public LibsecretState State { get; set; } = LibsecretState.Loaded;

    public GlibError? ConnectError { get; set; }

    public GlibError? LookupError { get; set; }

    // When set, every lookup returns this text instead of looking.
    public byte[]? LookupText { get; set; }

    // Items the lookup cannot see, as a locked collection hides them.
    public bool ItemsLocked { get; set; }

    public GlibError? SearchError { get; set; }

    public GlibError? StoreError { get; set; }

    // When false, a store answers "not stored" with no error and keeps nothing.
    public bool StoreTakes { get; set; } = true;

    public GlibError? ClearError { get; set; }

    // Every call but Load.
    public int Calls => Volatile.Read(ref _calls);

    public int LoadCalls { get; private set; }

    public IReadOnlyList<byte[]> Offered
    {
        get
        {
            lock (_gate)
            {
                return [.. _offered];
            }
        }
    }

    public void Hold(string service, string account, byte[] text)
    {
        lock (_gate)
        {
            _items[(service, account)] = [.. text];
        }
    }

    public LibsecretState Load()
    {
        lock (_gate)
        {
            LoadCalls++;
        }

        return State;
    }

    public GlibError? Connect()
    {
        Counted();
        return ConnectError;
    }

    public GlibError? Lookup(string service, string account, out byte[]? secret)
    {
        Counted();
        secret = null;
        if (LookupError is not null)
        {
            return LookupError;
        }

        if (LookupText is not null)
        {
            secret = [.. LookupText];
            return null;
        }

        lock (_gate)
        {
            if (!ItemsLocked && _items.TryGetValue((service, account), out byte[]? text))
            {
                secret = [.. text];
            }
        }

        return null;
    }

    public GlibError? AnyLocked(string service, string account, out bool locked)
    {
        Counted();
        lock (_gate)
        {
            locked = ItemsLocked && _items.ContainsKey((service, account));
        }

        return SearchError;
    }

    public GlibError? Store(string service, string account, string label, byte[] secret, out bool stored)
    {
        Counted();
        lock (_gate)
        {
            _offered.Add([.. secret]);
        }

        stored = false;
        if (StoreError is not null)
        {
            return StoreError;
        }

        if (StoreTakes)
        {
            Hold(service, account, secret);
            stored = true;
        }

        return null;
    }

    public GlibError? Clear(string service, string account, out bool removed)
    {
        Counted();
        if (ClearError is not null)
        {
            removed = false;
            return ClearError;
        }

        lock (_gate)
        {
            removed = _items.Remove((service, account));
        }

        return null;
    }

    private void Counted() => Interlocked.Increment(ref _calls);
}
