using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Models;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings.OnlineAndAssistant;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Settings;

// The Settings page (#375, #435): today's Preferences window
// (SettingsForm.vb), made a page at the rail's foot with four tabs:
// General (Appearance, File Drawer, Updates, and Backup and
// Restore from 1.0.x's Settings menu) and Attention & reminders (Needs Attention; Reminders & Windows Notifications); Online
// services and AI assistant are the page's Online (OnlineAndAssistant/,
// build 20, SETTINGSONLINE), part of the same copy and the same Save.
//
// What it keeps from today's window: the same words, ranges and defaults
// (LoadValues, :1796-1871; ApplyTo, :1892-1970); one Save for every tab,
// written from a copy so that a failed save changes nothing PaperRoute is
// using (SaveSettings, :1995-2034); Cancel drops the copy; unsaved changes
// are never left behind unseen (the dialog was modal; the page refuses a
// leave and offers Save or Discard, CanLeaveAsync). What changes:
// the page is made afresh on each visit (the catalog's Settings row is not
// kept), so it remembers nothing of the last; a link's section selects a
// tab where the window scrolled to a card (OnShown, :149-163); a theme
// change shows at once once saved, where the window offered a restart
// (Form1.vb:5022-5040); a value that cannot be saved is named beside its
// box, and Save selects its tab.
public sealed partial class SettingsPageViewModel : ObservableObject, IPage, ISavingPage
{
    // The page's title, its catalog row's label.
    public const string PageTitle = "Settings";

    // The sections a PageRequest names a tab by. Online is the rail's
    // (ShellViewModel.OnlineSection); Assistant is today's showAssistant
    // (SettingsForm.vb:128), which nothing calls yet (inventory note 7).
    public const string GeneralSection = "General";
    public const string AttentionSection = "Attention";
    public const string OnlineSection = ShellViewModel.OnlineSection;
    public const string AssistantSection = "Assistant";

    // The two update channels, in today's order (SettingsForm.vb:696-702).
    public const string StableChannel = "Stable";
    public const string PreviewChannel = "Preview";

    // Today's help lines, word for word, but the theme's, which no longer waits
    // for a restart (SettingsForm.vb:396, 558).
    public const string AppearanceHelp = "Theme changes take effect when you save.";
    // The reminder card's words on this system (ReminderWords): Windows
    // keeps today's.
    public static ReminderWords Reminders { get; } = ReminderWords.ForThisSystem();

    public static string RemindersTitle => Reminders.Title;

    public static string RemindersShowAtStart => Reminders.ShowAtStart;

    public static string RemindersHelp => Reminders.Help;

    // What a save says in the status line: today's words, with "settings"
    // for today's "preferences", as the page is named Settings here (its
    // Save's tooltip and the unsaved notice below say the same).
    public const string SavedNotice = "Settings saved.";
    public const string FailedNotice = "PaperRoute could not save the settings.";
    public const string ReadOnlyNotice = "PaperRoute did not save the settings: this library is read-only, and nothing changed here is saved.";
    public const string RefusedNoticeStart = "PaperRoute did not save the settings. ";

    // The notice a leave with unsaved changes shows, and its two buttons.
    // Today's Preferences was a dialog: nothing else in the window could be
    // reached until Save or Cancel closed it, so its changes were never left
    // behind unseen. The page stays instead and asks for one of the two.
    public const string UnsavedNoticeKey = "Settings.Unsaved";
    public const string UnsavedNotice = "Your changes to the settings are not saved. Save them, or discard them, before you leave Settings.";
    public const string SaveActionLabel = "Save";
    public const string DiscardActionLabel = "Discard";

    private readonly ShellServices _services;

    // The unsaved-changes notice is in the strip.
    private bool _unsavedShown;

    // Whether the page listens to the session and the busy flag: while it is
    // shown only, so a page left holds no handler (IPage.Hidden).
    private bool _listening;

    // Set while the copy is filled from the settings, so filling it is no edit.
    private bool _filling;

    // How many edits the person made: a save that ends after another one
    // keeps the copy, so nothing typed while it ran is lost.
    private int _edits;

    private bool _canSave;

    // The tab shown.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedTab))]
    private int _selectedTabIndex;

    // The copy has been read from the session's settings.
    [ObservableProperty]
    private bool _isLoaded;

    // A save runs.
    [ObservableProperty]
    private bool _isSaving;

