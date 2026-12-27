using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Settings;

// A library held in memory whose settings save answers as a test says, and
// that records each save: the settings' values at that moment. Nothing is
// written. Its busy flag is raised as the real session raises it
// (StateChanged), so the shell's LibraryBusy follows it.
internal sealed class SettingsSession : ILibrarySession
{
    public SettingsSession(AppSettings? settings = null) => Settings = settings ?? new AppSettings();

    public LibraryKind Kind => LibraryKind.Example;

    public bool IsReadOnly { get; set; }

    public DateTime Today => Papers.Today;

    public LibrarySnapshot? Snapshot => null;

    public IReadOnlyList<Manuscript> Manuscripts => [];

    public AuthorLibraryData? AuthorLibrary => null;

    public AuthorLibrarySearchIndex SearchIndex { get; } = new(null);

    public AppSettings Settings { get; set; }

    public string StartupNotice => string.Empty;

    // What SaveSettingsAsync answers when the kind may save.
    public bool SaveAnswer { get; set; } = true;

    // Runs inside the save, before it answers: a load replacing the settings, say.
    public Action? DuringSave { get; set; }

    // The settings as each save found them.
    public List<AppSettings> Saves { get; } = [];

    public event EventHandler? LibraryChanged;

    public event EventHandler? StateChanged;

    public bool IsWorking { get; private set; }

    public bool SaveFailed => false;

    public int ChangedHandlers => LibraryChanged?.GetInvocationList().Length ?? 0;

    public void RaiseChanged() => LibraryChanged?.Invoke(this, EventArgs.Empty);

    public void SetWorking(bool working)
    {
        IsWorking = working;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task<bool> SaveSettingsAsync()
    {
        if (IsReadOnly)
        {
            return Task.FromResult(false);
        }

        Saves.Add(SettingsCopy.Of(Settings));
        DuringSave?.Invoke();
        return Task.FromResult(SaveAnswer);
    }

    public Task<bool> LoadAsync(CancellationToken cancel)
    {
        RaiseChanged();
        return Task.FromResult(true);
    }

    public Task<SaveOutcome> SaveAsync(CancellationToken cancel) => Task.FromResult(SaveOutcome.Refused);

    public bool WaitForWork() => false;

    public void Dispose()
    {
        LibraryChanged = null;
        StateChanged = null;
    }
}

// The values the two built tabs write, copied, so a test compares them.
internal static class SettingsCopy
{
    public static AppSettings Of(AppSettings settings) => new()
    {
        Appearance = settings.Appearance,
        FileDrawerSuggestionThreshold = settings.FileDrawerSuggestionThreshold,
        LongReviewThresholdDays = settings.LongReviewThresholdDays,
        RevisionWarningDays = settings.RevisionWarningDays,
        RecentRejectionThresholdDays = settings.RecentRejectionThresholdDays,
        ReminderNotificationsEnabled = settings.ReminderNotificationsEnabled,
        ReminderNotificationDaysAhead = settings.ReminderNotificationDaysAhead,
        LastReminderNotificationDate = settings.LastReminderNotificationDate,
        UpdateChannel = settings.UpdateChannel,
        CheckForUpdatesAutomatically = settings.CheckForUpdatesAutomatically,
        NavigationCollapsed = settings.NavigationCollapsed,
    };

    // The values in one line, for an assertion's message and comparison.
    public static string Line(AppSettings settings) =>
        $"{settings.Appearance}, drawer {settings.FileDrawerSuggestionThreshold}, long {settings.LongReviewThresholdDays}, " +
        $"revision {settings.RevisionWarningDays}, rejection {settings.RecentRejectionThresholdDays}, " +
        $"reminders {settings.ReminderNotificationsEnabled} {settings.ReminderNotificationDaysAhead}, " +
        $"{settings.UpdateChannel}, check {settings.CheckForUpdatesAutomatically}";
}

// The Settings page as the shell makes it: from the standard catalog's row,
// through a navigator over the session, shown after the Board.
internal sealed class SettingsHarness
{
    public SettingsHarness(ILibrarySession session, string? section = null, ShortcutNames? names = null)
        : this(session, section, names, throughTheNavigator: true)
    {
    }

    private SettingsHarness(ILibrarySession session, string? section, ShortcutNames? names, bool throughTheNavigator)
    {
        Session = session;
        Navigator = new Navigator(PageCatalog.Standard, session, Notices, new QueuedUiDispatcher(), new ManualDebouncer(), names);
        if (!throughTheNavigator)
        {
            Page = new SettingsPageViewModel(Navigator.Services);
            Page.Shown(new PageRequest(PageKey.Settings, Section: section));
            return;
        }

        Assert.IsTrue(Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult(), "The Board did not show.");
        Assert.IsTrue(Navigator.GoAsync(new PageRequest(PageKey.Settings, Section: section)).GetAwaiter().GetResult(), "Settings did not show.");
        Page = Navigator.CurrentPage as SettingsPageViewModel
            ?? throw new AssertFailedException($"The catalog made {Navigator.CurrentPage?.GetType().Name}, not the Settings page.");
    }

    // The page shown while library work runs. The navigator refuses every
    // move while the library works (library save window design W-3), so the
    // page is made and shown as the surface catalog does it (SettingsSurfaces).
    public static SettingsHarness ShownWhileTheLibraryIsBusy(ILibrarySession session) =>
        new(session, section: null, names: null, throughTheNavigator: false);

    public ILibrarySession Session { get; }

    public NoticeLog Notices { get; } = new();

    public Navigator Navigator { get; }

    public SettingsPageViewModel Page { get; }

    public void Save() => Page.SaveAsync().GetAwaiter().GetResult();
}

// The pages the harness's catalog shows (TargetSurfaceCatalog): the
// Settings page over a library, opened at a tab, as the shell would open it.
internal static class SettingsSurfaces
{
    public static SettingsPageViewModel Model(ILibrarySession session, string section)
    {
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        var page = new SettingsPageViewModel(navigator.Services);
        page.Shown(new PageRequest(PageKey.Settings, Section: section));
        return page;
    }

    public static Desktop.Settings.SettingsPageView View(ILibrarySession? session, string section) =>
        new() { DataContext = Model(session ?? throw new InvalidOperationException("The Settings page needs a library."), section) };
}
