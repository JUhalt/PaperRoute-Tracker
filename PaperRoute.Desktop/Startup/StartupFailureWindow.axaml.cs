using Avalonia.Automation.Peers;
using Avalonia.Controls;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Startup;

// "PaperRoute could not start" before start-up (start-up design 3.2 rows 20
// to 31; build 6 F2): the failure's view in a window of its own. Close (also
// Enter and Esc) closes it; Answer then says whether the person put the
// previous save or a backup in place, which is what the storage step's loop
// asks (StorageStep.RunAsync; W1a shows this window there).
//
// Today's close rules (StartupFailureForm.vb:750-773): while the backup is
// read or restored, a person's close is refused, the title bar's included,
// and the buttons are off; an operating-system shutdown waits for the work
// to end, then goes on.
public partial class StartupFailureWindow : Window
{
    // Today's frame (StartupFailureForm.vb:300): wider when a recovery is offered.
    public const double WidthWithOffers = 820;
    public const double WidthWithoutOffers = 680;

    private readonly TaskCompletionSource<bool> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly StartupFailureViewModel? _model;

    public StartupFailureWindow()
    {
        InitializeComponent();
        Shell.AccessKeyLetters.Follow(this);
        View.CloseRequested += (_, _) => Close();
    }

    // The window over a failure's model. Folders and links open through this
    // window's own launcher unless openActions is given (the tests' recording one).
    public StartupFailureWindow(StartupFailureViewModel model, IOpenActions? openActions = null)
        : this()
    {
        ArgumentNullException.ThrowIfNull(model);
        _model = model;
        DataContext = model;
        Width = model.OffersPreviousSave || model.OffersRestore ? WidthWithOffers : WidthWithoutOffers;
        View.OpenActions = openActions ?? new LauncherOpenActions(this);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new AppWindowAutomationPeer(this);

    // Done once the window has closed: true when the person put the previous
    // save or a backup in place, so the storage step runs again; false when
    // they closed it without, so start-up ends.
    public Task<bool> Answer => _answer.Task;

    // The window for a failure, with its questions asked over it: the
    // system's picker and the one Restore confirmation, unless questions are
    // given (the tests give a picker stand-in). The recovery is made only
    // when the failure offers one (StartupFailureViewModel).
    public static StartupFailureWindow For(
        StartupFailure failure,
        Func<IStartupRecovery> createRecovery,
        WindowStartupQuestions? questions = null,
        IOpenActions? openActions = null)
    {
        WindowStartupQuestions asked = questions ?? new WindowStartupQuestions();
        var window = new StartupFailureWindow(new StartupFailureViewModel(failure, createRecovery, asked), openActions);
        asked.Owner = window;
        return window;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        View.FocusFirst();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (_model is { CanClose: false })
        {
            if (MainWindow.KindOf(e.CloseReason, e.IsProgrammatic, OperatingSystem.IsWindows()) == CloseKind.Shutdown)
            {
                // As today: the shutdown, or on Windows a log-off (library
                // save window design W-5), waits on this thread; the wait ends
                // on the worker when the work ends, and never throws.
                _model.WaitForWorkAsync().GetAwaiter().GetResult();
            }
            else
            {
                e.Cancel = true;
            }
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _model?.Closed();
        _answer.TrySetResult(_model?.Recovered ?? false);
        base.OnClosed(e);
    }
}
