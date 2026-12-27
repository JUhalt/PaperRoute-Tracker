using Avalonia.Automation.Peers;
using Avalonia.Controls;
using PaperRoute.Desktop.Startup;
using PaperRoute.ViewModels.Errors;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Errors;

// "PaperRoute ran into a problem" (build 6 E1): the error's view in a window
// of its own, shown as a dialog of the main window (ShowDialog<ErrorChoice>),
// or alone when there is none. Keep Working, Enter and Esc close it with
// KeepWorking; Close PaperRoute closes it with ClosePaperRoute; its own close
// (the title bar's) is Keep Working, as today's Cancel was. Folders open
// through this window's own launcher unless openActions is given (the tests'
// recording one).
public partial class UnexpectedErrorWindow : Window
{
    private readonly TaskCompletionSource<ErrorChoice> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public UnexpectedErrorWindow()
    {
        InitializeComponent();
        Shell.AccessKeyLetters.Follow(this);
    }

    public UnexpectedErrorWindow(UnexpectedErrorViewModel model, IOpenActions? openActions = null)
        : this()
    {
        ArgumentNullException.ThrowIfNull(model);
        Model = model;
        DataContext = model;
        View.OpenActions = openActions ?? new LauncherOpenActions(this);
        model.Answered += (_, choice) => Close(choice);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new AppWindowAutomationPeer(this);

    public UnexpectedErrorViewModel? Model { get; }

    // Done once the window has closed, with the answer: the one given, or
    // Keep Working for a window closed by its title bar (Close when there is
    // no window to keep working in). For a window shown alone; a dialog
    // answers through ShowDialog.
    public Task<ErrorChoice> Answer => _closed.Task;

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Voice.SayOnOpening(Model?.Description ?? string.Empty);
        View.FocusFirst();
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed.TrySetResult(Model?.Choice ?? (Model is { CanKeepWorking: false } ? ErrorChoice.ClosePaperRoute : ErrorChoice.KeepWorking));
        base.OnClosed(e);
    }
}
