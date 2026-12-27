using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

namespace PaperRoute.Desktop.ManuscriptPage.Route;

// A waypoint's ink, named by its brush token (WaypointRow.InkKey,
// WaypointBadge.InkKey): a text block's foreground or a marker's fill, bound
// to the token so it follows the theme as a {DynamicResource} does.
public static class RouteInk
{
    public static readonly AttachedProperty<string?> KeyProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Key", typeof(RouteInk));

    private static readonly AttachedProperty<IDisposable?> s_bindingProperty =
        AvaloniaProperty.RegisterAttached<Control, IDisposable?>("Binding", typeof(RouteInk));

    static RouteInk()
    {
        KeyProperty.Changed.AddClassHandler<Control>(OnKeyChanged);
    }

    public static string? GetKey(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.GetValue(KeyProperty);
    }

    public static void SetKey(Control control, string? value)
    {
        ArgumentNullException.ThrowIfNull(control);
        control.SetValue(KeyProperty, value);
    }

    private static void OnKeyChanged(Control control, AvaloniaPropertyChangedEventArgs e)
    {
        control.GetValue(s_bindingProperty)?.Dispose();
        control.SetValue(s_bindingProperty, null);
        if (e.NewValue is not string { Length: > 0 } key)
        {
            return;
        }

        AvaloniaProperty? target = control switch
        {
            TextBlock => TextBlock.ForegroundProperty,
            Shape => Shape.FillProperty,
            WaypointMarker => WaypointMarker.InkProperty,
            _ => null,
        };
        if (target is not null)
        {
            control.SetValue(s_bindingProperty, control.Bind(target, control.GetResourceObservable(key)));
        }
    }
}
