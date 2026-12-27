using Avalonia.Controls;

namespace PaperRoute.Desktop.Startup.MidSession;

// The recovery panel over the main window (#421, build 6, LOADFAIL): the
// failure window's view (StartupFailureView) as a part of the main window.
// Its data context is the shell's RecoveryPanel, a StartupFailureViewModel.
public partial class RecoveryPanelView : UserControl
{
    public RecoveryPanelView()
    {
        InitializeComponent();
    }

    // The failure's view inside the panel.
    public StartupFailureView FailureView => View;
}
