using PaperRoute.Desktop.Platform;

namespace PaperRoute.Desktop.Tests.Keys;

// The Security framework's calls in memory, for MacKeychain's tests (start-up
// design 2.7, pull request K3): items by service and account, a status code
// forced on each kind of call, a throw, and a load that fails. It records
// every call by name and keeps a copy of every secret it was offered, so a
// test can look for them in an exception. Nothing in it is ever printed.
internal sealed class FakeKeychainCalls : IMacKeychainCalls
{
    private readonly Dictionary<(string Service, string Account), byte[]> _items = [];

    // What WhyNotLoadable says: null when the framework loads.
    public string? WhyNot { get; set; }

    // When set, the call answers this status instead of looking.
    public int? CopyStatus { get; set; }

    public int? AddStatus { get; set; }

    public int? UpdateStatus { get; set; }

    // With CopyStatus forced, the data the call hands back anyway, so a test
    // shows that a failed lookup never passes data on.
    public byte[]? CopyDataAnyway { get; set; }

    // Thrown by every call, the load included.
    public Exception? Throws { get; set; }

    public List<string> Calls { get; } = [];

    public List<byte[]> Offered { get; } = [];

    public void Hold(string service, string account, byte[] secret) => _items[(service, account)] = [.. secret];

    public byte[]? Held(string service, string account) =>
        _items.TryGetValue((service, account), out byte[]? secret) ? [.. secret] : null;

    public string? WhyNotLoadable()
    {
        Calls.Add("load");
        return Throws is { } ex ? throw ex : WhyNot;
    }

    public int CopyPassword(string service, string account, out byte[]? secret)
    {
        Calls.Add("SecItemCopyMatching");
        secret = null;
        if (Throws is { } ex)
        {
            throw ex;
        }

        if (CopyStatus is int forced)
        {
            secret = CopyDataAnyway is null ? null : [.. CopyDataAnyway];
            return forced;
        }

        if (!_items.TryGetValue((service, account), out byte[]? held))
        {
            return MacKeychain.ItemNotFound;
        }

        secret = [.. held];
        return MacKeychain.Success;
    }

    public int AddPassword(string service, string account, byte[] secret)
    {
        Calls.Add("SecItemAdd");
        Offered.Add([.. secret]);
        if (Throws is { } ex)
        {
            throw ex;
        }

        if (AddStatus is int forced)
        {
            return forced;
        }

        if (_items.ContainsKey((service, account)))
        {
            return MacKeychain.DuplicateItem;
        }

        _items[(service, account)] = [.. secret];
        return MacKeychain.Success;
    }

    public int UpdatePassword(string service, string account, byte[] secret)
    {
        Calls.Add("SecItemUpdate");
        Offered.Add([.. secret]);
        if (Throws is { } ex)
        {
            throw ex;
        }

        if (UpdateStatus is int forced)
        {
            return forced;
        }

        if (!_items.ContainsKey((service, account)))
        {
            return MacKeychain.ItemNotFound;
        }

        _items[(service, account)] = [.. secret];
        return MacKeychain.Success;
    }

    public int DeletePassword(string service, string account)
    {
        Calls.Add("SecItemDelete");
        if (Throws is { } ex)
        {
            throw ex;
        }

        return _items.Remove((service, account)) ? MacKeychain.Success : MacKeychain.ItemNotFound;
    }
}
