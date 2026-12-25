using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace PaperRoute.Desktop.Shell;

// Alt and a letter (Option on a Mac) presses the button of a window whose
// label marks that letter, by the key itself. Avalonia finds an access key
// by the character the key types, and on a Mac Option with a letter types
// another one (Option-D a "∂"), so there it would press nothing. The question
// window (QuestionWindow) and Settings' tabs read the key themselves.
internal static class AccessKeyLetters
{
    public static void Follow(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        window.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
    }

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.Alt || e.Key is < Key.A or > Key.Z || sender is not Window window)
        {
            return;
        }

        string letter = e.Key.ToString();
        Button? marked = window.GetVisualDescendants().OfType<AccessText>()
            .Where(text => string.Equals(text.AccessKey, letter, StringComparison.OrdinalIgnoreCase))
            .Select(text => text.FindAncestorOfType<Button>())
            .FirstOrDefault(button => button is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true });
        if (marked is not null)
        {
            e.Handled = true;
            marked.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
    }
}