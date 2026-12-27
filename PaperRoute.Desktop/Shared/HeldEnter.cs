using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace PaperRoute.Desktop.Shared;

// Enter held a little too long on a button that opens a menu. A button acts as
// Enter goes down, and a held key repeats: the first signal opened the menu
// and put the keyboard on its first item, and the next one chose it. That
// switched Work Offline on the rail and moved an author up a place. Until the
// key that opened a menu is let go, Enter does nothing more, on any menu
// button of the app. Space acts as it is let go, so it was never affected.
//
// One keyboard, one state for the app.
internal static class HeldEnter
{
    private static bool s_registered;
    private static bool s_isHeld;

    // Once for the process: class handlers outlive the application object.
    public static void Register()
    {
        if (s_registered)
        {
            return;
        }

        s_registered = true;
        InputElement.KeyDownEvent.AddClassHandler<Button>(OnButtonKeyDown, RoutingStrategies.Tunnel);
        InputElement.KeyDownEvent.AddClassHandler<MenuItem>(OnItemKeyDown, RoutingStrategies.Tunnel);

        // On every control, since a key let go in an open menu goes no further
        // up than the menu's popup and never reaches the window.
        InputElement.KeyUpEvent.AddClassHandler<InputElement>(OnKeyUp, RoutingStrategies.Tunnel, handledEventsToo: true);

        // A key let go in another program sends no signal here.
        WindowBase.IsActiveProperty.Changed.AddClassHandler<Window>((window, _) => s_isHeld &= window.IsActive);
    }

    // Only on the button that has the keyboard: a key pressed on something
    // inside a button or its flyout is not a press of the button.
    private static void OnButtonKeyDown(Button button, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || button.Flyout is null || !ReferenceEquals(e.Source, button))
        {
            return;
        }

        e.Handled |= s_isHeld;
        s_isHeld = true;
    }

    private static void OnItemKeyDown(MenuItem item, KeyEventArgs e) => e.Handled |= e.Key == Key.Enter && s_isHeld;

    private static void OnKeyUp(InputElement element, KeyEventArgs e) => s_isHeld &= e.Key != Key.Enter;
}
