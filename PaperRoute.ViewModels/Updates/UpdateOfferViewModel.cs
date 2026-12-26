using System.Runtime.InteropServices;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Updates;

// The update offer (#435, build 20; target map rows 58 and 59): today's
// UpdateService.CheckAndOfferUpdateAsync (UpdateService.vb:112-291) with its
// two windows, UpdatePromptForm and UpdateProgressForm, made one standing
// notice in the notice strip. A newer release on the person's channel shows
// "A new PaperRoute update is ready" with What's new, Download & Restart and
// Later; the download's progress and the restart show in the same notice, and
// a failure replaces it.
//
// Today's rules, kept: the automatic check runs only when "Check for updates
// when PaperRoute starts" is on and never in the example's window
// (Form1.vb:232-239); only a check the person asked for (Settings > General >
// Check for Updates) says why nothing is offered (Work offline or the update
// check turned off, a copy no release installed, up to date), or that the
// check failed; once the person has accepted, a failure is always shown
// (:135-139, 274-288). Download & Restart waits for library work, then runs
// the window's close step (the page's save question, then the question after
// a failed save; today's confirm, Form1.vb:4971-4992), downloads, waits again
// and runs the close step again (today's confirmBeforeRestart), then hands the
// release to the updater and ends the app (library save window design W-8).
// A close step refused keeps the offer, so it can be taken later. Nothing here
// writes the library, so the offer works on a read-only library as on any
// other.
//
// New: a system for which no release is built (no row of ReleaseChannels) is
// offered nothing, and a check asked for says so (release design 2.3). A
// version not newer than this copy's is never offered (ReleaseVersions, beside
// Velopack's own rule). While the update downloads and installs (IsInstalling)
// the window is held, as today's was disabled (UpdateService.vb:240-263): the
// shell's IsWindowHeld; a failure frees it.
public sealed partial class UpdateOfferViewModel : ObservableObject
{
    // The key of the offer's notice, and of its progress and failure.
    public const string NoticeKey = "Update.Offer";

    // Today's words (UpdatePromptForm.vb:56-130, UpdateProgressForm.vb:53-73,
    // UpdateService.vb:150-291).
    public const string OfferTitle = "A new PaperRoute update is ready";
    public const string WhatsNewLabel = "What's new";
    public const string DownloadAndRestartLabel = "Download & Restart";
    public const string LaterLabel = "Later";
    public const string DismissLabel = "Dismiss";
    public const string NoNotesText = "No release notes were included with this update.";
    public const string WhatsNewCaption = "PaperRoute Update Available";
    public const string PreparingText = "Preparing update...";
    public const string DownloadingText = "Downloading update...";
    public const string RestartingText = "Installing update and restarting PaperRoute...";
    public const string UpToDateText = "You're up to date.";
    public const string CheckFailedText = "PaperRoute could not complete the update check.";
    public const string UpdateFailedText = "PaperRoute could not finish the update.";

    public static string NotInstalledText => NotInstalledTextFor(ReleaseChannels.RunningSystem());

    // Today's words name Visual Studio and Setup, which only Windows has; on
    // Linux and macOS they name the release's file for that system
    // (docs\guide-v11\installing.md).
    public static string NotInstalledTextFor(OSPlatform? system)
    {
        string start = "Update checking is available in installed PaperRoute builds." + Environment.NewLine + Environment.NewLine;
        if (system == OSPlatform.Linux)
        {
            return start + "This copy appears not to be running from PaperRoute's AppImage. " +
                "Download the file ending in .AppImage from a GitHub release, make it executable, and open it to get automatic updates.";
        }

        if (system == OSPlatform.OSX)
        {
            return start + "This copy appears not to be the PaperRoute Tracker app from a release. " +
                "Download the zip for your Mac from a GitHub release, move PaperRoute Tracker to Applications, and open it there to get automatic updates.";
        }

        return start + "This copy appears to be running from Visual Studio or as a developer build. " +
            "Install PaperRoute using the Setup program from a GitHub release to test automatic updates.";
    }

