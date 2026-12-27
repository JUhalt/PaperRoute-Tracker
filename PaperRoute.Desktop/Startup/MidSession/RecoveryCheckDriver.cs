using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Startup.MidSession;

// The recovery check's hands in the main window (RecoveryCheck, steps 3 and
// 4; #421, build 6, LOADFAIL). It gives the window's shell what a recovery
// needs (the recovery itself, the two answers a person would give, and the
// restart), then looks at the window step by step: the panel the failed
// load showed, Restore From Backup... through the panel's own button, and
// Open PaperRoute, which restarts. It opens no file picker and asks nothing:
// the backup is the one the check made, and the confirmation is answered
// yes, with the backup's count kept for the record.
public sealed class RecoveryCheckDriver
{
    private readonly MainWindow _window;
    private readonly ShellViewModel _shell;
    private readonly DiskLibrarySession _session;
    private readonly RecoveryCheckRecord _record;
    private readonly Func<string, string> _scrub;
    private StartupFailureViewModel? _panel;
    private int _step;

    public RecoveryCheckDriver(
        MainWindow window,
        ShellViewModel shell,
        DiskLibrarySession session,
        RecoveryCheckRecord record,
        Func<IStartupRecovery> recovery,
        HandOver handOver,
        IReadOnlyList<string> argumentsOfThisStart,
        Func<string, string> scrub)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(recovery);
        ArgumentNullException.ThrowIfNull(handOver);
        ArgumentNullException.ThrowIfNull(argumentsOfThisStart);
        ArgumentNullException.ThrowIfNull(scrub);
        _window = window;
        _shell = shell;
        _session = session;
        _record = record;
        _scrub = scrub;
        shell.LoadRecovery = recovery;
        shell.RecoveryQuestions = new Answers(record);
        shell.RestoreRestart = new RestoreRestart(handOver, argumentsOfThisStart, () => record.Restart = RecoveryCheck.HandedOver);

        // A panel the load showed before the window was given these offers
        // nothing: it is shown again with them.
        if (shell.RecoveryPanel is not null && session.LoadFailure is { } failure)
        {
            shell.ShowFailure(failure, endsTheWindow: true);
        }
    }

    // What the check waits for now, for the message of a check that ran out
    // of time.
    public string WaitingFor => _step switch
    {
        0 => "the recovery panel",
        1 => "the restore",
        _ => "the restart",
    };

    // One look at the window, on the interface thread: null while the check
    // goes on, else its exit code, with the record filled in.
    public int? Step() => _step switch
    {
        0 => AtThePanel(),
        1 => AfterTheRestore(),
        _ => AfterTheRestart(),
    };

    private int? AtThePanel()
    {
        if (_session.IsWorking)
        {
            return null;
        }

        if (_shell.RecoveryPanel is not { } panel || _window.RecoveryPanel is null)
        {
            return _session.LoadFailure is null && _session.Manuscripts.Count > 0
                ? Fail("The damaged library was read, so no recovery panel showed.")
                : null;
        }

        _panel = panel;
        _record.PanelShown = true;
        _record.Heading = panel.Failure.Heading;
        _record.OffersPreviousSave = panel.OffersPreviousSave;
        _record.OffersRestore = panel.OffersRestore;
        _record.DamagedFileUnchangedAtPanel = RecoveryCheck.DamagedFileIsUnchanged(_session.DataFolder, _record.Damaged ?? []);
        if (!_record.DamagedFileUnchangedAtPanel)
        {
            return Fail("The damaged library file changed before any choice was made.");
        }

        if (Part("RestoreFromBackup") is not { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } restore)
        {
            return Fail("The panel does not offer Restore From Backup...: " + _scrub(panel.WhyNot));
        }

        _step = 1;
        Press(restore);
        return null;
    }

    private int? AfterTheRestore()
    {
        StartupFailureViewModel panel = _panel!;
        if (panel.IsWorking || (!panel.Recovered && panel.Status.Length == 0))
        {
            return null;
        }

        _record.Status = _scrub(panel.Status);
        if (!panel.Recovered)
        {
            return Fail("The restore did not go through: " + _record.Status);
        }

        _record.Restored = true;
        _record.DamagedFileKept = RecoveryCheck.DamagedFileWasKept(_session.DataFolder, _record.Damaged ?? []);
        if (_record.BackupManuscripts != RecoveryCheck.ExpectedManuscripts)
        {
            return Fail($"The confirmation counted {_record.BackupManuscripts} manuscripts in the backup, not {RecoveryCheck.ExpectedManuscripts}.");
        }

        if (!_record.DamagedFileKept)
        {
            return Fail("The restore did not keep the damaged file in the data folder's backups folder, in a ZIP named PaperRoute_PreRestore_<date>.zip.");
        }

        if (Part("CloseButton") is not { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } close)
        {
            return Fail("The panel's Close button cannot be pressed after the restore.");
        }

        _record.CloseButton = AutomationProperties.GetName(close) ?? string.Empty;
        _record.Restart = RecoveryCheck.Asked;
        _step = 2;
        Press(close);
        return null;
    }

    private int? AfterTheRestart()
    {
        if (_record.Restart == RecoveryCheck.HandedOver)
        {
            return 0;
        }

        if (!_shell.RestartFailed)
        {
            return null;
        }

        _record.Restart = RecoveryCheck.RestartFailed;
        return Fail("PaperRoute did not restart: " + _scrub(_panel!.Status));
    }

    private int Fail(string error)
    {
        _record.Error = error;
        return 1;
    }

    private Button? Part(string name) => _window.RecoveryPanel?.FailureView.FindControl<Button>(name);

    private static void Press(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    // The two answers: the check's own backup, and yes.
    private sealed class Answers(RecoveryCheckRecord record) : IStartupQuestions
    {
        public Task<string?> ChooseBackupAsync() => Task.FromResult(record.Backup);

        public Task<bool> ConfirmRestoreAsync(BackupInspection backup)
        {
            ArgumentNullException.ThrowIfNull(backup);
            record.BackupManuscripts = backup.ManuscriptCount;
            return Task.FromResult(true);
        }
    }
}
