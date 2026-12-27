using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using PaperRoute.Desktop.RouteMap;

namespace PaperRoute.Desktop.ManuscriptPage.Route;

// A waypoint's marker on the route's line (ManuscriptRouteViewForm.vb's
// RouteTimelineMarker, :1680-1790): the line above unless it is the first,
// below unless it is the last, in the card border's colour, and a 14-unit
// dot in the waypoint's ink with a 6-unit hole of the card's colour. It is
// a picture, not a stop for the keyboard; the card beside it says the kind.
public sealed class WaypointMarker : Control
{
    public static readonly StyledProperty<IBrush?> InkProperty =
        AvaloniaProperty.Register<WaypointMarker, IBrush?>(nameof(Ink));

    public static readonly StyledProperty<bool> LineAboveProperty =
        AvaloniaProperty.Register<WaypointMarker, bool>(nameof(LineAbove));

    public static readonly StyledProperty<bool> LineBelowProperty =
        AvaloniaProperty.Register<WaypointMarker, bool>(nameof(LineBelow));

    static WaypointMarker()
    {
        AffectsRender<WaypointMarker>(InkProperty, LineAboveProperty, LineBelowProperty);
    }

    public WaypointMarker()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public IBrush? Ink
    {
        get => GetValue(InkProperty);
        set => SetValue(InkProperty, value);
    }

    public bool LineAbove
    {
        get => GetValue(LineAboveProperty);
        set => SetValue(LineAboveProperty, value);
    }

    public bool LineBelow
    {
        get => GetValue(LineBelowProperty);
        set => SetValue(LineBelowProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        double centreX = Math.Round(Bounds.Width / 2);
        double markerY = Math.Min(28, Math.Max(18, Math.Floor(Bounds.Height / 3)));
        var line = new Pen(RouteMapStyle.BrushOf(this, "CardBorderBrush"), 2);
        if (LineAbove)
        {
            context.DrawLine(line, new Point(centreX, 0), new Point(centreX, markerY - 8));
        }

        if (LineBelow)
        {
            context.DrawLine(line, new Point(centreX, markerY + 8), new Point(centreX, Bounds.Height));
        }

        var centre = new Point(centreX, markerY);
        context.DrawEllipse(Ink, null, centre, 7, 7);
        context.DrawEllipse(RouteMapStyle.BrushOf(this, "CardBackgroundBrush"), null, centre, 3, 3);
    }
}
