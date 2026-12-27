using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace PaperRoute.Desktop.Shell;

// Where a control's hint shows: just below the pointer or, where the screen
// has no room there, just above it, never on it. The toolkit (Avalonia 12.1.6)
// turns a hint with no room below to the pointer's other side, but still adds
// its 20 pixels downwards, so the hint lies on the pointer and takes the next
// click: the rail's Help, at the foot of the window, did not open. Here the
// distance is part of what the hint is placed around, so it holds on both
// sides. A control that names a placement of its own keeps it.
internal static class HintPlacement
{
    // From the pointer's tip down to the hint, as the toolkit's own distance,
    // and up to it.
    private const double Below = 20;
    private const double Above = 4;

    private static readonly CustomPopupPlacementCallback s_place = Place;
    private static readonly WeakReference<TopLevel?> s_window = new(null);
    private static Point s_pointer;
    private static bool s_installed;

    // Once for the whole app, before its first window.
    public static void Install()
    {
        if (s_installed)
        {
            return;
        }

        s_installed = true;
        InputElement.PointerMovedEvent.AddClassHandler<TopLevel>(
            (window, e) =>
            {
                s_window.SetTarget(window);
                s_pointer = e.GetPosition(window);
            },
            RoutingStrategies.Tunnel,
            handledEventsToo: true);
        ToolTip.ToolTipOpeningEvent.AddClassHandler<Control>((control, e) =>
        {
            if (ReferenceEquals(control, e.Source) && ToolTip.GetPlacement(control) == PlacementMode.Pointer)
            {
                ToolTip.SetCustomPopupPlacementCallback(control, s_place);
                ToolTip.SetPlacement(control, PlacementMode.Custom);
            }
        });
    }

    private static void Place(CustomPopupPlacement hint)
    {
        // The target's own rectangle, where the pointer is not known to be on it.
        Rect around = hint.AnchorRectangle;
        if (s_window.TryGetTarget(out TopLevel? window) && window is not null && ReferenceEquals(TopLevel.GetTopLevel(hint.Target), window)
            && window.TranslatePoint(s_pointer, hint.Target) is { } pointer && new Rect(hint.Target.Bounds.Size).Contains(pointer))
        {
            around = new Rect(s_pointer.X, s_pointer.Y - Above, 1, Above + Below);
        }

        hint.AnchorRectangle = around;
        hint.Anchor = PopupAnchor.BottomLeft;
        hint.Gravity = PopupGravity.BottomRight;
        hint.Offset = default;
    }
}