    // The copy differs from what was read or last saved.
    [ObservableProperty]
    private bool _isEdited;

    // General: Appearance (SettingsForm.vb:363-411), today's radio buttons.
    [ObservableProperty]
    private AppAppearance _appearance;

    // General: Updates (:646-738).
    [ObservableProperty]
    private int _updateChannelIndex;

    [ObservableProperty]
    private bool _checkForUpdatesAutomatically;

    // Attention & reminders: Reminders & Windows Notifications (:473-581).
    [ObservableProperty]
    private bool _reminderNotificationsEnabled;

    public SettingsPageViewModel(ShellServices services)
        : this(services, new StoredKeys())
    {
    }

    // keys: the stored keys the Online services and AI assistant tabs show
    // and change (the app's StoredKeys; a test gives its own).
    public SettingsPageViewModel(ShellServices services, IStoredKeys keys)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(keys);
        _services = services;
        _keys = keys;
        Online.Edited += (_, _) => MarkEdited();
        Online.HelpAsked += (_, place) => _services.Interactions.ShowHelp(place);

        Tabs =
        [
            new SettingsTab(SettingsTabKey.General, "General", 'G', GeneralSection),
            new SettingsTab(SettingsTabKey.AttentionReminders, "Attention & reminders", 'A', AttentionSection),
            new SettingsTab(SettingsTabKey.OnlineServices, "Online services", 'O', OnlineSection),
            new SettingsTab(SettingsTabKey.AiAssistant, "AI assistant", 'I', AssistantSection),
        ];

        // Today's ranges and words (SettingsForm.vb:438-464, 542-554, 609-620).
        FileDrawerThreshold = new NumberSetting("Settings.FileDrawerThreshold", "Suggest the File Drawer after", "rejections", 1, 20, SettingsTabKey.General);
        LongReview = new NumberSetting("Settings.LongReviewDays", "Flag a long review after", "days", 1, 730, SettingsTabKey.AttentionReminders);
        RevisionWarning = new NumberSetting("Settings.RevisionWarningDays", "Warn about revision deadlines", "days early", 1, 180, SettingsTabKey.AttentionReminders);
        RecentRejection = new NumberSetting("Settings.RecentRejectionDays", "Treat a rejection as recent for", "days", 1, 365, SettingsTabKey.AttentionReminders);
        ReminderDaysAhead = new NumberSetting("Settings.ReminderDaysAhead", "Include upcoming reminders", "days ahead", 0, 30, SettingsTabKey.AttentionReminders);
        Numbers = [FileDrawerThreshold, LongReview, RevisionWarning, RecentRejection, ReminderDaysAhead];
        foreach (NumberSetting number in Numbers)
        {
            number.PropertyChanged += OnNumberChanged;
        }

