using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace PaperRoute.Desktop.Startup;

// "Restore this backup?" as content (build 6 F2). Its data context is the
// backup's RestoreConfirmationViewModel. Yes and No each say the answer
// (Answered: true for Yes); RestoreConfirmationWindow closes with it.
public partial class RestoreConfirmationView : UserControl
{
    public RestoreConfirmationView()
    {
        InitializeComponent();
    }

    // Yes (true) or No (false) was pressed; No is also Esc.
    public event EventHandler<bool>? Answered;

    // The first focus (start-up design 6): No, shown focused.
    public void FocusFirst() => No.Focus(NavigationMethod.Tab);

    private void OnYes(object? sender, RoutedEventArgs e) => Answered?.Invoke(this, true);

    private void OnNo(object? sender, RoutedEventArgs e) => Answered?.Invoke(this, false);
}
