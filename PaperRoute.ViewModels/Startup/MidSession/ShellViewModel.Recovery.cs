using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.ViewModels;

// The recovery panel over the main window (#421, build 6, LOADFAIL; start-up
// design 3.2 rows 24, 25, 31 and 32): "PaperRoute could not start" for a
// library that could not be read once the main window shows, where today's
// app opens that window over its main one (Form1.vb:1557-1566). Its model is
// the window's (StartupFailureViewModel); the main window covers its rail,
// page and notice strip with the panel's view while RecoveryPanel is set.
//
// Two failures show it:
// - the load's (ILibrarySession.LoadFailure), in a window already open: today
//   such a start ends (EndFailedStartup, Form1.vb:1574-1584), so Close closes
//   the window, and after a recovery PaperRoute restarts on the library now
//   on disk, as today's RestartOnTheLibraryOnDisk does;
// - a read after the load (ILibrarySession.ReadFailed: the author library,
//   read again as a page opens), with nothing offered, as today's window
//   after start-up (Form1.vb:1526-1541): Close gives the window back, and
//   nothing else acts on it.
//
// What may be put right follows the session's write rule (LibraryWrites): a
// library that may not be written to (a snapshot) is offered neither the
// previous save nor a backup, and the panel says why; while library work
// runs, the offers are off with the busy line. Only a person's own library
// is offered anything: the recovery works on the core's default roots, never
// on the example's folders, so the session withholds the example's and a
// snapshot's offers (StartupFailure.OffersWithheld) and the panel says that
// nothing is put in place there. A library that failed to load
// is never written over without the person's choice: the session holds no
// repository to save through, and the recovery is the core's own service.
public sealed partial class ShellViewModel
{
    // New words: what the panel says on a library that may not be written to,
    // before the read-only rule's line.
    public const string NothingRestoredHere = "PaperRoute puts no previous save or backup in place here.";

    private StartupFailureViewModel? _recoveryPanel;

    // Whether Close without a recovery closes the window (a load's failure)
    // or gives the window back (a later read's).
    private bool _panelEndsTheWindow;

    // The restart after a recovery is under way, or this copy has handed over.
    private bool _restarting;

    // What puts the library right, over the core's recovery service on the
    // library this session reads: the app gives it; with none, the panel
    // offers nothing.
    public Func<IStartupRecovery>? LoadRecovery { get; set; }

    // The panel's two questions (which archive, and whether to restore it):
    // the main window gives its own; with none, a restore chooses no archive.
    public IStartupQuestions? RecoveryQuestions { get; set; }

    // The failure the panel shows, or null while the window shows its pages.
    public StartupFailureViewModel? RecoveryPanel
    {
        get => _recoveryPanel;
        private set
        {
            if (SetProperty(ref _recoveryPanel, value))
            {
                OnPropertyChanged(nameof(ShowsRecoveryPanel));
            }
        }
    }

    public bool ShowsRecoveryPanel => _recoveryPanel is not null;

    // A restart after a recovery could not happen: the panel says so and
    // stays, and the window then closes at once when asked (IsHandingOver).
    public bool RestartFailed { get; private set; }

    private void WatchForFailedReads()
    {
        // Posted: the read that failed is a page's, part of a move the
        // navigator has not finished.
        _session.ReadFailed += (_, failure) => _navigator.Services.Dispatcher.Post(() => ShowFailure(failure, endsTheWindow: false));
        _session.ReadWarned += (_, warning) => _navigator.Services.Dispatcher.Post(() => ShowWarning(warning));
        _session.StateChanged += (_, _) => _recoveryPanel?.WritesChanged();
    }

    // A library that opened with its previous save, or whose stored files
    // were not put right (LibraryWarning): 1.0.x says so in a message box, and
    // here a notice stays until it is dismissed. The status line alone would
    // be gone with the next result, and the person would go on without the
    // last save's changes unaware.
    private void ShowWarning(LibraryWarning warning) =>
        NoticeStrip.Show(new StandingNotice(warning.Key, warning.Text, NoticeKind.Warning,
            [new NoticeAction(LibraryWarning.DismissLabel, new RelayCommand(() => NoticeStrip.Withdraw(warning.Key)))]));