        SaveToolTip = "Save settings (" + services.ShortcutNames.Save + ")";
        ImportExport = services.Navigator.KeptPage(PageKey.ImportExport) as ImportExportViewModel;
    }

    // Raised on the interface thread once a save has written a new
    // appearance: the view gives it to the application's theme (AppTheme),
    // which repaints at once.
    public event EventHandler<AppAppearance>? AppearanceSaved;

    // Raised when a save is refused for a value: the view gives that box the
    // keyboard, on the tab Save has just selected.
    public event EventHandler<NumberSetting>? ProblemShown;

    public event EventHandler? CanSaveChanged;

    public string Title => PageTitle;

    public IReadOnlyList<SettingsTab> Tabs { get; }

    public SettingsTab SelectedTab => Tabs[Math.Clamp(SelectedTabIndex, 0, Tabs.Count - 1)];

    public NumberSetting FileDrawerThreshold { get; }

    public NumberSetting LongReview { get; }

    public NumberSetting RevisionWarning { get; }

    public NumberSetting RecentRejection { get; }

    public NumberSetting ReminderDaysAhead { get; }

    // Every number, in the order of the tabs and, on a tab, from the top.
    public IReadOnlyList<NumberSetting> Numbers { get; }

    // Today's radio button for the system's look says "Follow Windows"
    // (SettingsForm.vb:383); elsewhere there is no Windows to follow.
    public static string FollowSystemText => OperatingSystem.IsWindows() ? "Follow Windows" : "Follow the system";

    public bool IsFollowSystem
    {
        get => Appearance == AppAppearance.System;
        set
        {
            if (value)
            {
                Appearance = AppAppearance.System;
            }
        }
    }

    public bool IsLight
    {
        get => Appearance == AppAppearance.Light;
        set
        {
            if (value)
            {
                Appearance = AppAppearance.Light;
            }
        }
    }

    public bool IsDark
    {
        get => Appearance == AppAppearance.Dark;
        set
        {
            if (value)
            {
                Appearance = AppAppearance.Dark;
            }
        }
    }

    public IReadOnlyList<string> UpdateChannels { get; } = [StableChannel, PreviewChannel];

    public AppUpdateChannel UpdateChannel => UpdateChannelIndex == 1 ? AppUpdateChannel.Preview : AppUpdateChannel.Stable;

    // == General: Check for Updates (#435, build 20, UPDATENOTICE): works on a read-only library too ==
    // Check for Updates (today's Settings menu item, Form1.Shell.vb:373) asks the
    // window's update offer (the shell's, through IUpdateOfferHost) for the
    // channel saved, and the line under it says what the check found. It
    // writes nothing, so IsEditable does not turn it off; a window given no
    // updater has no offer, and the button is off with this hint.
    public const string CheckForUpdatesUnavailable = "Checking for updates is not available in this window.";

    public PaperRoute.ViewModels.Updates.UpdateOfferViewModel? UpdateOffer =>
        (_services.Interactions as PaperRoute.ViewModels.Updates.IUpdateOfferHost)?.Updates;

    public string? CheckForUpdatesHint => UpdateOffer is null ? CheckForUpdatesUnavailable : null;

    [RelayCommand(CanExecute = nameof(CanCheckForUpdates))]
    private Task CheckForUpdatesAsync() => UpdateOffer?.CheckForUpdatesCommand.ExecuteAsync(null) ?? Task.CompletedTask;

    private bool CanCheckForUpdates() => UpdateOffer is not null;

    // == General: Backup Library... and Restore Backup... (#435, build 20): Import & Export's own two rows ==
    // 1.0.x's Settings menu held Backup Library... and Restore Backup...
    // (Form1.Shell.vb:376-377). Here they are the Import & Export page's own
    // BackupRow and RestoreRow, of the page the navigator keeps: the same
    // commands, with the same questions, the same confirmation and the same
    // rules for library work and a library that may not be restored over,
    // each row saying why it is off. Neither writes the settings, so
    // IsEditable does not turn them off. While this page shows, the rows read
    // the library again when it changes and when library work begins or ends
    // (ImportExportViewModel.Refresh). Null where the navigator keeps no
    // Import & Export page.
    public ImportExportViewModel? ImportExport { get; }

    // == About (#435, build 20, ABOUTDIAG): its members in About/ ==

    // == Diagnostics (#435, build 20, ABOUTDIAG): its members in About/ ==

    // Save's tooltip, with the key the window binds to it.
    public string SaveToolTip { get; }

    // Save may run: the copy is read, no save runs, and no library work runs
    // (the busy flag; shell design 2.6).
    public bool CanSave => _canSave;

    // The fields can be edited, unless the library is a person's own that
    // cannot be saved (only while OwnLibraryGuard is down, which it no longer
    // is since 1.1.0-preview.1); a snapshot's fields can, and its Save says
    // why it saved nothing (ReadOnlyNotice).
    public bool IsEditable => !(_services.Session.Kind == LibraryKind.Own && _services.Session.IsReadOnly);

    public void Shown(PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        SelectedTabIndex = TabIndexFor(request.Section);
        OpenTheSectionNamed(request.Section);
        if (!_listening)
        {
            _services.Session.LibraryChanged += OnLibraryChanged;
            _services.Busy.PropertyChanged += OnBusyChanged;
            _services.Online.Changed += OnGateChanged;
            _listening = true;
        }

        if (!IsLoaded)
        {
            Load();
        }

        UpdateCanSave();
        ShowOnlineWrites();
        ImportExport?.Refresh();
    }

    public void Hidden()
    {
        _services.Session.LibraryChanged -= OnLibraryChanged;
        _services.Busy.PropertyChanged -= OnBusyChanged;
        _services.Online.Changed -= OnGateChanged;
        _listening = false;
        Online.StopTest();
        WithdrawUnsaved();
    }

    // The leave guard. Unsaved changes keep the page, and the notice strip
    // offers Save and Discard; after either the page may be left. Cancel
    // drops the changes first, so it always leaves.
    public ValueTask<bool> CanLeaveAsync()
    {
        if (!IsEdited)
        {
            return ValueTask.FromResult(true);
        }

        _services.Interactions.Show(new StandingNotice(
            UnsavedNoticeKey,
            UnsavedNotice,
            NoticeKind.Warning,
            [new NoticeAction(SaveActionLabel, SaveSettingsCommand), new NoticeAction(DiscardActionLabel, DiscardCommand)]));
        _unsavedShown = true;
        return ValueTask.FromResult(false);
    }

    // The tab a section names: General with none, or with one no tab has.
    public int TabIndexFor(string? section)
    {
        for (int index = 0; index < Tabs.Count; index++)
        {
            if (string.Equals(Tabs[index].Section, section, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return 0;
    }

    // Selects the tab after (or before) the one shown, round the strip.
    public void SelectNextTab(bool backwards = false)
    {
        int step = backwards ? Tabs.Count - 1 : 1;
        SelectedTabIndex = (SelectedTabIndex + step) % Tabs.Count;
    }

    // Selects the tab with that access key; false when no tab has it.
    public bool SelectTabByAccessKey(char key)
    {
        SettingsTab? tab = Tabs.FirstOrDefault(candidate => candidate.AccessKey == char.ToUpperInvariant(key));
        if (tab is null)
        {
            return false;
        }

        SelectedTabIndex = (int)tab.Key;
        return true;
    }

    // Save (SettingsForm.vb:1995-2034): a value that cannot be saved stops it,
    // selects its tab and names it. Otherwise the copy is written into the
    // session's settings and saved through the online gate, which follows the
    // settings saved. A save that fails puts the settings back as they were,
    // so nothing PaperRoute uses changes, and keeps the copy on the page.
    public async Task SaveAsync()
    {
        if (!CanSave)
        {
            return;
        }

        if (Numbers.FirstOrDefault(number => number.HasProblem) is { } refused)
        {
            SelectedTabIndex = (int)refused.Tab;
            _services.Interactions.Notice(RefusedNoticeStart + refused.Label + ": " + char.ToLowerInvariant(refused.Problem[0]) + refused.Problem[1..]);
            ProblemShown?.Invoke(this, refused);
            return;
        }

        // A key typed and not added yet: Save takes it as Add Key would, or
        // names its box. Today's Add Key window had to be closed first.
        if (Online.TypedKeyProblem() is { } typed)
        {
            SelectedTabIndex = (int)typed.Tab;
            _services.Interactions.Notice(RefusedNoticeStart + typed.Message);
            FieldProblemShown?.Invoke(this, typed.FieldId);
            return;
        }

        // Only an assistant PaperRoute can use is saved as turned on
        // (AssistantChoicesAreUsable, SettingsForm.vb:1590-1611).
        if (Online.Problem() is { } unusable)
        {
            SelectedTabIndex = (int)SettingsTabKey.AiAssistant;
            _services.Interactions.Notice(RefusedNoticeStart + unusable.Message);
            FieldProblemShown?.Invoke(this, unusable.FieldId);
            return;
        }

        Online.TakeTypedKeys();
        IsSaving = true;
        UpdateCanSave();
        bool saved = false;
        Exception? failure = null;
        IReadOnlyList<string> keyFailures = [];
        IReadOnlyList<OnlineSettingsViewModel.KeyChange> keyChanges = [];
        int edits = _edits;
        AppSettings target = _services.Session.Settings;
        Kept before = Kept.From(target);
        OnlineSettingsViewModel.Kept onlineBefore = OnlineSettingsViewModel.Kept.From(target);
        try
        {
            ApplyTo(target);
            edits = _edits;
            keyChanges = Online.KeyChanges();
            saved = await _services.Online.SaveSettingsAsync();

            // A load that ran meanwhile replaced the settings and wrote what it
            // read (ILibrarySession.SaveSettingsAsync): the change goes again.
            AppSettings now = _services.Session.Settings;
            if (saved && !ReferenceEquals(now, target))
            {
                before = Kept.From(now);
                onlineBefore = OnlineSettingsViewModel.Kept.From(now);
                target = now;
                saved = false;
                ApplyTo(target);
                edits = _edits;
                keyChanges = Online.KeyChanges();
                saved = await _services.Online.SaveSettingsAsync();
            }

            // The settings are saved: now, and only now, each key added or
            // removed goes to the key store (SaveSettings, :2036-2068).
            if (saved && keyChanges.Count > 0)
            {
                _keyReads++;
                keyFailures = await Online.WriteKeysAsync(_keys, target, keyChanges);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Today's save catches every exception and names it
            // (SettingsForm.vb:2010-2026); the session lets through what is
            // not an IOException or UnauthorizedAccessException.
            failure = ex;
        }
        finally
        {
            IsSaving = false;
            UpdateCanSave();
        }

        if (!saved)
        {
            // The online gate followed the copy during the save
            // (OnlineGate.SaveSettingsAsync); it follows the settings put back.
            before.Restore(target);
            onlineBefore.Restore(target);
            _services.Online.FollowSettings();
            _services.Interactions.Notice(
                failure is not null ? FailedNotice + " " + failure.Message
                : _services.Session.IsReadOnly ? ReadOnlyNotice
                : FailedNotice);
            return;
        }

        // The saved values, as the core normalized them, unless the person
        // changed something while the save ran: the copy then stays as it is,
        // still to be saved. A key that could not be added or removed is said
        // in place of "Settings saved.", and one not added still waits.
        if (edits == _edits)
        {
            Fill(target, saved: true);
        }
        else
        {
            SeeOnline(target);
        }

        _services.Interactions.Notice(keyFailures.Count > 0 ? string.Join(" ", keyFailures) : SavedNotice);
        if (before.Appearance != target.Appearance)
        {
            AppearanceSaved?.Invoke(this, target.Appearance);
        }
    }

    // Cancel: the copy is dropped and the page left for the one before, as
    // today's Cancel closed the window (SettingsForm.vb:326-331).
    [RelayCommand]
    private async Task CancelAsync()
    {
        Discard();
        if (_services.Navigator.BackTarget is not null)
        {
            await _services.Navigator.GoBackAsync();
        }
        else
        {
            await _services.Navigator.GoAsync(new PageRequest(PageKey.Board));
        }
    }

    [RelayCommand]
    private Task SaveSettingsAsync() => SaveAsync();

    // Discard, the unsaved-changes notice's button, and the first half of
    // Cancel: the copy shows the settings again and the page may be left.
    // While library work runs nothing is read; the copy is then only marked
    // unedited, and the next LibraryChanged fills it.
    [RelayCommand]
    private void Discard()
    {
        if (IsLoaded && !_services.Busy.IsLibraryBusy)
        {
            Fill(_services.Session.Settings);
        }
        else
        {
            IsEdited = false;
        }
    }

    // The copy is no longer edited (saved, discarded or filled again): the
    // unsaved-changes notice goes.
    partial void OnIsEditedChanged(bool value)
    {
        if (!value)
        {
            WithdrawUnsaved();
        }
    }

    private void WithdrawUnsaved()
    {
        if (_unsavedShown)
        {
            _unsavedShown = false;
            _services.Interactions.Withdraw(UnsavedNoticeKey);
        }
    }

    // Writes the copy into a settings object (ApplyTo, :1892-1970): every
    // tab's values, those of the last two through Online.
    private void ApplyTo(AppSettings target)
    {
        target.Appearance = Appearance;
        target.FileDrawerSuggestionThreshold = FileDrawerThreshold.Number;
        target.LongReviewThresholdDays = LongReview.Number;
        target.RevisionWarningDays = RevisionWarning.Number;
        target.RecentRejectionThresholdDays = RecentRejection.Number;
        target.ReminderNotificationsEnabled = ReminderNotificationsEnabled;
        target.ReminderNotificationDaysAhead = ReminderDaysAhead.Number;
        target.UpdateChannel = UpdateChannel;
        target.CheckForUpdatesAutomatically = CheckForUpdatesAutomatically;
        Online.ApplyTo(target);
    }

    // Reads the settings into the copy, unless library work runs: then the
    // page waits for the busy flag to fall (shell design 2.6 rule 4).
    private void Load()
    {
        if (_services.Busy.IsLibraryBusy)
        {
            return;
        }

        Fill(_services.Session.Settings);
        IsLoaded = true;
        ReadKeys();
    }

    // LoadValues (:1796-1843). saved: a save has just written them; a key it
    // could not add still waits, so the page is still edited.
    private void Fill(AppSettings settings, bool saved = false)
    {
        _filling = true;
        try
        {
            Appearance = settings.Appearance is AppAppearance.Light or AppAppearance.Dark ? settings.Appearance : AppAppearance.System;
            FileDrawerThreshold.Show(settings.FileDrawerSuggestionThreshold);
            LongReview.Show(settings.LongReviewThresholdDays);
            RevisionWarning.Show(settings.RevisionWarningDays);
            RecentRejection.Show(settings.RecentRejectionThresholdDays);
            ReminderNotificationsEnabled = settings.ReminderNotificationsEnabled;
            ReminderDaysAhead.Show(settings.ReminderNotificationDaysAhead);
            UpdateChannelIndex = settings.UpdateChannel == AppUpdateChannel.Preview ? 1 : 0;
            CheckForUpdatesAutomatically = settings.CheckForUpdatesAutomatically;
            FillOnline(settings, keepKeys: saved);
            IsEdited = saved && Online.HasKeysWaiting;
        }
        finally
        {
            _filling = false;
        }
    }

    // A load replaced the settings (ILibrarySession.SaveSettingsAsync): an
    // untouched copy shows what it read; an edited one is kept, and Save
    // writes it into the settings then held.
    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        if (!IsLoaded)
        {
            Load();
        }
        else if (!IsEdited && !IsSaving && !_services.Busy.IsLibraryBusy)
        {
            Fill(_services.Session.Settings);
        }

        UpdateCanSave();
        ShowOnlineWrites();
        ImportExport?.Refresh();
    }

    private void OnBusyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LibraryBusy.IsLibraryBusy))
        {
            return;
        }

        if (!IsLoaded)
        {
            Load();
        }

        UpdateCanSave();
        ShowOnlineWrites();
        ImportExport?.Refresh();
    }

    private void OnNumberChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NumberSetting.Value))
        {
            MarkEdited();
        }
    }

    private void MarkEdited()
    {
        if (!_filling)
        {
            _edits++;
            IsEdited = true;
        }
    }

    partial void OnAppearanceChanged(AppAppearance value)
    {
        OnPropertyChanged(nameof(IsFollowSystem));
        OnPropertyChanged(nameof(IsLight));
        OnPropertyChanged(nameof(IsDark));
        MarkEdited();
    }

    partial void OnUpdateChannelIndexChanged(int value)
    {
        OnPropertyChanged(nameof(UpdateChannel));
        MarkEdited();
    }

    partial void OnCheckForUpdatesAutomaticallyChanged(bool value) => MarkEdited();

    partial void OnReminderNotificationsEnabledChanged(bool value) => MarkEdited();

    private void UpdateCanSave()
    {
        bool can = IsLoaded && IsEditable && !IsSaving && !_services.Busy.IsLibraryBusy;
        if (can != _canSave)
        {
            _canSave = can;
            OnPropertyChanged(nameof(CanSave));
            CanSaveChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // The values of the first two tabs as the settings held them before a
    // save, so a save that fails can put them back (Online keeps its own).
    private sealed record Kept(
        AppAppearance Appearance,
        int FileDrawer,
        int LongReview,
        int RevisionWarning,
        int RecentRejection,
        bool Reminders,
        int ReminderDays,
        AppUpdateChannel Channel,
        bool CheckAtStart)
    {
        public static Kept From(AppSettings settings) => new(
            settings.Appearance,
            settings.FileDrawerSuggestionThreshold,
            settings.LongReviewThresholdDays,
            settings.RevisionWarningDays,
            settings.RecentRejectionThresholdDays,
            settings.ReminderNotificationsEnabled,
            settings.ReminderNotificationDaysAhead,
            settings.UpdateChannel,
            settings.CheckForUpdatesAutomatically);

        public void Restore(AppSettings settings)
        {
            settings.Appearance = Appearance;
            settings.FileDrawerSuggestionThreshold = FileDrawer;
            settings.LongReviewThresholdDays = LongReview;
            settings.RevisionWarningDays = RevisionWarning;
            settings.RecentRejectionThresholdDays = RecentRejection;
            settings.ReminderNotificationsEnabled = Reminders;
            settings.ReminderNotificationDaysAhead = ReminderDays;
            settings.UpdateChannel = Channel;
            settings.CheckForUpdatesAutomatically = CheckAtStart;
        }
    }
}
