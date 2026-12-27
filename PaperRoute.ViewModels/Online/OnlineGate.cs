using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Online;

// The new interface's one caller of the core's gate (Stage panel design 2.6,
// ST1). OnlineAccess is process-wide: every request of every lookup passes it
// (OnlineAccess.vb:133-137), and it refuses one when Work offline is on, when
// its service is turned off, or when the assistant is not set up. It knows
// the person's choices only through Configure, which nothing in the new
// interface called before this class, so a lookup there would have ignored
// them. This class configures the gate from the session's settings when it is
// made and again on every LibraryChanged (a load replaces Settings; Configure
// only copies them under a lock, OnlineAccess.vb:165-187, so this is cheap),
// and after the one settings save the Stage panels use (SaveSettingsAsync).
// Each time it raises Changed, so an open panel or the shell's Online button
// (B12) can read the reasons again. B12 reads this class and adds no second
// caller of Configure. One instance, made by the Navigator with the services
// every page is given; used on the interface thread, as the session is.
public sealed class OnlineGate
{
    private readonly ILibrarySession _session;

    public OnlineGate(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _session.LibraryChanged += OnLibraryChanged;
        Configure();
    }

    // Raised on the caller's thread each time the gate has been configured
    // again: after each load or library save, and after SaveSettingsAsync.
    public event EventHandler? Changed;

    // Raised on the caller's thread after SaveSettingsAsync has written the
    // settings, once the gate follows them: the Board renders again on it, as
    // today's window rendered after Preferences' OK (Form1.vb:5017), so new
    // thresholds reach it with no library change.
    public event EventHandler? SettingsSaved;

    // Whether Work offline is on, as the gate holds it now.
    public bool IsWorkingOffline => OnlineAccess.IsWorkingOffline;

    // Why the service may not be used now, or null when it may.
    public OnlineBlockReason? BlockReason(string serviceId) => OnlineAccess.BlockReason(serviceId);

    public bool IsAllowed(string serviceId) => OnlineAccess.IsAllowed(serviceId);

    // Today's sentence for why the service may not be used now (the one an
    // OnlineServiceBlockedException carries), or null when it may.
    public string? BlockedMessage(string serviceId)
    {
        OnlineBlockReason? reason = OnlineAccess.BlockReason(serviceId);
        return reason is { } blocked
            ? OnlineAccess.BlockedMessage(OnlineServiceCatalog.Find(serviceId), blocked)
            : null;
    }

    // Writes the session's Settings, as changed in memory by the caller (the
    // Stage's "Don't ask again", later the Online services choices), then
    // configures the gate from them and raises Changed. The gate follows the
    // change even when the save writes nothing (a snapshot cannot save its
    // settings), so the choice lasts for the session there. Returns the
    // session's answer: true when the settings were written.
    public async Task<bool> SaveSettingsAsync()
    {
        bool saved = await _session.SaveSettingsAsync();
        Configure();
        if (saved)
        {
            SettingsSaved?.Invoke(this, EventArgs.Empty);
        }

        return saved;
    }

    // == "Don't ask again" (#422, build 7, STAGEFILL) ==
    // Keeps one "feature|address" an assistant feature no longer asks about
    // before it sends (AssistantSettings.ConfirmedUses), then saves as above.
    public Task<bool> KeepConfirmedUseAsync(string use)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(use);
        List<string> kept = _session.Settings.OnlineServices.Assistant.ConfirmedUses;
        if (!kept.Contains(use, StringComparer.Ordinal))
        {
            kept.Add(use);
        }

        return SaveSettingsAsync();
    }

    // == Settings' refused save (#435, build 20, SETTINGSONLINE) ==
    // Configures the gate again from the session's settings as they are now,
    // and raises Changed. The Settings page calls it after a save that wrote
    // nothing put the settings back as they were: SaveSettingsAsync had
    // configured the gate from the page's copy, which nothing saved.
    public void FollowSettings() => Configure();

    private void OnLibraryChanged(object? sender, EventArgs e) => Configure();

    private void Configure()
    {
        OnlineAccess.Configure(_session.Settings.OnlineServices);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
