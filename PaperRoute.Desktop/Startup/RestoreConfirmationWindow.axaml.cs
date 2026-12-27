using Avalonia.Automation.Peers;
using Avalonia.Controls;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Startup;

// The one Restore confirmation's window (build 6 F2). Shown as a dialog of
// its owner (ShowDialog<bool>): true when the person pressed Yes; No, Esc and
// the window's own close give false, which changes nothing. No has the
// keyboard when it opens.
public partial class RestoreConfirmationWindow : Window
{
    public RestoreConfirmationWindow()
    {
        InitializeComponent();
        Shell.AccessKeyLetters.Follow(this);
        View.Answered += (_, yes) => Close(yes);
    }

    public RestoreConfirmationWindow(RestoreConfirmationViewModel confirmation)
        : this()
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        DataContext = confirmation;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new AppWindowAutomationPeer(this);

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Voice.SayOnOpening((DataContext as RestoreConfirmationViewModel)?.Description ?? string.Empty);
        View.FocusFirst();
    }
}
