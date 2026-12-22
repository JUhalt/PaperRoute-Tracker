using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.RouteMap;

namespace PaperRoute.Desktop.Insights;

// One route of the Insights Route Map drawn from day 0 on the map's one
// scale (RouteMapChart's rows, Controls\RouteMapControls.vb:640-680): the
// scale's lines, each stretch in its kind's fill and pattern as a
// manuscript's route map draws it (RouteMapStyle), and a dotted end on a
// stretch still under way. Drawn by the app itself from the theme's tokens,
// so it looks the same on every system and follows Light, Dark and the
// contrast themes. The row it sits in is what a screen reader reads.
public sealed class InsightsRouteBar : Control
{
    // The bar is 18 high, as RouteMapChart's (:651).
    public const double BarHeight = 18;

    public static readonly StyledProperty<ManuscriptPipeline.Services.RouteMap?> MapProperty =
        AvaloniaProperty.Register<InsightsRouteBar, ManuscriptPipeline.Services.RouteMap?>(nameof(Map));

    public static readonly StyledProperty<int> ScaleDaysProperty =
        AvaloniaProperty.Register<InsightsRouteBar, int>(nameof(ScaleDays));

    public static readonly StyledProperty<int> TickDaysProperty =
        AvaloniaProperty.Register<InsightsRouteBar, int>(nameof(TickDays));

    static InsightsRouteBar()
    {
        AffectsRender<InsightsRouteBar>(MapProperty, ScaleDaysProperty, TickDaysProperty);
    }

    public InsightsRouteBar()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public ManuscriptPipeline.Services.RouteMap? Map
    {
        get => GetValue(MapProperty);
        set => SetValue(MapProperty, value);
    }

    public int ScaleDays
    {
        get => GetValue(ScaleDaysProperty);
        set => SetValue(ScaleDaysProperty, value);
    }

    public int TickDays
    {
        get => GetValue(TickDaysProperty);
        set => SetValue(TickDaysProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(0, BarHeight + 4);

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        double width = Bounds.Width;
        int scale = ScaleDays;
        if (width <= 0 || scale <= 0)
        {
            return;
        }

        if (TickDays > 0)
        {
            var grid = new Pen(RouteMapStyle.BrushOf(this, "SubtleBorderBrush"), 1);
            for (int day = 0; day <= scale; day += TickDays)
            {
                double x = Math.Round(width * day / scale) + 0.5;
                context.DrawLine(grid, new Point(x, 0), new Point(x, Bounds.Height));
            }
        }

        if (Map is not { IsEmpty: false } map)
        {
            return;
        }

        double top = Math.Round((Bounds.Height - BarHeight) / 2);
        foreach (RouteSegment segment in map.Segments)
        {
            double start = (segment.Start.Date - map.Start.Date).TotalDays;
            double left = width * start / scale;
            double stretch = width * segment.Days / scale;
            RouteMapStyle.FillSegment(this, context, segment.Kind, new Rect(left, top, Math.Max(1, stretch - 1), BarHeight));
            if (segment.Ongoing)
            {
                var dots = new Pen(new SolidColorBrush(RouteMapStyle.FillOf(this, segment.Kind)), 3, new DashStyle([1, 1], 0));
                double middle = top + (BarHeight / 2);
                context.DrawLine(dots, new Point(left + stretch + 2, middle), new Point(left + stretch + 14, middle));
            }
        }
    }
}

// The Route Map's day scale over its routes (RouteMapChart, :617-626): each
// line's day, from 0, at the same places as the routes' lines.
public sealed class InsightsDayScale : Control
{
    public static readonly StyledProperty<int> ScaleDaysProperty =
        AvaloniaProperty.Register<InsightsDayScale, int>(nameof(ScaleDays));

    public static readonly StyledProperty<int> TickDaysProperty =
        AvaloniaProperty.Register<InsightsDayScale, int>(nameof(TickDays));

    static InsightsDayScale()
    {
        AffectsRender<InsightsDayScale>(ScaleDaysProperty, TickDaysProperty);
    }

    public InsightsDayScale()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public int ScaleDays
    {
        get => GetValue(ScaleDaysProperty);
        set => SetValue(ScaleDaysProperty, value);
    }

    public int TickDays
    {
        get => GetValue(TickDaysProperty);
        set => SetValue(TickDaysProperty, value);
    }

    private double TextSize => this.TryFindResource("BodyFontSize", ActualThemeVariant, out object? value) && value is double size ? size : 13;

    protected override Size MeasureOverride(Size availableSize) => new(0, Math.Ceiling(TextSize * 1.4) + 6);

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        double width = Bounds.Width;
        int scale = ScaleDays;
        if (width <= 0 || scale <= 0 || TickDays <= 0)
        {
            return;
        }

        var typeface = new Typeface(TextElement.GetFontFamily(this));
        IBrush ink = RouteMapStyle.BrushOf(this, "SecondaryTextBrush");
        var grid = new Pen(RouteMapStyle.BrushOf(this, "SubtleBorderBrush"), 1);
        for (int day = 0; day <= scale; day += TickDays)
        {
            double x = Math.Round(width * day / scale);
            var text = new FormattedText(day.ToString(System.Globalization.CultureInfo.CurrentCulture), System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, typeface, TextSize, ink);
            double left = Math.Min(Math.Max(0, x - (text.Width / 2)), Math.Max(0, width - text.Width));
            context.DrawText(text, new Point(left, 0));
            context.DrawLine(grid, new Point(x + 0.5, Bounds.Height - 3), new Point(x + 0.5, Bounds.Height));
        }
    }
}
