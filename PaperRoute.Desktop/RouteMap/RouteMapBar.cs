using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.RouteMap;

namespace PaperRoute.Desktop.RouteMap;

// One manuscript's route drawn to scale (RouteMapControls.vb's RouteMapBar,
// #82): who held it above the bar (each journal, then the publisher), the
// bar with each stretch to scale in its kind's fill and pattern and its days
// on a plain patch, a dotted tail while it is still going, the numbered
// markers on the bar's top edge, and the months (or the years, past two
// years) under it. The numbered key and the hatch note are the map's own
// text (RouteMapView). It is one stop for the keyboard, read as its name
// and description (the summary and the steps); Enter does nothing, as today.
public sealed class RouteMapBar : Control
{
    public static readonly StyledProperty<RouteMapModel?> ModelProperty =
        AvaloniaProperty.Register<RouteMapBar, RouteMapModel?>(nameof(Model));

    // The bar's height, the markers' radius and the dotted tail's room (today's units).
    private const double BarHeight = 30;
    private const double MarkerRadius = 10;
    private const double TailRoom = 16;

    static RouteMapBar()
    {
        AffectsRender<RouteMapBar>(ModelProperty);
        AffectsMeasure<RouteMapBar>(ModelProperty);
        FocusableProperty.OverrideDefaultValue<RouteMapBar>(true);
    }

    public RouteMapBar()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public RouteMapModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    private double TextSize => this.TryFindResource("MetaFontSize", ActualThemeVariant, out object? value) && value is double size
        ? size
        : TextElement.GetFontSize(this);

    private double LineHeight => Math.Ceiling(TextSize * 1.4);

    private bool HasHolders => Model?.Map.Segments.Any(segment => HolderOf(segment).Length > 0) == true;

