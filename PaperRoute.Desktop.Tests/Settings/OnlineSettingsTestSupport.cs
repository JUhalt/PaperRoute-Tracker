using System.Net;
using System.Text;
using Avalonia.Controls;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Platform;
using PaperRoute.Desktop.Settings;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Settings.OnlineAndAssistant;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Settings;

// The made-up keys the tests of Online services and AI assistant add (#435,
// build 20, SETTINGSONLINE). None is a key of any service: each is a word the
// key store's own rule accepts (one word of 8 to 200 printable characters).
internal static class MadeUpKeys
{
    public const string OpenAlex = "made-up-openalex-key-000111";
    public const string OpenAlexAgain = "made-up-openalex-key-000444";
    public const string Claude = "made-up-claude-key-000222";
    public const string Server = "made-up-server-key-000333";
}

// Stored keys held in memory: what the page asked of the key store, and what
// it would then hold. A test names a failure for the next add or remove.
// Calls never holds a key, only the name of the key each call was for.
internal sealed class MemoryStoredKeys : IStoredKeys
{
    private readonly Dictionary<string, (string Origin, string Key)> _held = new(StringComparer.Ordinal);

    // Thrown by every add, or by every remove, when set.
    public Exception? SaveFailure { get; set; }

    public Exception? RemoveFailure { get; set; }

    // A read of the store ends once this has: a keyring still being asked.
    public Task Asked { get; set; } = Task.CompletedTask;

    public List<string> Calls { get; } = [];

    // The names of keys that are held and cannot be read now.
    public HashSet<string> Unread { get; } = new(StringComparer.Ordinal);

    public bool Has(string name) => _held.ContainsKey(name);

    public string KeyOf(string name) => _held.TryGetValue(name, out (string Origin, string Key) held) ? held.Key : string.Empty;

    public string OriginOf(string name) => _held.TryGetValue(name, out (string Origin, string Key) held) ? held.Origin : string.Empty;

    public MemoryStoredKeys Holding(string name, string key, string origin = "")
    {
        _held[name] = (origin, key);
        return this;
    }

    public async Task<StoredKeyStates> ReadAsync()
    {
        Calls.Add("read");
        await Asked.ConfigureAwait(false);
        return new StoredKeyStates(Reads(StoredKeys.OpenAlex), Reads(StoredKeys.Claude), Reads(StoredKeys.Server), Reads(StoredKeys.Server) ? OriginOf(StoredKeys.Server) : string.Empty)
        {
            OpenAlexUnread = Has(StoredKeys.OpenAlex) && !Reads(StoredKeys.OpenAlex),
            ClaudeUnread = Has(StoredKeys.Claude) && !Reads(StoredKeys.Claude),
            ServerUnread = Has(StoredKeys.Server) && !Reads(StoredKeys.Server),
        };
    }

    public Task KeepAsync(string name, string key) => Add("save " + name, name, string.Empty, key);

    public Task KeepForAsync(string name, string origin, string key) => Add("save " + name + " for " + origin, name, origin, key);

    public Task RemoveAsync(string name)
    {
        Calls.Add("remove " + name);
        if (RemoveFailure is not null)
        {
            return Task.FromException(RemoveFailure);
        }

        _held.Remove(name);
        return Task.CompletedTask;
    }

    private bool Reads(string name) => Has(name) && !Unread.Contains(name);

    private Task Add(string call, string name, string origin, string key)
    {
        Calls.Add(call);
        if (SaveFailure is not null)
        {
            return Task.FromException(SaveFailure);
        }

        _held[name] = (origin, key);
        Unread.Remove(name);
        return Task.CompletedTask;
    }
}

// The network under the online gate for a Test Connection (the gate's
// InnerHandlerFactory): answers as a test says and keeps each request's first
// line and the key it carried. Nothing leaves the process.
internal sealed class FakeModelServer : HttpMessageHandler
{
    private readonly List<string> _requests = [];
    private readonly List<string> _keys = [];

    public Func<HttpRequestMessage, HttpResponseMessage> Answer { get; set; } = _ => Models();

    // "GET http://localhost:11434/v1/models", one for each request.
    public IReadOnlyList<string> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    // The key each request carried (a bearer, or x-api-key), or empty.
    public IReadOnlyList<string> Keys
    {
        get
        {
            lock (_requests)
            {
                return [.. _keys];
            }
        }
    }

