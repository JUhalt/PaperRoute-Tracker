namespace PaperRoute.ViewModels.Settings.OnlineAndAssistant;

// Which keys the key store holds (#435, build 20, SETTINGSONLINE): whether
// each of the three is stored, and the address the server key was added for
// (today's HasStoredKey and StoredKeyOrigin, SettingsForm.vb:1637-1663).
// Never a key itself: nothing reads one back for the page.
public sealed record StoredKeyStates(bool OpenAlex, bool Claude, bool Server, string ServerOrigin)
{
    public static StoredKeyStates None { get; } = new(false, false, false, string.Empty);

    // A key that is kept but cannot be read now: a locked keyring, or a key
    // kept by another account. No lookup can send it.
    public bool OpenAlexUnread { get; init; }

    public bool ClaudeUnread { get; init; }

    public bool ServerUnread { get; init; }
}

// The stored keys as the Settings page uses them: read which are stored,
// add or replace one, remove one. The app's is StoredKeys, over the key
// store the online gate reads; a test gives one held in memory. Every member
// may be called on the interface thread and does its work off it, as the
// keyring is never waited for there (KeyringSecretProtector).
public interface IStoredKeys
{
    Task<StoredKeyStates> ReadAsync();

    // Adds or replaces a key (the OpenAlex key, the Claude key).
    Task KeepAsync(string name, string key);

    // Adds or replaces a key with the address it is for (the server key).
    Task KeepForAsync(string name, string origin, string key);

    Task RemoveAsync(string name);
}
