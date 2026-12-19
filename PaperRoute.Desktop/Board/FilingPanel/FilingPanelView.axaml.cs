using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using PaperRoute.ViewModels.Board.Filing;

namespace PaperRoute.Desktop.Board.FilingPanel;

// The filing panel's view (board design BD6). Its data context is a
// FilingPanelViewModel; the card's view (CardView) shows it in place of the
// card's own parts while the card's Filing is set. The keys are the panel's
// own, taken on the way down so nothing under it acts on them first:
// - Enter in the reason box presses Move to File Drawer when it is on
//   (today's AcceptButton); Enter on a button presses that button;
// - Esc anywhere in the panel presses Cancel (today's CancelButton);
// - an arrow key on a button goes to the panel's stop before it (Left, Up)
//   or after it (Right, Down), and no further; in the box the arrows, Home
//   and End edit the text (the shelf's arrow keys stand aside for the panel,
//   ShelfView);
// - the menu key on a button opens nothing, as on today's window's buttons:
//   the card's own parts are set aside, and Avalonia would otherwise raise
//   the context request from the button up to the card's right-click menu,
//   at the pointer. The reason box keeps its own text menu.
public partial class FilingPanelView : UserControl
{
    public FilingPanelView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnPanelKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnPanelKeyUp, RoutingStrategies.Tunnel);
    }

    private static void OnPanelKeyUp(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && e.Key == Key.Apps && e.KeyModifiers == KeyModifiers.None && e.Source is not TextBox)
        {
            e.Handled = true;
        }
    }

    // The panel's tab stops in Tab order (box, Move, Cancel), those that can
    // take the keyboard now: the shelf asks for them to Tab across cards.
    public List<Control> Stops() =>
        new Control[] { Reason, Move, Cancel }
            .Where(stop => stop.IsEffectivelyVisible && stop.IsEffectivelyEnabled && stop.Focusable && stop.IsTabStop)
            .ToList();

    // The keyboard into the reason box, the caret after its text.
    public bool FocusReason()
    {
        Reason.CaretIndex = Reason.Text?.Length ?? 0;
        return Reason.Focus(NavigationMethod.Tab);
    }

    private void OnPanelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || DataContext is not FilingPanelViewModel panel)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                panel.CancelCommand.Execute(null);
                break;
            case Key.Enter when e.Source is TextBox:
                e.Handled = true;
                if (panel.MoveCommand.CanExecute(null))
                {
                    panel.MoveCommand.Execute(null);
                }

                break;
            case Key.Left or Key.Up or Key.Right or Key.Down when e.Source is Button button:
                e.Handled = true;
                List<Control> stops = Stops();
                int at = stops.IndexOf(button);
                int to = at + (e.Key is Key.Left or Key.Up ? -1 : 1);
                if (at >= 0 && to >= 0 && to < stops.Count)
                {
                    stops[to].Focus(NavigationMethod.Directional);
                }

                break;
        }
    }
}