    // After each load: its warnings as notices, the first of them on top,
    // and its failure in the panel, or a panel of an earlier load's failure
    // taken away once the library has been read.
    private void ShowTheLoadsFailure()
    {
        foreach (LibraryWarning warning in _session.LoadWarnings.Reverse())
        {
            ShowWarning(warning);
        }

        if (_session.LoadFailure is { } failure)
        {
            ShowFailure(failure, endsTheWindow: true);
        }
        else if (_recoveryPanel is { } shown && _panelEndsTheWindow && !_restarting)
        {
            shown.Closed();
            RecoveryPanel = null;
        }
    }

    // Shows the failure in the panel. One panel at a time: a load's failure
    // is not replaced by a later read's, nor any panel while it works or
    // once it has recovered.
    public void ShowFailure(StartupFailure failure, bool endsTheWindow)
    {
        ArgumentNullException.ThrowIfNull(failure);
        if (_recoveryPanel is { } shown)
        {
            if (shown.IsWorking || shown.Recovered || (_panelEndsTheWindow && !endsTheWindow))
            {
                return;
            }

            shown.Closed();
        }

        bool mayWrite = LibraryWrites.MayWrite(_session);
        bool wouldOffer = failure.OffersPreviousSave || failure.OffersRestore || failure.OffersWithheld;
        StartupFailureViewModel? made = null;
        made = new StartupFailureViewModel(
            mayWrite ? failure : failure.WithoutOffers(),
            LoadRecovery ?? NoRecovery,
            RecoveryQuestions ?? NoQuestions.Instance)
        {
            WhyNotNow = () =>
                !mayWrite ? (wouldOffer ? NothingRestoredHere + " " + LibraryWrites.WhyReadOnly(_session) : string.Empty)
                : failure.OffersWithheld ? NothingRestoredHere
                : made is { } panel && (panel.OffersPreviousSave || panel.OffersRestore) ? LibraryWrites.WhyNotNow(_navigator.Services)
                : string.Empty,
        };
        _panelEndsTheWindow = endsTheWindow;
        RestartFailed = false;
        RecoveryPanel = made;
    }

    // The panel's Close (also Enter and Esc, and the window's own close while
    // the panel shows). Refused, with the status line, while the panel works.
    // After a recovery (the button then reads Open PaperRoute) PaperRoute
    // restarts on the library on disk: what memory holds is not that
    // library, so this copy hands over, asking nothing and saving nothing,
    // and a restart that cannot happen says so in the panel, which stays.
    // Without a recovery the panel goes, and after a load's failure the
    // window closes with it: true then, and only then, so the window closes
    // (through its own close step, which asks what it always asks).
    public async Task<bool> CloseRecoveryPanelAsync()
    {
        if (_recoveryPanel is not { } panel || _restarting)
        {
            return false;
        }

        if (!panel.CanClose)
        {
            panel.RefuseClose();
            return false;
        }

        if (panel.Recovered)
        {
            _restarting = true;
            HandOver();
            bool handedOver = await panel.RestartAsync(RestartAfterRecoveryAsync);
            RestartFailed = !handedOver;

            // Once handed over, this copy only waits for its end.
            _restarting = handedOver;
            return false;
        }

        panel.Closed();
        bool ends = _panelEndsTheWindow;
        RecoveryPanel = null;
        return ends;
    }

    // Null once the replacement waits for the library (this copy then ends),
    // else what the panel says: the hand-over's notice and the relauncher's reason.
    private async Task<string?> RestartAfterRecoveryAsync()
    {
        if (RestoreRestart is not { } restart)
        {
            return Platform.HandOver.CouldNotRestartText;
        }

        HandOverOutcome outcome = await restart.RunAsync(_navigator.Services.Dispatcher);
        return outcome.HandedOver
            ? null
            : (outcome.Notice ?? Platform.HandOver.CouldNotRestartText) + (string.IsNullOrWhiteSpace(outcome.WhyNot) ? string.Empty : " " + outcome.WhyNot);
    }

    private static IStartupRecovery NoRecovery() =>
        throw new InvalidOperationException("This window was given nothing to put a library right with.");

    // The questions of a shell no window has taken: no archive is chosen and
    // nothing is confirmed, so nothing changes.
    private sealed class NoQuestions : IStartupQuestions
    {
        public static readonly NoQuestions Instance = new();

        public Task<string?> ChooseBackupAsync() => Task.FromResult<string?>(null);

        public Task<bool> ConfirmRestoreAsync(BackupInspection backup) => Task.FromResult(false);
    }
}
