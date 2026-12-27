namespace PaperRoute.ViewModels.Settings.OnlineAndAssistant;

// The words of one key's row and of its entry panel (#435, build 20,
// SETTINGSONLINE): today's key rows (SettingsForm.vb:71-73, 1692-1740) and
// today's Add Key windows (OpenAlexKeyForm.vb, ApiKeyForm.vb), word for
// word. Today's windows say a key is kept "for your Windows account"; Linux
// and macOS have no Windows account, and say "for your account" (the way
// ReminderWords names no Windows notification there).
public sealed record KeyWords(
    string DisplayName,
    string AddText,
    string ReplaceText,
    string RemoveText,
    string PanelTitle,
    string BoxName,
    string Intro,
    string Privacy,
    string Noun,
    string LinkText,
    string LinkAddress)
{
    // The words on every key panel (ApiKeyForm.vb:125-148).
    public const string KeyLabel = "Key";
    public const string ShowText = "Show";
    public const string AddKeyText = "Add Key";
    public const string CancelText = "Cancel";

    // Today's four states of a key (KeyRow.Refresh, SettingsForm.vb:1730-1738).
    public const string WillBeAdded = "Will be added when you save";
    public const string WillBeRemoved = "Will be removed when you save";
    public const string WillBeRemovedOutdated = "Will be removed when you save: it wasn't added for this address";
    public const string Added = "Added";
    public const string NotAdded = "Not added";

    // A key is kept but cannot be read now. 1.0 says "Not added" there; on
    // Linux and macOS a locked keyring makes it an everyday case.
    public const string CannotBeRead = "Added, but PaperRoute can't read it now";

    // Today's hints (ApiKeyForm.HintFor, :191-200).
    public const string OneWordHint = "A key is one word, without spaces, line breaks, or accented letters.";

    // The longest key the store keeps (ProtectedKeyStore.IsPlausibleKey).
    private const int LongestKey = 200;

    public bool HasLink => LinkAddress.Length > 0;

    public static KeyWords OpenAlex(bool windows) => new(
        "OpenAlex",
        "Add Key...",
        "Replace Key...",
        "Remove Key",
        "Add OpenAlex Key",
        "OpenAlex key",
        "A free OpenAlex key raises OpenAlex's daily allowance tenfold. Sign in at openalex.org, copy your key from Settings > API, and paste it here.",
        ForSystem("PaperRoute keeps it encrypted on this computer, for your Windows account only, and sends it only to api.openalex.org. It is never in your backups or exports.", windows),
        "an OpenAlex key",
        "Open openalex.org/settings/api",
        "https://openalex.org/settings/api");

    public static KeyWords Claude(bool windows) => new(
        "Claude",
        "Add Claude Key...",
        "Replace Claude Key...",
        "Remove Claude Key",
        "Add Claude Key",
        "Claude key",
        "Paste an API key from your Anthropic account. Anthropic charges that account for what the assistant uses.",
        ForSystem("PaperRoute keeps your Anthropic key encrypted for your Windows account, sends it only to api.anthropic.com in a request header, and never puts it in backups, exports, or Diagnostics.", windows),
        "an Anthropic key",
        "Open console.anthropic.com/settings/keys",
        AnthropicKeyPage);

    public static KeyWords Server(bool windows) => new(
        "server",
        "Add Server Key...",
        "Replace Server Key...",
        "Remove Server Key",
        "Add Server Key",
        "Server key",
        "Paste the key your server gave you, if it needs one. A model on this computer usually doesn't.",
        ForSystem("PaperRoute sends it only to the address you set, and only while that address stays the same. It keeps the key encrypted for your Windows account and never puts it in backups, exports, or Diagnostics.", windows),
        "a server key",
        string.Empty,
        string.Empty);

    // Where an Anthropic key is made (ApiKeyForm.AnthropicKeyPage).
    public const string AnthropicKeyPage = "https://console.anthropic.com/settings/keys";

    // What the panel says about the text typed, trimmed as today's window
    // trims it: nothing for an empty box or a key the store would keep.
    public static string HintFor(string? value, string noun)
    {
        string text = (value ?? string.Empty).Trim();
        if (text.Length == 0 || StoredKeys.IsPlausible(text))
        {
            return string.Empty;
        }

        if (text.Any(character => character <= ' ' || character > '~'))
        {
            return OneWordHint;
        }

        return text.Length > LongestKey ? "That's longer than " + noun + ". Copy just the key." : string.Empty;
    }

    private static string ForSystem(string text, bool windows) =>
        windows ? text : text.Replace("your Windows account", "your account", StringComparison.Ordinal);
}