    // New: what a check asked for says while it runs, and on a system no
    // release is built for (release design 2.3).
    public const string CheckingText = "Checking for updates...";
    public const string NoChannelText = "Updates aren't offered for this system.";

    // What's new shows at most this many lines of the notes in the question
    // window, which does not scroll; "..." says that more follow.
    public const int NotesLineLimit = 24;

    private readonly ILibrarySession _session;
    private readonly IInteractions _interactions;
    private readonly OnlineGate _online;
    private readonly IUiDispatcher _dispatcher;
    private readonly IAppUpdates _updates;
    private readonly Func<ValueTask<bool>> _closeStep;
    private readonly Action _shutDown;
    private readonly ICommand? _update;
    private readonly Func<AppUpdateChannel, string?> _channelOf;

    // The channel's name the offer shown was found on.
    private string _offeredChannel = string.Empty;

    // The download runs: progress may still change the notice.
    private bool _downloading;

    // The last percent the notice showed.
    private int _shownPercent = -1;

    // A check runs.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    private bool _isChecking;

    // An accepted update runs, from the close step to the restart.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    private bool _isUpdating;

    // An accepted update downloads and installs, from the download to the
    // restart or a failure: the window is held (ShellViewModel.IsWindowHeld).
    [ObservableProperty]
    private bool _isInstalling;

    // What the last check the person asked for found, for Settings' line.
    [ObservableProperty]
    private string _checkResult = string.Empty;

    // The release offered, while its notice offers it.
    [ObservableProperty]
    private UpdateRelease? _offered;

