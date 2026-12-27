using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Startup.MidSession;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop;

// The recovery panel in the main window (#421, build 6, LOADFAIL; start-up
// design 3.2 rows 24 and 25, and 6). While the shell has a failure to show
// (ShellViewModel.RecoveryPanel), the panel covers the window: the banner,
// the rail, the page and the notice strip are hidden, so they leave the Tab
// order and the accessibility tree, the Help panel is put away, and the
// window's keys do nothing. The keyboard goes to the panel's explanation;
// when the panel goes, it goes back to the control that had it, or to the
// page's first stop.
//
// A close of the window while the panel shows is the panel's Close: refused,
// with the panel's status line, while its work runs; after a recovery it
// starts the restart; after a load's failure the window closes; after a
// later read's failure the panel goes and the window stays. A shutdown waits
// for the panel's work and goes on.
public partial class MainWindow
{
    private RecoveryPanelView? _recoveryPanel;
    private ShellViewModel? _recoveryFollowed;

    // The parts hidden while the panel shows: each is given back by its entry.
    private readonly List<IDisposable> _hiddenForRecovery = [];

    // The control that had the keyboard when the panel came.
    private IInputElement? _beforeRecovery;

    // The panel as shown, or null while the window shows its pages: for the tests.
    public RecoveryPanelView? RecoveryPanel => _recoveryPanel is { IsVisible: true } panel ? panel : null;

    private bool RecoveryShows => _recoveryPanel is { IsVisible: true };

    private void WatchForRecovery()
    {
        DataContextChanged += (_, _) => FollowRecovery(DataContext as ShellViewModel);
        Opened += (_, _) => RecoveryPanel?.FailureView.FocusFirst();
    }

    private void FollowRecovery(ShellViewModel? shell)
    {
        if (_recoveryFollowed is not null)
        {
            _recoveryFollowed.PropertyChanged -= OnRecoveryChanged;
        }

        _recoveryFollowed = shell;
        if (shell is not null)
        {
            shell.PropertyChanged += OnRecoveryChanged;

            // The panel's picker and its one confirmation are asked over this
            // window, unless the shell was given its own (the tests').
            shell.RecoveryQuestions ??= new PanelQuestions(this);
        }

        ShowOrHideRecovery();
    }

    private void OnRecoveryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellViewModel.RecoveryPanel))
        {
            ShowOrHideRecovery();
        }
    }

    private void ShowOrHideRecovery()
    {
        if (_recoveryFollowed?.RecoveryPanel is not { } failure)
        {
            HideRecovery();
            return;
        }

        if (_recoveryPanel is null)
        {
            _recoveryPanel = new RecoveryPanelView { DataContext = failure, IsVisible = false };
            Grid.SetRowSpan(_recoveryPanel, 3);
            Grid.SetColumnSpan(_recoveryPanel, 3);
            _recoveryPanel.FailureView.CloseRequested += OnRecoveryCloseRequested;
            ((Grid)PageHost.Parent!).Children.Add(_recoveryPanel);
        }

        _recoveryPanel.DataContext = failure;
        if (!_recoveryPanel.IsVisible)
        {
            _beforeRecovery = FocusManager?.GetFocusedElement();
            _helpFollowed?.Close();
            _recoveryPanel.IsVisible = true;

            // Above a binding (the banner's) and given back as it was.
            foreach (Control part in new Control[] { Banner, Rail, PageHost, NoticeStrip })
            {
                if (part.SetValue(IsVisibleProperty, false, BindingPriority.Animation) is { } hidden)
                {
                    _hiddenForRecovery.Add(hidden);
                }
            }
        }

        // The view's parts join the tree at a layout pass: the keyboard can
        // move to the explanation only once they have.
        _recoveryPanel.UpdateLayout();
        _recoveryPanel.FailureView.FocusFirst();
        MenuBar?.Refresh();
    }

    // The parts come back first, then the keyboard moves, then the panel
    // goes: Avalonia gives the keyboard of a hidden control to nothing.
    private void HideRecovery()
    {
        if (_recoveryPanel is not { IsVisible: true } panel)
        {
            return;
        }

        bool held = Holds(panel, FocusManager?.GetFocusedElement());
        foreach (IDisposable hidden in _hiddenForRecovery)
        {
            hidden.Dispose();
        }

        _hiddenForRecovery.Clear();
        if (held)
        {
            IInputElement? back = _beforeRecovery is { Focusable: true, IsEffectivelyEnabled: true, IsEffectivelyVisible: true } && ReferenceEquals(GetTopLevel(_beforeRecovery as Visual), this)
                ? _beforeRecovery
                : NoticeStrip.NoStopLeft?.Invoke();
            back?.Focus(NavigationMethod.Tab);
        }

        _beforeRecovery = null;
        panel.IsVisible = false;
        panel.DataContext = null;

        // The Mac's menu bar asked its items as the keyboard moved, with the
        // panel still there: they ask again now that it is gone.
        MenuBar?.Refresh();
    }

    // The panel's Close, Enter or Esc. Async void as an event handler is.
    private async void OnRecoveryCloseRequested(object? sender, EventArgs e)
    {
        if (_recoveryFollowed is { } shell && await shell.CloseRecoveryPanelAsync() && !_closed)
        {
            Close();
        }
    }

    // A close of the window while the panel shows. True when the panel took
    // it and the window stays; false when the close goes on to the shell's
    // close step.
    private bool RecoveryTakesTheClose(WindowClosingEventArgs e)
    {
        if (_recoveryFollowed is not { RecoveryPanel: { } failure } shell)
        {
            return false;
        }

        if (KindOf(e.CloseReason, e.IsProgrammatic, OperatingSystem.IsWindows()) == CloseKind.Shutdown)
        {
            // As the failure window's: the wait ends on the worker when the
            // work ends, and never throws.
            failure.WaitForWorkAsync().GetAwaiter().GetResult();
            return false;
        }

        // A copy handing over to the one that opens the recovered library
        // closes at once (ShellViewModel.CloseAsync).
        if (shell.IsHandingOver)
        {
            return false;
        }

        Task<bool> closing = shell.CloseRecoveryPanelAsync();
        if (closing.IsCompletedSuccessfully && closing.Result)
        {
            return false;
        }

        e.Cancel = true;
        return true;
    }

    // The panel's two questions over this window, made when first asked.
    private sealed class PanelQuestions(MainWindow owner) : IStartupQuestions
    {
        private WindowStartupQuestions? _asked;

        private WindowStartupQuestions Asked => _asked ??= new WindowStartupQuestions { Owner = owner };

        public Task<string?> ChooseBackupAsync() => Asked.ChooseBackupAsync();

        public Task<bool> ConfirmRestoreAsync(BackupInspection backup) => Asked.ConfirmRestoreAsync(backup);
    }
}
