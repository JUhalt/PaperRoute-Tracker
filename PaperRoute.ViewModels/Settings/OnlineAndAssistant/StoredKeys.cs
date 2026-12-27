using ManuscriptPipeline.Services;

namespace PaperRoute.ViewModels.Settings.OnlineAndAssistant;

// The stored keys of the Settings page (#435, build 20, SETTINGSONLINE),
// over the core's key store: the one file of the interface that may name it.
// The store is the one the online gate reads its keys from
// (OnlineAccess.KeyStore), so a key added here is the key a lookup sends, and
// a test that gives the gate a store in a temporary folder gives it to the
// page too. The store is taken on the caller's thread, where its folder is
// resolved, and read or written on a worker: the keyring's protector never
// waits on the interface thread, where a stored key would read as none and a
// new one could not be sealed (KeyringSecretProtector).
//
// The page calls KeepAsync, KeepForAsync and RemoveAsync only after the settings save that
// named the change succeeded, as today's Preferences does
// (SettingsForm.vb:2036-2068), so a library that cannot save its settings
// never changes a key.
public sealed class StoredKeys : IStoredKeys
{
    // Settings alone adds, replaces and removes a stored key, and only after the settings save that named the change succeeded (#435).
#pragma warning disable RS0030
    // The store's names for the three keys (ProtectedKeyStore.vb:16-20).
    public const string OpenAlex = ProtectedKeyStore.OpenAlex;
    public const string Claude = ProtectedKeyStore.Anthropic;
    public const string Server = ProtectedKeyStore.AssistantEndpoint;

    // One word of 8 to 200 printable characters, the store's own rule.
    public static bool IsPlausible(string? value) => ProtectedKeyStore.IsPlausibleKey(value);

    public Task<StoredKeyStates> ReadAsync()
    {
        ProtectedKeyStore store = OnlineAccess.KeyStore();
        return Task.Run(() => Read(store));
    }

    public Task KeepAsync(string name, string key)
    {
        ProtectedKeyStore store = OnlineAccess.KeyStore();
        return Task.Run(() => store.Save(name, key));
    }

    public Task KeepForAsync(string name, string origin, string key)
    {
        ProtectedKeyStore store = OnlineAccess.KeyStore();
        return Task.Run(() => store.SaveFor(name, origin, key));
    }

    public Task RemoveAsync(string name)
    {
        ProtectedKeyStore store = OnlineAccess.KeyStore();
        return Task.Run(() => store.Remove(name));
    }

    private static StoredKeyStates Read(ProtectedKeyStore store)
    {
        var states = new StoredKeyStates(Has(store, OpenAlex), Has(store, Claude), Has(store, Server), OriginOf(store, Server));
        return states with
        {
            OpenAlexUnread = !states.OpenAlex && store.HasFile(OpenAlex),
            ClaudeUnread = !states.Claude && store.HasFile(Claude),
            ServerUnread = !states.Server && store.HasFile(Server),
        };
    }

    // A key file that cannot be read holds no key to send
    // (SettingsForm.vb:1637-1647); Read says that the file is there.
    private static bool Has(ProtectedKeyStore store, string name)
    {
        try
        {
            return store.HasKey(name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string OriginOf(ProtectedKeyStore store, string name)
    {
        try
        {
            return store.OriginOf(name) ?? string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }
#pragma warning restore RS0030
}
