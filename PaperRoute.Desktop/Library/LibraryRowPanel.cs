using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace PaperRoute.Desktop.Library;

// One row of the Library table, or its heading row: its children, one per
// column in the table's order, laid out side by side at the widths of the
// table's columns (LibraryColumnWidths, which the LibraryView it sits in
// holds), each as tall as the tallest. A row laid out before it is in a
// table gives every column no width.
public sealed class LibraryRowPanel : Panel
{
    private LibraryColumnWidths? _widths;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _widths = this.FindAncestorOfType<LibraryView>()?.ColumnWidths;
        if (_widths is not null)
        {
            _widths.Changed += OnWidthsChanged;
        }

        InvalidateMeasure();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_widths is not null)
        {
            _widths.Changed -= OnWidthsChanged;
            _widths = null;
        }

        base.OnDetachedFromVisualTree(e);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0;
        double height = 0;
        for (int index = 0; index < Children.Count; index++)
        {
            Control child = Children[index];
            double column = WidthOf(index);
            child.Measure(new Size(column, availableSize.Height));
            width += column;
            height = Math.Max(height, child.DesiredSize.Height);
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double left = 0;
        for (int index = 0; index < Children.Count; index++)
        {
            double column = WidthOf(index);
            Children[index].Arrange(new Rect(left, 0, column, finalSize.Height));
            left += column;
        }

        return finalSize;
    }

    private double WidthOf(int index) =>
        _widths is { } widths && index < widths.Count ? widths[index] : 0;

    private void OnWidthsChanged(object? sender, EventArgs e) => InvalidateMeasure();
}