    // The session, the window's notices and dialogs (the shell), the online
    // gate, the interface thread, the updater; the window's close step and
    // the app's end; the command the notice's Download & Restart runs (the
    // shell's UpdateCommand; null runs this model's own); the channel of a
    // track on this system (ReleaseChannels, unless a test names another
    // system's row).
    public UpdateOfferViewModel(
        ILibrarySession session,
        IInteractions interactions,
        OnlineGate online,
        IUiDispatcher dispatcher,
        IAppUpdates updates,
        Func<ValueTask<bool>> closeStep,
        Action shutDown,
        ICommand? update = null,
        Func<AppUpdateChannel, string?>? channelOf = null)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _interactions = interactions ?? throw new ArgumentNullException(nameof(interactions));
        _online = online ?? throw new ArgumentNullException(nameof(online));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _updates = updates ?? throw new ArgumentNullException(nameof(updates));
        _closeStep = closeStep ?? throw new ArgumentNullException(nameof(closeStep));
        _shutDown = shutDown ?? throw new ArgumentNullException(nameof(shutDown));
        _update = update;
        _channelOf = channelOf ?? ReleaseChannels.ForThisProcess;
    }

    // Raised when Download & Restart can start or can no longer, so the
    // shell's UpdateCommand says so.
    public event EventHandler? CanUpdateChanged;

    // Download & Restart may start: a release is offered and no update runs.
    public bool CanDownloadAndRestart => Offered is not null && !IsUpdating;

    // The words a track's channel is shown by (UpdateService.ChannelDisplayName).
    public static string ChannelDisplayName(AppUpdateChannel track) =>
        track == AppUpdateChannel.Preview ? SettingsPageViewModel.PreviewChannel : SettingsPageViewModel.StableChannel;

    // The offer's notice: today's title and version lines (UpdatePromptForm.vb:56-75) in one.
    public static string OfferText(string current, string available, string channel) =>
        OfferTitle + ". Current: " + current + " → Available: " + available + ". Update channel: " + channel + ".";

    // The progress notice: today's title and status line (UpdateProgressForm.vb:56-73).
    public static string ProgressText(string version, string status, int? percent) =>
        "Installing PaperRoute " + version + ": " + status + (percent is int value ? " " + value.ToString(System.Globalization.CultureInfo.CurrentCulture) + "%" : string.Empty);

    // The release's notes as What's new shows them (ReleaseNotesPresentationService),
    // at most NotesLineLimit lines.
    public static string NotesText(string? markdown)
    {
        string shown = ReleaseNotesPresentationService.ToDisplayText(markdown ?? string.Empty);
        string[] lines = shown.Split(["\r\n", "\n"], StringSplitOptions.None);
        return lines.Length <= NotesLineLimit
            ? shown
            : string.Join(Environment.NewLine, lines.Take(NotesLineLimit)) + Environment.NewLine + "...";
    }

    // Settings > General > Check for Updates: a check that says what it found.
    [RelayCommand(CanExecute = nameof(CanCheck))]
    private Task CheckForUpdatesAsync() => CheckAsync(interactive: true);

    private bool CanCheck() => !IsChecking && !IsUpdating;

    // The automatic check after start (Form1.vb:232-239, 4949-4955): only
    // when the person's setting asks for it, never in the example's window,
    // and silent unless it finds a release.
    public Task CheckAtStartAsync() =>
        !_session.Settings.CheckForUpdatesAutomatically || _session.Kind == LibraryKind.Example
            ? Task.CompletedTask
            : CheckAsync(interactive: false);

    // One check (UpdateService.vb:112-205). A check while one runs, or while
    // an update runs, does nothing.
    public async Task CheckAsync(bool interactive)
    {
        if (!CanCheck())
        {
            return;
        }

        IsChecking = true;
        if (interactive)
        {
            CheckResult = CheckingText;
        }

        try
        {
            AppUpdateChannel track = _session.Settings.UpdateChannel;
            string channel = ChannelDisplayName(track);
            if (_online.BlockedMessage(UpdateRequests.ServiceId) is { } blocked)
            {
                Report(interactive, blocked);
                return;
            }

            if (_channelOf(track) is null)
            {
                Report(interactive, NoChannelText);
                return;
            }

            if (!_updates.IsInstalled)
            {
                Report(interactive, NotInstalledText);
                return;
            }

            UpdateRelease? release = await _updates.CheckAsync(track);

            // Download & Restart, taken while this check ran, keeps its
            // progress notice: the check's answer changes nothing shown.
            if (IsUpdating)
            {
                Report(interactive, string.Empty);
                return;
            }

            string current = _updates.CurrentVersion;
            if (release is null || !ReleaseVersions.IsNewer(release.Version, current))
            {
                // An offer an earlier check showed, on another channel, goes.
                if (Offered is not null)
                {
                    Offered = null;
                    _interactions.Withdraw(NoticeKey);
                }

                Report(interactive, UpToDateText + Environment.NewLine + Environment.NewLine +
                    "Current version: " + current + Environment.NewLine + "Channel: " + channel);
                return;
            }

            ShowOffer(release, channel);
            Report(interactive, OfferText(current, release.Version, channel));
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Report(interactive, CheckFailedText + Environment.NewLine + Environment.NewLine + WordsFor(error));
        }
        finally
        {
            IsChecking = false;
        }
    }

    // What's new: the notes in the window's question window, with Download &
    // Restart (Enter) and Close (Esc), which leaves the offer in the strip.
    // With no window it answers Close.
    [RelayCommand]
    private async Task WhatsNewAsync()
    {
        if (Offered is not { } release)
        {
            return;
        }

        string text = OfferTitle + Environment.NewLine + Environment.NewLine +
            "Current: " + _updates.CurrentVersion + " → Available: " + release.Version + Environment.NewLine +
            "Update channel: " + _offeredChannel + Environment.NewLine + Environment.NewLine +
            WhatsNewLabel + Environment.NewLine + NotesText(release.NotesMarkdown);
        int answer = await _interactions.Dialogs.AskAsync(new WindowQuestion(WhatsNewCaption, text, ["_Download & Restart", "_Close"], 0, 1));
        if (answer == 0)
        {
            if (_update is IAsyncRelayCommand command)
            {
                await command.ExecuteAsync(null);
            }
            else
            {
                await DownloadAndRestartAsync();
            }
        }
    }

    // Later (today's Cancel button): the offer leaves the strip until the
    // next check.
    [RelayCommand]
    private void Later()
    {
        if (IsUpdating)
        {
            return;
        }

        Offered = null;
        _interactions.Withdraw(NoticeKey);
    }

    // The failure notice's button.
    [RelayCommand]
    private void Dismiss() => _interactions.Withdraw(NoticeKey);

    // Download & Restart (UpdateService.vb:207-271).
    [RelayCommand]
    public async Task DownloadAndRestartAsync()
    {
        if (!CanDownloadAndRestart || Offered is not { } release)
        {
            return;
        }

        string channel = _offeredChannel;
        IsUpdating = true;
        try
        {
            ShowProgress(release, PreparingText, null);
            if (!await RunCloseStepAsync())
            {
                ShowOffer(release, channel);
                return;
            }

            _shownPercent = -1;
            IsInstalling = true;
            _downloading = true;
            ShowProgress(release, DownloadingText, 0);
            try
            {
                await _updates.DownloadAsync(release, percent => _dispatcher.Post(() => OnProgress(release, percent)));
            }
            finally
            {
                _downloading = false;
            }

            if (!await RunCloseStepAsync())
            {
                ShowOffer(release, channel);
                return;
            }

            ShowProgress(release, RestartingText, 100);
            _updates.ApplyAndRestart(release);
            _shutDown();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Offered = null;
            _interactions.Show(new StandingNotice(NoticeKey, UpdateFailedText + " " + WordsFor(error), NoticeKind.Failure,
                [new NoticeAction(DismissLabel, DismissCommand)]));
        }
        finally
        {
            IsInstalling = false;
            IsUpdating = false;
        }
    }

    partial void OnOfferedChanged(UpdateRelease? value) => CanUpdateChanged?.Invoke(this, EventArgs.Empty);

    partial void OnIsUpdatingChanged(bool value) => CanUpdateChanged?.Invoke(this, EventArgs.Empty);

    // Library work that runs ends first (today's WaitForLibraryWorkAsync), so
    // the close step is not refused for it; then the step itself.
    private async Task<bool> RunCloseStepAsync()
    {
        while (_session.IsWorking)
        {
            await LibraryWork.WhenIdleAsync(_session);
        }

        return await _closeStep();
    }

    private void ShowOffer(UpdateRelease release, string channel)
    {
        _offeredChannel = channel;
        Offered = release;
        _interactions.Show(new StandingNotice(NoticeKey, OfferText(_updates.CurrentVersion, release.Version, channel), NoticeKind.Info,
        [
            new NoticeAction(WhatsNewLabel, WhatsNewCommand),
            new NoticeAction(DownloadAndRestartLabel, _update ?? DownloadAndRestartCommand),
            new NoticeAction(LaterLabel, LaterCommand),
        ]));
    }

    private void ShowProgress(UpdateRelease release, string status, int? percent, bool isNextStep = false) =>
        _interactions.Show(new StandingNotice(NoticeKey, ProgressText(release.Version, status, percent), NoticeKind.Info, []) { IsNextStep = isNextStep });

    // A percent from the updater, on the interface thread: shown while the
    // download runs, once for each new whole percent.
    private void OnProgress(UpdateRelease release, int percent)
    {
        int value = Math.Clamp(percent, 0, 100);
        if (!_downloading || value == _shownPercent)
        {
            return;
        }

        _shownPercent = value;
        ShowProgress(release, DownloadingText, value, isNextStep: true);
    }

    private void Report(bool interactive, string text)
    {
        if (interactive)
        {
            CheckResult = text;
        }
    }

    private static string WordsFor(Exception error) =>
        error is UpdateStepException { Words.Length: > 0 } step ? step.Words : error.Message;
}