    private double BarTop => (HasHolders ? LineHeight + 6 : 0) + MarkerRadius + 2;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Model is not { IsEmpty: false })
        {
            return default;
        }

        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : 0;
        return new Size(width, BarTop + BarHeight + 6 + LineHeight + 2);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new MapPeer(this);

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (Model is not { IsEmpty: false } model || Bounds.Width <= 0)
        {
            return;
        }

        ManuscriptPipeline.Services.RouteMap map = model.Map;
        double width = Bounds.Width - (map.Ongoing ? TailRoom : 0);
        double total = Math.Max(1, (map.Finish - map.Start).TotalDays);
        double X(DateTime date) => Math.Clamp((date - map.Start).TotalDays / total, 0, 1) * width;

        var typeface = new Typeface(TextElement.GetFontFamily(this));
        var bold = new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, FontWeight.Bold);
        IBrush primary = RouteMapStyle.BrushOf(this, "PrimaryTextBrush");
        IBrush secondary = RouteMapStyle.BrushOf(this, "SecondaryTextBrush");
        IBrush card = RouteMapStyle.BrushOf(this, "CardBackgroundBrush");
        var line = new Pen(RouteMapStyle.BrushOf(this, "CardBorderBrush"), 1);
        double top = BarTop;

        DrawHolders(context, map, X, bold, primary, line, top);

        // The stretches, each to scale, its days on a plain patch where they fit.
        foreach (RouteSegment segment in map.Segments)
        {
            var area = new Rect(X(segment.Start), top, Math.Max(1, X(segment.Finish) - X(segment.Start)), BarHeight);
            RouteMapStyle.FillSegment(this, context, segment.Kind, area);
            DrawDays(context, segment, area, typeface, primary, card);
        }

        // The dotted tail of a route still going.
        if (map.Ongoing)
        {
            var dots = new Pen(RouteMapStyle.BrushOf(this, "MutedTextBrush"), 2, new DashStyle([1, 2], 0));
            context.DrawLine(dots, new Point(width + 2, top + (BarHeight / 2)), new Point(Bounds.Width, top + (BarHeight / 2)));
        }

        DrawAxis(context, map, X, width, typeface, secondary, line, top + BarHeight);

        // The numbered markers on the bar's top edge.
        foreach (RouteStep step in model.Steps)
        {
            double cx = Math.Clamp(X(step.Marker.MarkerDate), MarkerRadius, Bounds.Width - MarkerRadius);
            var centre = new Point(cx, top);
            context.DrawEllipse(new SolidColorBrush(RouteMapStyle.MarkerOf(this, step.Marker)), new Pen(card, 1.5), centre, MarkerRadius, MarkerRadius);
            var number = new FormattedText(step.Number.ToString(CultureInfo.CurrentCulture), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, bold, TextSize,
                new SolidColorBrush(RouteMapStyle.MarkerNumberOf(this)));
            context.DrawText(number, new Point(cx - (number.Width / 2), top - (number.Height / 2)));
        }
    }

    // Who held the manuscript: a journal's name over its time, "Publisher" over production.
    private static string HolderOf(RouteSegment segment) => segment.Kind switch
    {
        RouteSegmentKind.Journal => segment.JournalName?.Trim() ?? string.Empty,
        RouteSegmentKind.Production => "Publisher",
        _ => string.Empty,
    };

    private void DrawHolders(DrawingContext context, ManuscriptPipeline.Services.RouteMap map, Func<DateTime, double> x, Typeface bold, IBrush ink, Pen line, double barTop)
    {
        var starts = new List<(double X, string Name)>();
        string last = string.Empty;
        foreach (RouteSegment segment in map.Segments)
        {
            string holder = HolderOf(segment);
            if (holder.Length > 0 && !string.Equals(holder, last, StringComparison.Ordinal))
            {
                starts.Add((x(segment.Start), holder));
            }

            if (holder.Length > 0)
            {
                last = holder;
            }
        }

        for (int index = 0; index < starts.Count; index++)
        {
            (double left, string name) = starts[index];
            double room = (index + 1 < starts.Count ? starts[index + 1].X : Bounds.Width) - left - 4;
            context.DrawLine(line, new Point(left + 0.5, LineHeight), new Point(left + 0.5, barTop - MarkerRadius));
            if (room < 20)
            {
                continue;
            }

            var text = new FormattedText(name, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, bold, TextSize, ink)
            {
                MaxTextWidth = room,
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis,
            };
            context.DrawText(text, new Point(left + 3, 0));
        }
    }

    private void DrawDays(DrawingContext context, RouteSegment segment, Rect area, Typeface typeface, IBrush ink, IBrush patch)
    {
        foreach (string label in new[] { RouteMapModel.DaysLabel(segment.Days), RouteMapModel.ShortDaysLabel(segment.Days) })
        {
            var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, TextSize, ink);
            if (text.Width + 8 > area.Width)
            {
                continue;
            }

            var behind = new Rect(area.Center.X - (text.Width / 2) - 2, area.Center.Y - (text.Height / 2), text.Width + 4, text.Height);
            context.FillRectangle(patch, behind);
            context.DrawText(text, new Point(behind.X + 2, behind.Y));
            return;
        }
    }

    // A tick and a label for each month (each year past 730 days); a label
    // that would run into the one before is left out.
    private void DrawAxis(DrawingContext context, ManuscriptPipeline.Services.RouteMap map, Func<DateTime, double> x, double width, Typeface typeface, IBrush ink, Pen line, double axisTop)
    {
        bool years = map.TotalDays > 730;
        var at = new DateTime(map.Start.Year, years ? 1 : map.Start.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        if (at < map.Start.Date)
        {
            at = years ? at.AddYears(1) : at.AddMonths(1);
        }

        double lastRight = double.NegativeInfinity;
        bool first = true;
        for (; at <= map.Finish; at = years ? at.AddYears(1) : at.AddMonths(1))
        {
            double tick = x(at);
            context.DrawLine(line, new Point(tick + 0.5, axisTop), new Point(tick + 0.5, axisTop + 4));
            string label = years ? at.ToString("yyyy", CultureInfo.CurrentCulture)
                : first || at.Month == 1 ? at.ToString("MMM yyyy", CultureInfo.CurrentCulture)
                : at.ToString("MMM", CultureInfo.CurrentCulture);
            var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, TextSize, ink);
            double left = Math.Min(tick + 2, width - text.Width);
            if (left > lastRight + 6 && left >= 0)
            {
                context.DrawText(text, new Point(left, axisTop + 5));
                lastRight = left + text.Width;
                first = false;
            }
        }
    }

    // The map as a screen reader meets it: a picture, with its own name and
    // description (AutomationProperties, bound in RouteMapView).
    private sealed class MapPeer(RouteMapBar owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;
    }
}
