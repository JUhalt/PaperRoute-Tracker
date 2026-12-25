using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace PaperRoute.Desktop.Stage;

// Suggest a Starting Point's review (#422, build 7, ASSISTLETTERS). As in
// 1.0.x the keyboard goes to the suggestion as it arrives, the caret at its
// beginning, so that typing never replaces it (AssistantDraftForm.vb:236-251);
// only from the panel's own steps, never from a field the person went on to.
//
// In the suggestion Enter is a new line and Esc takes back what was typed, as
// in the panels' other boxes; Esc with nothing to take back closes the panel.
public partial class StartingPointView : UserControl
{
    // What the box had when the keyboard came to it.
    private string _before = string.Empty;

    public StartingPointView()
    {
        InitializeComponent();
        StartingPointBox.GotFocus += (_, _) => _before = StartingPointBox.Text ?? string.Empty;
        StartingPointBox.KeyDown += OnSuggestionKeyDown;
    }

    // After the panel has put the keyboard at its review's first button.
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        Dispatcher.UIThread.Post(
            () =>
            {
                if (StartingPointBox.IsEffectivelyVisible && this.FindAncestorOfType<StagePanel>() is { } panel &&
                    TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Visual focused && panel.IsVisualAncestorOf(focused))
                {
                    StartingPointBox.CaretIndex = 0;
                    StartingPointBox.Focus(NavigationMethod.Tab);
                }
            },
            DispatcherPriority.Background);
    }

    private void OnSuggestionKeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && e is { Key: Key.Escape, KeyModifiers: KeyModifiers.None } && (StartingPointBox.Text ?? string.Empty) != _before)
        {
            e.Handled = true;
            StartingPointBox.Text = _before;
        }
    }
}
