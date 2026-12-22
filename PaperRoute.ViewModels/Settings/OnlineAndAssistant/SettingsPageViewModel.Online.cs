using ManuscriptPipeline.Models;
using PaperRoute.ViewModels.Settings.OnlineAndAssistant;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Settings;

// The Settings page's Online services and AI assistant tabs (#435, build 20,
// SETTINGSONLINE): the page's members for them. Online holds both tabs'
// values as part of the page's one copy (Fill, ApplyTo and SaveAsync call
// it); this file reads the stored keys, keeps the copy's Work offline in
// step with the rail's Work Offline, and tells the tabs whether the library
// may be written to.
public sealed partial class SettingsPageViewModel
{
    private readonly IStoredKeys _keys;

    // The last read of the key store that was started, and its number: a
    // read that a later read or a save's key changes overtook shows nothing.
    private Task _keysRead = Task.CompletedTask;
    private int _keyReads;

    // Work offline as the session's settings last held it, so that only a
    // change made elsewhere (the rail's Work Offline) moves the copy.
    private bool _workOfflineSeen;

    // Both tabs: Work offline, the services, the OpenAlex key, and the
    // assistant with its keys and Test Connection.
    public OnlineSettingsViewModel Online { get; } = new();

    // Raised when a save is refused for a field of the AI assistant tab, or
    // for a key typed that cannot be added: the view gives that field the
    // keyboard, on the tab Save has just selected.
    public event EventHandler<string>? FieldProblemShown;

    // Completes when the stored keys read last have been shown (tests wait
    // for it; the page never does).
    internal Task KeysRead => _keysRead;

    private void FillOnline(AppSettings settings, bool keepKeys)
    {
        Online.Fill(settings, keepKeys);
        SeeOnline(settings);
    }

    // What the settings hold now that is not part of the copy.
    private void SeeOnline(AppSettings settings)
    {
        Online.SettingsWereUnreadable = _services.Session.SettingsWereUnreadable;
        _workOfflineSeen = settings.OnlineServices?.WorkOffline ?? false;
    }

    // Reads which keys are stored, off the interface thread, and shows them
    // when the read comes back. Until then each row says "Not added".
    private void ReadKeys() => _keysRead = ReadKeysAsync(++_keyReads);

    private async Task ReadKeysAsync(int read)
    {
        StoredKeyStates states;
        try
        {
            // The read comes back to the interface thread. A page made where
            // no thread can be come back to (outside a window) waits for the
            // read instead, so nothing reaches the page from a worker.
            Task<StoredKeyStates> reading = _keys.ReadAsync();
            states = SynchronizationContext.Current is null ? reading.GetAwaiter().GetResult() : await reading;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A store that cannot be read holds no key the page can show.
            return;
        }

        if (read == _keyReads)
        {
            Online.ShowStored(states);
        }
    }

    // The gate was configured again. When that is because Work offline
    // changed in the settings while the page shows (the rail's Work Offline
    // saves it at once), the copy follows, so a later Save does not write
    // the old choice back. The page's own save is not such a change.
    private void OnGateChanged(object? sender, EventArgs e)
    {
        if (!IsLoaded || IsSaving)
        {
            return;
        }

        // The rail's save writes a settings file that could not be read again.
        Online.SettingsWereUnreadable = _services.Session.SettingsWereUnreadable;
        bool now = _services.Session.Settings.OnlineServices?.WorkOffline ?? false;
        if (now != _workOfflineSeen)
        {
            _workOfflineSeen = now;
            Online.FollowWorkOffline(now);
        }
    }

    // A library that cannot save its settings changes no key, and both tabs
    // say why nothing changed there is saved, or not now (LibraryWrites).
    private void ShowOnlineWrites() =>
        Online.ShowWrites(LibraryWrites.MayWrite(_services.Session), LibraryWrites.WhyNotNow(_services));
}
