using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Styles;

namespace PaperRoute.Desktop.RouteMap;

// How a route is drawn (RouteMapControls.vb's RouteMapStyle), from the theme's
// tokens rather than today's fixed colours, so the drawing follows Light,
// Dark and a contrast theme. Each kind of stretch is told apart by its
// pattern as well as its colour (R3): the journal's time plain, the author's
// lined across, production lined down, and time the record does not assign
// hatched on the card with an outline. Under a contrast theme the lines are
// the window's colour and every fill a text colour, as today's
// SystemColors branch draws them.
public static class RouteMapStyle
{
    // A stretch's lines: 2 units of line every 4 (RouteMapStyle.FillSegment).
    public const double LineEvery = 4;
    public const double LineWidth = 2;

    public static bool IsContrast(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return ContrastTheme.IsContrast(control.ActualThemeVariant);
    }

    // A token's colour as the control's theme has it.
    public static Color ColorOf(Control control, string key)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.TryFindResource(key, control.ActualThemeVariant, out object? value) switch
        {
            true when value is ISolidColorBrush brush => brush.Color,
            true when value is Color color => color,
            _ => Colors.Transparent,
        };
    }

    public static IBrush BrushOf(Control control, string key) => new SolidColorBrush(ColorOf(control, key));

    // A stretch's fill: the journal's teal, the author's amber, production's
    // slate, and the card (hatched) for time not recorded.
    public static Color FillOf(Control control, RouteSegmentKind kind)
    {
        bool contrast = IsContrast(control);
        return kind switch
        {
            RouteSegmentKind.Journal => ColorOf(control, "AccentBrush"),
            RouteSegmentKind.Author => ColorOf(control, contrast ? "AccentSecondaryBrush" : "WarningBrush"),
            RouteSegmentKind.Production => ColorOf(control, contrast ? "PrimaryTextBrush" : "SecondaryTextBrush"),
            _ => ColorOf(control, "CardBackgroundBrush"),
        };
    }

    // The lines drawn over a stretch: 60 % of the way to black, or the
    // window's colour under contrast; the hatch of time not recorded is the
    // muted text's, or the window text's under contrast.
    public static Color StripeOf(Control control, RouteSegmentKind kind)
    {
        bool contrast = IsContrast(control);
        if (kind == RouteSegmentKind.NotRecorded)
        {
            return ColorOf(control, contrast ? "PrimaryTextBrush" : "MutedTextBrush");
        }

        return contrast ? ColorOf(control, "CardBackgroundBrush") : ThemeTokens.Blend(FillOf(control, kind), Colors.Black, 0.6f);
    }

    // A numbered marker's fill (RouteMapStyle.MarkerColor): publication in
    // the accent; a decision by its outcome, accepted in green, open (a
    // revision) in amber, withdrawn in slate, a rejection in red; a
    // submission or resubmission in blue. Under contrast, the text colour.
    public static Color MarkerOf(Control control, RouteMarker marker)
    {
        ArgumentNullException.ThrowIfNull(marker);
        if (IsContrast(control))
        {
            return ColorOf(control, "PrimaryTextBrush");
        }

        return marker.Kind switch
        {
            RouteMarkerKind.Published => ColorOf(control, "AccentBrush"),
            RouteMarkerKind.Decision => ColorOf(control, marker.Decision switch
            {
                EditorialDecision.Accepted => "SuccessBrush",
                EditorialDecision.None or EditorialDecision.MajorRevision or EditorialDecision.MinorRevision or EditorialDecision.ReviseAndResubmit => "WarningBrush",
                EditorialDecision.Withdrawn => "SecondaryTextBrush",
                _ => "DangerBrush",
            }),
            _ => ColorOf(control, "InfoBrush"),
        };
    }

    // A marker's number, on its fill.
    public static Color MarkerNumberOf(Control control) =>
        ColorOf(control, IsContrast(control) ? "CardBackgroundBrush" : "OnAccentTextBrush");

    // Fills a stretch's rectangle with its kind's fill and pattern.
    public static void FillSegment(Control control, DrawingContext context, RouteSegmentKind kind, Rect area)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (area.Width <= 0 || area.Height <= 0)
        {
            return;
        }

        context.FillRectangle(new SolidColorBrush(FillOf(control, kind)), area);
        var stripe = new SolidColorBrush(StripeOf(control, kind));
        using (context.PushClip(area))
        {
            switch (kind)
            {
                case RouteSegmentKind.Author:
                    for (double y = area.Top + 1; y < area.Bottom; y += LineEvery)
                    {
                        context.FillRectangle(stripe, new Rect(area.Left, y, area.Width, LineWidth));
                    }

                    break;

                case RouteSegmentKind.Production:
                    for (double x = area.Left + 1; x < area.Right; x += LineEvery)
                    {
                        context.FillRectangle(stripe, new Rect(x, area.Top, LineWidth, area.Height));
                    }

                    break;

                case RouteSegmentKind.NotRecorded:
                    var pen = new Pen(stripe, LineWidth / 2);
                    for (double x = area.Left - area.Height; x < area.Right; x += LineEvery * 1.5)
                    {
                        context.DrawLine(pen, new Point(x, area.Bottom), new Point(x + area.Height, area.Top));
                    }

                    break;
            }
        }

        if (kind == RouteSegmentKind.NotRecorded)
        {
            context.DrawRectangle(null, new Pen(stripe, 1), area.Deflate(0.5));
        }
    }
}