    public static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    // {"object":"list","data":[{"id":"llama3.1:latest"}]}, as a compatible server lists its models.
    public static HttpResponseMessage Models(params string[] names) =>
        Json("{\"object\":\"list\",\"data\":[" + string.Join(",", names.Select(name => "{\"id\":\"" + name + "\"}")) + "]}");

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (_requests)
        {
            _requests.Add(request.Method + " " + request.RequestUri);
            _keys.Add(request.Headers.Authorization?.Parameter
                ?? (request.Headers.TryGetValues("x-api-key", out IEnumerable<string>? values) ? values.First() : string.Empty));
        }

        return Task.FromResult(Answer(request));
    }
}

// The Settings page over a library, made as the catalog makes it but with
// the stored keys a test gives (the page's second constructor), and shown.
// With no keys given the page reads the key store the online gate reads,
// which each test points at a folder of its own (OnlineAccess.KeyStoreFactory).
internal sealed class OnlineSettingsHarness
{
    public OnlineSettingsHarness(ILibrarySession session, IStoredKeys? keys = null, string? section = null)
    {
        Session = session;
        Navigator = new Navigator(PageCatalog.Standard, session, Notices, Posts, new ManualDebouncer());
        Page = keys is null ? new SettingsPageViewModel(Navigator.Services) : new SettingsPageViewModel(Navigator.Services, keys);
        Page.Shown(new PageRequest(PageKey.Settings, Section: section));
    }

    public ILibrarySession Session { get; }

    public NoticeLog Notices { get; } = new();

    public QueuedUiDispatcher Posts { get; } = new();

    public Navigator Navigator { get; }

    public SettingsPageViewModel Page { get; }

    public OnlineSettingsViewModel Online => Page.Online;

    public OnlineGate Gate => Navigator.Services.Online;

    public string LastNotice => Notices.Notices.Count > 0 ? Notices.Notices[^1] : string.Empty;

    public void Save() => Page.SaveAsync().GetAwaiter().GetResult();

    // Opens a key's panel, types the key and chooses Add Key: the key then
    // waits for Save.
    public static void Add(KeyRowViewModel row, string key)
    {
        Assert.IsTrue(row.BeginEntryCommand.CanExecute(null), "The " + row.Words.DisplayName + " key cannot be added now.");
        row.BeginEntryCommand.Execute(null);
        row.EntryText = key;
        Assert.IsTrue(row.AddEntryCommand.CanExecute(null), "Add Key is off for a key the store would keep.");
        row.AddEntryCommand.Execute(null);
    }
}

// The surfaces' catalog entries (TargetSurfaceCatalog): the Settings page on
// its Online services tab and on its AI assistant tab, over stored keys held
// in memory, so no sweep reads a key store.
internal static class OnlineSettingsSurfaces
{
    // The page as the rail's Settings opens it.
    public static Control AsOpened(ILibrarySession? session) =>
        View(session, SettingsPageViewModel.GeneralSection, new MemoryStoredKeys(), _ => { });

    // Online services as a person first sees it: every service on, no key.
    public static Control OnlineServices(ILibrarySession? session) =>
        View(session, SettingsPageViewModel.OnlineSection, new MemoryStoredKeys(), _ => { });

    // Work offline ticked: every switch is off and keeps its choice, and a
    // stored OpenAlex key shows Replace and Remove; two rows are open.
    public static Control WorkingOffline(ILibrarySession? session) =>
        View(session, SettingsPageViewModel.OnlineSection, new MemoryStoredKeys().Holding(StoredKeys.OpenAlex, MadeUpKeys.OpenAlex), page =>
        {
            page.Online.Services[1].IsOn = false;
            page.Online.Services[1].IsOpen = true;
            page.Online.Services[7].IsOpen = true;
            page.Online.WorkOffline = true;
        });

    // The OpenAlex key's panel open, with a text that is no key in its box.
    public static Control KeyEntry(ILibrarySession? session) =>
        View(session, SettingsPageViewModel.OnlineSection, new MemoryStoredKeys(), page =>
        {
            page.Online.OpenAlexKey.BeginEntryCommand.Execute(null);
            page.Online.OpenAlexKey.EntryText = "two words";
        });

