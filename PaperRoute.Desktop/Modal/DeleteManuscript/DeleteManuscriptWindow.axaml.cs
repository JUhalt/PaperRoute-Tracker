using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using PaperRoute.ViewModels.Board.CardActions;

namespace PaperRoute.Desktop.Modal.DeleteManuscript;

// The Delete Manuscript window (board design BD9a). Shown as a dialog of its
// owner (ShowDialog<bool>): true when DELETE was typed and Delete Manuscript
// pressed; Cancel, Esc wherever the keyboard is in the window, and the
// window's own close give false, which changes nothing. The box has the
// keyboard when it opens.
public partial class DeleteManuscriptWindow : Window
{
    public DeleteManuscriptWindow()
    {
        InitializeComponent();
        Shell.AccessKeyLetters.Follow(this);
        View.Answered += (_, yes) => Close(yes);
        AddHandler(KeyDownEvent, OnKeyDownFirst, RoutingStrategies.Tunnel);
    }

    public DeleteManuscriptWindow(DeleteManuscriptViewModel confirmation)
        : this()
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        DataContext = confirmation;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new AppWindowAutomationPeer(this);

    // Asks about the manuscript with this title, as a dialog of the owner.
    public static async Task<bool> ConfirmAsync(Window owner, string title)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(title);
        var window = new DeleteManuscriptWindow(new DeleteManuscriptViewModel(title));
        return await Shell.KeyboardReturn.Of(owner).After(() => window.ShowDialog<bool>(owner));
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Voice.SayOnOpening((DataContext as DeleteManuscriptViewModel)?.Description ?? string.Empty);
        View.FocusFirst();
    }

    // Esc cancels from the box too (today's CancelButton), before the box
    // sees it.
    private void OnKeyDownFirst(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            Close(false);
        }
    }
}
