using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ManuscriptPipeline.Services;

namespace PaperRoute.Desktop.RouteMap;

// One kind's swatch in the map's key (RouteMapLegend): the kind's fill and
// pattern, as its stretches are drawn on the route (RouteMapStyle).
public sealed class RouteSwatch : Control
{
    public static readonly StyledProperty<RouteSegmentKind> KindProperty =
        AvaloniaProperty.Register<RouteSwatch, RouteSegmentKind>(nameof(Kind));

    static RouteSwatch()
    {
        AffectsRender<RouteSwatch>(KindProperty);
    }

    public RouteSwatch()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public RouteSegmentKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        RouteMapStyle.FillSegment(this, context, Kind, new Rect(Bounds.Size));
    }
}