    // The AI assistant as it starts: off, with every choice under it off.
    public static Control AssistantOff(ILibrarySession? session) =>
        View(session, SettingsPageViewModel.AssistantSection, new MemoryStoredKeys(), _ => { });

    // Turned on with Claude and a stored key: the server's part is off.
    public static Control AssistantClaude(ILibrarySession? session) =>
        View(session, SettingsPageViewModel.AssistantSection, new MemoryStoredKeys().Holding(StoredKeys.Claude, MadeUpKeys.Claude), page =>
        {
            page.Online.AssistantEnabled = true;
            page.Online.TestResult = "Connected. Claude accepted your key, and your account can use claude-opus-5-5.";
        });

    // Turned on with a server at an address Save refuses and a Test
    // Connection warning: both warning lines show, and Claude's part is off.
    public static Control AssistantServer(ILibrarySession? session) =>
        View(session, SettingsPageViewModel.AssistantSection, new MemoryStoredKeys(), page =>
        {
            page.Online.AssistantEnabled = true;
            page.Online.IsCompatible = true;
            page.Online.EndpointModel = "llama3.1";
            page.Online.Endpoint = "http://example.org/v1";
            page.Online.TestResult = "The server at localhost:11434 is running, but lists no models. Load or download one on it first.";
            page.Online.TestResultIsWarning = true;
        });

    private static SettingsPageView View(ILibrarySession? session, string section, IStoredKeys keys, Action<SettingsPageViewModel> change)
    {
        var navigator = new Navigator(
            PageCatalog.Standard,
            session ?? throw new InvalidOperationException("The Settings page needs a library."),
            new NoticeLog(),
            new QueuedUiDispatcher(),
            new ManualDebouncer());
        var page = new SettingsPageViewModel(navigator.Services, keys);
        page.Shown(new PageRequest(PageKey.Settings, Section: section));
        change(page);
        return new SettingsPageView { DataContext = page };
    }
}

// The base of the tests of Online services and AI assistant: the online
// gate, which is process-wide, is reset before and after each test, and is
// given a key store of the test's own, the core's store over a folder under
// the test's temporary root, sealed with a key made in memory for the test
// (SessionKeyProtector), so no test reads or writes this computer's key
// store or its keyring. The page's own StoredKeys reads the same store
// (OnlineAccess.KeyStore), as the app's does.
public abstract class KeyStoreDoubleTests : StorageCheckedTests
{
    // The test's temporary root: the example's folders and the key store's.
    protected string Root { get; private set; } = string.Empty;

    [TestInitialize]
    public void GiveTheGateAKeyStoreOfItsOwn()
    {
        OnlineAccess.ResetForTests();
        Root = Path.Combine(Path.GetTempPath(), "PaperRoute-OnlineSettings-" + Guid.NewGuid().ToString("N"));
        string folder = Path.Combine(Root, "keys-double");
        Directory.CreateDirectory(folder);
        var protector = new SessionKeyProtector();
        OnlineAccess.KeyStoreFactory = () => new ProtectedKeyStore(folder, protector);
    }

    [TestCleanup]
    public void ResetTheGate()
    {
        OnlineAccess.ResetForTests();
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    // The key store the gate reads now: the test's own.
    protected static ProtectedKeyStore Store() => OnlineAccess.KeyStore();

    // The example library under the test's root, loaded; written at the
    // first call.
    protected DiskLibrarySession OpenExample()
    {
        if (!Directory.Exists(Path.Combine(Root, "data")))
        {
            LargeLibraryFixture.WriteExample(Root);
        }

        var session = new DiskLibrarySession(
            Path.Combine(Root, "data"),
            Path.Combine(Root, "library"),
            Root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // Every file under the test's root, the settings file and the key
    // store's sealed files included, that holds one of the keys as text.
    protected IReadOnlyList<string> FilesHolding(params string[] keys)
    {
        var found = new List<string>();
        foreach (string file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
        {
            byte[] bytes = File.ReadAllBytes(file);
            foreach (string key in keys)
            {
                if (bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(key)) >= 0 || bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(key)) >= 0)
                {
                    found.Add(Path.GetRelativePath(Root, file));
                }
            }
        }

        return found;
    }
}
