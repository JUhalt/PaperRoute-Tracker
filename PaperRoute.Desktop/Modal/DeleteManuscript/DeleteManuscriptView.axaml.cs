using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using PaperRoute.ViewModels.Board.CardActions;

namespace PaperRoute.Desktop.Modal.DeleteManuscript;

// Delete Manuscript as content (board design BD9a). Its data context is a
// DeleteManuscriptViewModel. Delete Manuscript (only while the typed word is
// right) and Cancel each say the answer (Answered: true for Delete);
// DeleteManuscriptWindow closes with it.
public partial class DeleteManuscriptView : UserControl
{
    public DeleteManuscriptView()
    {
        InitializeComponent();
    }

    // Delete Manuscript (true) or Cancel (false) was pressed.
    public event EventHandler<bool>? Answered;

    // The first focus: the box, as today's window gives it.
    public void FocusFirst() => Confirm.Focus(NavigationMethod.Tab);

    // DeleteManuscriptForm.vb ConfirmDelete (:155-167): only while the button is on.
    private void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (DataContext is DeleteManuscriptViewModel { CanDelete: true })
        {
            Answered?.Invoke(this, true);
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Answered?.Invoke(this, false);
}
