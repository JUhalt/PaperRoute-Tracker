using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using PaperRoute.ViewModels.Startup;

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

    // The first focus (start-up design 6): No, shown focused; on the main
    // window's route (#434), the RESTORE box, which must be typed in first.
    public void FocusFirst()
    {
        if (DataContext is RestoreConfirmationViewModel { RequiresTypedWord: true })
        {
            TypedWord.Focus(NavigationMethod.Tab);
            return;
        }

        No.Focus(NavigationMethod.Tab);
    }

    // Yes answers only once the model allows it: on the main window's route,
    // with RESTORE typed; otherwise the model says why beside the box, which
    // takes the keyboard back.
    private void OnYes(object? sender, RoutedEventArgs e)
    {
        if (DataContext is RestoreConfirmationViewModel confirmation && !confirmation.TryConfirm())
        {
            TypedWord.Focus(NavigationMethod.Tab);
            return;
        }

        Answered?.Invoke(this, true);
    }

    private void OnNo(object? sender, RoutedEventArgs e) => Answered?.Invoke(this, false);
}
