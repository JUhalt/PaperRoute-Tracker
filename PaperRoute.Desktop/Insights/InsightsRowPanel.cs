using System.Globalization;
using Avalonia;
using Avalonia.Controls;

namespace PaperRoute.Desktop.Insights;

// One row of an Insights table, or its heading row: its children, one per
// column in order, side by side at the widths ColumnWidths names ("200*,96":
// a number is that many units wide, a number and * shares what the others
// leave, at least the number), each as tall as the tallest. The heading row
// and every row of a table name the same widths, so their columns line up.
public sealed class InsightsRowPanel : Panel
{
    public static readonly StyledProperty<string> ColumnWidthsProperty =
        AvaloniaProperty.Register<InsightsRowPanel, string>(nameof(ColumnWidths), string.Empty);

    static InsightsRowPanel()
    {
        AffectsMeasure<InsightsRowPanel>(ColumnWidthsProperty);
    }

    public string ColumnWidths
    {
        get => GetValue(ColumnWidthsProperty);
        set => SetValue(ColumnWidthsProperty, value);
    }

    // The least width that holds every column at no less than its own.
    public static double LeastWidth(string columns) => Widths(columns, 0).Sum();

    // The columns' widths in the width given.
    public static double[] Widths(string columns, double available)
    {
        ArgumentNullException.ThrowIfNull(columns);
        string[] parts = columns.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var widths = new double[parts.Length];
        var shares = new double[parts.Length];
        double fixedWidth = 0;
        double shareTotal = 0;
        for (int index = 0; index < parts.Length; index++)
        {
            string part = parts[index];
            bool star = part.EndsWith('*');
            double value = double.Parse(star ? part[..^1] : part, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (star)
            {
                shares[index] = value;
                shareTotal += value;
            }
            else
            {
                widths[index] = value;
                fixedWidth += value;
            }
        }

        double left = double.IsFinite(available) ? Math.Max(0, available - fixedWidth) : 0;
        for (int index = 0; index < parts.Length; index++)
        {
            if (shares[index] > 0)
            {
                widths[index] = Math.Max(shares[index], shareTotal > 0 ? left * shares[index] / shareTotal : 0);
            }
        }

        return widths;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double[] widths = Widths(ColumnWidths ?? string.Empty, availableSize.Width);
        double width = 0;
        double height = 0;
        for (int index = 0; index < Children.Count; index++)
        {
            double column = index < widths.Length ? widths[index] : 0;
            Children[index].Measure(new Size(column, availableSize.Height));
            width += column;
            height = Math.Max(height, Children[index].DesiredSize.Height);
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double[] widths = Widths(ColumnWidths ?? string.Empty, finalSize.Width);
        double left = 0;
        for (int index = 0; index < Children.Count; index++)
        {
            double column = index < widths.Length ? widths[index] : 0;
            Children[index].Arrange(new Rect(left, 0, column, finalSize.Height));
            left += column;
        }

        return finalSize;
    }
}
